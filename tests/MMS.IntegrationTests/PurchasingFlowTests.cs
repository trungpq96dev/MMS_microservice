using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MMS.BuildingBlocks;
using MMS.Contracts;
using Xunit;

namespace MMS.IntegrationTests;

/// <summary>Đặt mua → gửi NCC → nhận hàng, qua Procurement và Warehouse.</summary>
[Collection("services")]
public sealed class PurchasingFlowTests(ServicesFixture fx)
{
    private const int Material = 3; // vật tư không chia kiện

    private Task<decimal> Stock() => fx.DecimalAsync(fx.WarehouseDb,
        "SELECT SUM(OnHandQuantity) FROM dbo.InventoryBalances WHERE MaterialId = 3 AND WarehouseId = 1");

    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private Task Until(string db, string sql, object args) =>
        ServicesFixture.EventuallyAsync(async () => await fx.ScalarAsync(db, sql, args) == 1);

    private async Task<(int Id, int LineId)> SentOrderAsync(decimal quantity, int material = Material)
    {
        var buyer = await fx.ClientAsync(fx.Procurement, "buyer");
        var order = await Ok(buyer.PostAsJsonAsync("/api/purchase-orders", new
        {
            supplierId = 1, supplierName = "x", warehouseId = 1, orderDate = "2026-12-01",
            lines = new[] { new { materialId = material, orderedQuantity = quantity, unitPrice = 1000 } }
        }));
        var id = order.GetProperty("id").GetInt32();
        await Ok(buyer.PostAsJsonAsync($"/api/purchase-orders/{id}/submit", new { }));
        await Ok(buyer.PostAsJsonAsync($"/api/purchase-orders/{id}/send", new { }));
        await Until(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.ReceivingOrders WHERE Id = @id", new { id });
        return (id, order.GetProperty("lines")[0].GetProperty("id").GetInt32());
    }

    private async Task<(int Id, int LineId)> SentInboundAsync(decimal quantity)
    {
        var buyer = await fx.ClientAsync(fx.Procurement, "admin");
        var doc = await Ok(buyer.PostAsJsonAsync("/api/inbound-requests", new
        {
            inboundType = "Sample", warehouseId = 1, purpose = "Test",
            lines = new[] { new { materialId = Material, requestedQuantity = quantity } }
        }));
        var id = doc.GetProperty("id").GetInt32();
        await Ok(buyer.PostAsJsonAsync($"/api/inbound-requests/{id}/submit", new { }));
        await Ok(buyer.PostAsJsonAsync($"/api/inbound-requests/{id}/send", new { }));
        await Until(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.InboundOrders WHERE Id = @id", new { id });
        return (id, doc.GetProperty("lines")[0].GetProperty("id").GetInt32());
    }

    private static MessageEnvelope Wrap<T>(T e, long sequence) where T : IIntegrationEvent => new(
        Guid.NewGuid(), T.RoutingKey, JsonSerializer.Serialize(e, JsonSerializerOptions.Web), sequence, DateTime.UtcNow, null);

    [Fact]
    public async Task Nhan_du_hang_thi_ton_tang_va_don_mua_hoan_tat()
    {
        var before     = await Stock();
        var (id, line) = await SentOrderAsync(12);
        var keeper     = await fx.ClientAsync(fx.Warehouse, "warehouse");

        await Ok(keeper.PostAsJsonAsync($"/api/receiving/{id}/lines/{line}/actual-quantity", new { quantity = 5 }));
        await Ok(keeper.PostAsJsonAsync($"/api/receiving/{id}/confirm", new { }));
        await Until(fx.ProcurementDb, "SELECT COUNT(1) FROM dbo.PurchaseOrders WHERE Id = @id AND Status = 'PartiallyReceived'", new { id });

        var over = await keeper.PostAsJsonAsync($"/api/receiving/{id}/lines/{line}/actual-quantity", new { quantity = 13 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, over.StatusCode);

        await Ok(keeper.PostAsJsonAsync($"/api/receiving/{id}/lines/{line}/actual-quantity", new { quantity = 12 }));
        await Ok(keeper.PostAsJsonAsync($"/api/receiving/{id}/confirm", new { }));
        await Until(fx.ProcurementDb,
            "SELECT COUNT(1) FROM dbo.PurchaseOrders o JOIN dbo.PurchaseOrderDetails d ON d.PurchaseOrderId = o.Id WHERE o.Id = @id AND o.Status = 'Completed' AND d.ReceivedQuantity = 12",
            new { id });
        Assert.Equal(before + 12, await Stock());
    }

    [Fact]
    public async Task Kien_trong_tem_gui_NCC_trung_voi_kien_cho_nhan_o_kho()
    {
        var (id, _) = await SentOrderAsync(45, material: 2); // kiện 20 → 20 + 20 + 5
        var admin   = await fx.ClientAsync(fx.Warehouse, "admin");
        var rows    = await Ok(admin.GetAsync($"/api/purchase-orders/{id}/packages"));

        Assert.Equal([20m, 20m, 5m], rows.EnumerateArray().Select(p => p.GetProperty("quantity").GetDecimal()));
        Assert.Equal(3, await fx.ScalarAsync(fx.ProcurementDb,
            "SELECT PackageCount FROM dbo.PurchaseOrderDetails WHERE PurchaseOrderId = @id", new { id }));
    }

    /// <summary>Hủy đơn và chốt nhận cùng lúc: không bao giờ vừa hủy vừa có hàng vào kho.</summary>
    [Fact]
    public async Task Huy_don_va_nhan_hang_cung_luc_chi_mot_ben_thang()
    {
        var buyer  = await fx.ClientAsync(fx.Procurement, "buyer");
        var keeper = await fx.ClientAsync(fx.Warehouse, "warehouse");

        for (var round = 0; round < 5; round++)
        {
            var (id, line) = await SentOrderAsync(3);
            await Ok(keeper.PostAsJsonAsync($"/api/receiving/{id}/lines/{line}/actual-quantity", new { quantity = 3 }));

            async Task<bool> ConfirmAsync()
            {
                await Task.Delay(round * 70);
                return (await keeper.PostAsJsonAsync($"/api/receiving/{id}/confirm", new { })).IsSuccessStatusCode;
            }

            var confirm = ConfirmAsync();
            await buyer.PostAsJsonAsync($"/api/purchase-orders/{id}/cancel", new { reason = "Đua" });
            var received = await confirm;

            await Until(fx.ProcurementDb, "SELECT COUNT(1) FROM dbo.PurchaseOrders WHERE Id = @id AND Status = @status",
                new { id, status = received ? "Completed" : "Cancelled" });
            Assert.Equal(received ? 1 : 0, await fx.ScalarAsync(fx.WarehouseDb,
                "SELECT COUNT(1) FROM dbo.GoodsReceipts WHERE PurchaseOrderId = @id", new { id }));
        }
    }

    [Fact]
    public async Task Hai_nguoi_cung_nhan_mot_phieu_khong_vuot_so_yeu_cau()
    {
        var before     = await Stock();
        var (id, line) = await SentInboundAsync(10);
        var keeper     = await fx.ClientAsync(fx.Warehouse, "warehouse");

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => keeper.PostAsJsonAsync(
            $"/api/inbound-requests/{id}/receive", new { lines = new[] { new { detailId = line, receivedQuantity = 10 } } })));

        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.Equal(before + 10, await Stock());
        await Until(fx.ProcurementDb,
            "SELECT COUNT(1) FROM dbo.InboundRequests r JOIN dbo.InboundRequestDetails d ON d.InboundRequestId = r.Id WHERE r.Id = @id AND r.ReceivingStatus = 'Completed' AND d.LotNumber IS NOT NULL",
            new { id });
    }

    [Fact]
    public async Task Huy_phieu_nhap_da_nhan_mot_phan_van_giu_hang_da_nhan()
    {
        var before     = await Stock();
        var (id, line) = await SentInboundAsync(10);
        var keeper     = await fx.ClientAsync(fx.Warehouse, "warehouse");
        await Ok(keeper.PostAsJsonAsync($"/api/inbound-requests/{id}/receive", new { lines = new[] { new { detailId = line, receivedQuantity = 4 } } }));
        await Until(fx.ProcurementDb, "SELECT COUNT(1) FROM dbo.InboundRequests WHERE Id = @id AND ApprovalStatus = 'PartiallyReceived'", new { id });

        var admin = await fx.ClientAsync(fx.Procurement, "admin");
        await Ok(admin.PostAsJsonAsync($"/api/inbound-requests/{id}/cancel", new { comment = "Thôi" }));

        await Until(fx.ProcurementDb, "SELECT COUNT(1) FROM dbo.InboundRequests WHERE Id = @id AND ApprovalStatus = 'Cancelled'", new { id });
        Assert.Equal(before + 4, await Stock());
        Assert.False((await keeper.PostAsJsonAsync($"/api/inbound-requests/{id}/receive",
            new { lines = new[] { new { detailId = line, receivedQuantity = 1 } } })).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Bao_cao_nhan_hang_cu_den_muon_khong_lam_lui_don_mua()
    {
        var (id, line) = await SentOrderAsync(10);
        var dispatcher = fx.Procurement.Services.GetRequiredService<InboxDispatcher>();
        PurchaseOrderReceived Event(string status, decimal quantity) =>
            new(id, status, DateTime.UtcNow, [new PurchaseOrderLineReceived(line, quantity, 0)], new EventActor(5, "warehouse"));

        await dispatcher.DispatchAsync(Wrap(Event("Completed", 10), 9_000_002), default);
        await dispatcher.DispatchAsync(Wrap(Event("PartiallyReceived", 4), 9_000_001), default);

        Assert.Equal(1, await fx.ScalarAsync(fx.ProcurementDb,
            "SELECT COUNT(1) FROM dbo.PurchaseOrders o JOIN dbo.PurchaseOrderDetails d ON d.PurchaseOrderId = o.Id WHERE o.Id = @id AND o.Status = 'Completed' AND d.ReceivedQuantity = 10",
            new { id }));
    }

    /// <summary>Thiếu vật tư thì phải chờ, không được mở đơn thiếu dòng rồi coi là đã nhận đủ.</summary>
    [Fact]
    public async Task Don_mua_co_vat_tu_kho_chua_biet_thi_cho_giao_lai()
    {
        const int id   = 700_001;
        var dispatcher = fx.Warehouse.Services.GetRequiredService<InboxDispatcher>();
        var message    = Wrap(new PurchaseOrderSent(
            id, "PO-LATE", 1, "NCC", null, null, 1, null, new DateOnly(2026, 12, 1), null, 1, null, 1, null,
            DateTime.UtcNow, DateTime.UtcNow, [new PurchaseOrderLineSent(id, 1, 77_777, 1, 1, 1, false, 1, null)], []), 1);

        await Assert.ThrowsAnyAsync<Exception>(() => dispatcher.DispatchAsync(message, default));
        Assert.Equal(0, await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.ReceivingOrders WHERE Id = @id", new { id }));

        await dispatcher.DispatchAsync(Wrap(new MaterialChanged(
            77_777, "MAT-LATE", "Đến muộn", null, 1, 1, null, 1, null, null, null, "Normal", false, false, 1, false, true, 1, null, true, "FIFO"), 1), default);

        Assert.True(await dispatcher.DispatchAsync(message, default));
        Assert.Equal(1, await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.ReceivingOrderLines WHERE PurchaseOrderId = @id", new { id }));
    }
}

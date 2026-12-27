using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MMS.BuildingBlocks;
using MMS.Contracts;
using Xunit;

namespace MMS.IntegrationTests;

/// <summary>Tạo → duyệt → lấy hàng → quyết toán, qua Requisition và Warehouse.</summary>
[Collection("services")]
public sealed class IssueFlowTests(ServicesFixture fx)
{
    private const int Warehouse = 1;

    private Task<decimal> Budget(string column) => fx.DecimalAsync(fx.RequisitionDb,
        $"SELECT SUM({column}) FROM dbo.DepartmentBudgets");

    private Task<decimal> Stock(int material) => fx.DecimalAsync(fx.WarehouseDb,
        "SELECT SUM(AvailableQuantity) FROM dbo.InventoryLots WHERE MaterialId = @material AND WarehouseId = 1", new { material });

    private Task<int> MaterialAsync() => fx.ScalarAsync(fx.WarehouseDb,
        """
        SELECT TOP 1 b.MaterialId
        FROM dbo.InventoryBalances b JOIN dbo.MaterialReplicas m ON m.Id = b.MaterialId
        WHERE b.WarehouseId = 1 AND m.BudgetRequired = 1 AND m.IsActive = 1 AND m.MaterialRoutingType = N'Normal'
          AND (m.ExpiryDate IS NULL OR m.ExpiryDate > GETDATE()) AND m.StandardPrice > 0
        ORDER BY b.OnHandQuantity DESC;
        """);

    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task<(int Id, string Number, int LineId, decimal Price)> ApprovedAsync(int material, decimal quantity)
    {
        var requester = await fx.ClientAsync(fx.Requisition, "requester");
        var created   = await Ok(requester.PostAsJsonAsync("/api/issue-requests", new
        {
            warehouseId = Warehouse, purpose = "Test", lines = new[] { new { materialId = material, requestedQuantity = quantity } }
        }));
        var id   = created.GetProperty("id").GetInt32();
        var line = created.GetProperty("lines")[0];

        await Ok(requester.PostAsJsonAsync($"/api/issue-requests/{id}/submit", new { }));
        await Ok((await fx.ClientAsync(fx.Requisition, "leader")).PostAsJsonAsync($"/api/issue-requests/{id}/leader-approve", new { comment = "ok" }));
        await Ok((await fx.ClientAsync(fx.Requisition, "gps")).PostAsJsonAsync($"/api/issue-requests/{id}/gps-approve", new { comment = "ok" }));

        await ServicesFixture.EventuallyAsync(async () =>
            await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.PickOrders WHERE Id = @id", new { id }) == 1);

        return (id, created.GetProperty("requestNumber").GetString()!, line.GetProperty("id").GetInt32(),
            line.GetProperty("unitPrice").GetDecimal());
    }

    private Task UntilStatus(int id, string column, string value) => ServicesFixture.EventuallyAsync(async () =>
        await fx.ScalarAsync(fx.RequisitionDb, $"SELECT COUNT(1) FROM dbo.IssueRequests WHERE Id = @id AND {column} = @value",
            new { id, value }) == 1);

    [Fact]
    public async Task Xuat_thieu_thi_ngan_sach_tru_phan_thuc_xuat_va_hoan_phan_con_lai()
    {
        var material = await MaterialAsync();
        var (reserved, used, stock) = (await Budget("ReservedAmount"), await Budget("UsedAmount"), await Stock(material));
        var (id, number, line, price) = await ApprovedAsync(material, 5);

        Assert.Equal(reserved + 5 * price, await Budget("ReservedAmount"));

        var keeper = await fx.ClientAsync(fx.Warehouse, "warehouse");
        await Ok(keeper.PostAsJsonAsync("/api/picking/claim", new { requestNumber = number }));
        await Ok(keeper.PostAsJsonAsync($"/api/picking/{id}/lines/{line}/actual-quantity", new { quantity = 3 }));
        await Ok(keeper.PostAsJsonAsync($"/api/picking/{id}/complete", new { closeShort = true, reason = "Hết hàng" }));

        await UntilStatus(id, "FulfillmentStatus", "Completed");
        Assert.Equal(stock - 3, await Stock(material));
        Assert.Equal(reserved, await Budget("ReservedAmount"));
        Assert.Equal(used + 3 * price, await Budget("UsedAmount"));

        var accounting = await fx.ClientAsync(fx.Requisition, "accounting");
        var rows       = await Ok(accounting.GetAsync("/api/budgets/reconciliation"));
        Assert.All(rows.EnumerateArray(), row => Assert.True(row.GetProperty("isMatched").GetBoolean(), row.ToString()));

        // Sổ ngân sách ghi tên thủ kho đã xuất, không phải "hệ thống".
        Assert.Equal(2, await fx.ScalarAsync(fx.RequisitionDb,
            "SELECT COUNT(1) FROM dbo.BudgetTransactions WHERE IssueRequestId = @id AND TransactionType IN ('Consume','Refund') AND CreatedByUserName = 'warehouse'",
            new { id }));
    }

    [Fact]
    public async Task GoodsIssued_gui_lap_khong_tru_ngan_sach_hai_lan()
    {
        var material = await MaterialAsync();
        var (id, _, line, price) = await ApprovedAsync(material, 2);
        var used       = await Budget("UsedAmount");
        var dispatcher = fx.Requisition.Services.GetRequiredService<InboxDispatcher>();
        var message    = new MessageEnvelope(Guid.NewGuid(), GoodsIssued.RoutingKey, JsonSerializer.Serialize(
            new GoodsIssued(id, "GI-TEST", DateTime.UtcNow, false, null, [new IssuedLine(line, 2)], new EventActor(5, "warehouse")),
            JsonSerializerOptions.Web), 9_000_000, DateTime.UtcNow, null);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => dispatcher.DispatchAsync(message, default)));

        Assert.Single(results, handled => handled);
        Assert.Equal(used + 2 * price, await Budget("UsedAmount"));
    }

    [Fact]
    public async Task Huy_khi_chua_lay_hang_thi_kho_dong_y_va_hoan_tien()
    {
        var reserved = await Budget("ReservedAmount");
        var (id, number, _, _) = await ApprovedAsync(await MaterialAsync(), 4);
        var requester = await fx.ClientAsync(fx.Requisition, "requester");

        var answer = await Ok(requester.PostAsJsonAsync($"/api/issue-requests/{id}/cancel", new { reason = "Không cần" }));
        Assert.Equal("CancelRequested", answer.GetProperty("approvalStatus").GetString());

        await UntilStatus(id, "ApprovalStatus", "Cancelled");
        Assert.Equal(reserved, await Budget("ReservedAmount"));

        var keeper = await fx.ClientAsync(fx.Warehouse, "warehouse");
        Assert.False((await keeper.PostAsJsonAsync("/api/picking/claim", new { requestNumber = number })).IsSuccessStatusCode);
    }

    [Fact]
    public async Task Huy_khi_da_quet_hang_thi_kho_tu_choi_va_giu_nguyen_ngan_sach()
    {
        var reserved = await Budget("ReservedAmount");
        var (id, number, line, price) = await ApprovedAsync(await MaterialAsync(), 2);
        var keeper = await fx.ClientAsync(fx.Warehouse, "warehouse");
        await Ok(keeper.PostAsJsonAsync("/api/picking/claim", new { requestNumber = number }));
        await Ok(keeper.PostAsJsonAsync($"/api/picking/{id}/lines/{line}/actual-quantity", new { quantity = 1 }));

        var requester = await fx.ClientAsync(fx.Requisition, "requester");
        await Ok(requester.PostAsJsonAsync($"/api/issue-requests/{id}/cancel", new { reason = "Đổi ý" }));

        await ServicesFixture.EventuallyAsync(async () => await fx.ScalarAsync(fx.RequisitionDb,
            "SELECT COUNT(1) FROM dbo.IssueRequests WHERE Id = @id AND ApprovalStatus = 'GPSApproved' AND CancelRejectedBecause IS NOT NULL",
            new { id }) == 1);
        Assert.Equal(reserved + 2 * price, await Budget("ReservedAmount"));
    }

    /// <summary>Hai bên bấm cùng lúc: hoặc hủy, hoặc lấy hàng, không bao giờ cả hai.</summary>
    [Fact]
    public async Task Huy_va_nhan_lay_hang_cung_luc_chi_mot_ben_thang()
    {
        var material  = await MaterialAsync();
        var requester = await fx.ClientAsync(fx.Requisition, "requester");
        var keeper    = await fx.ClientAsync(fx.Warehouse, "warehouse");

        for (var round = 0; round < 6; round++)
        {
            var (id, number, line, _) = await ApprovedAsync(material, 1);

            async Task<bool> PickAsync()
            {
                await Task.Delay(round * 60);
                return (await keeper.PostAsJsonAsync("/api/picking/claim", new { requestNumber = number })).IsSuccessStatusCode
                       && (await keeper.PostAsJsonAsync($"/api/picking/{id}/lines/{line}/actual-quantity", new { quantity = 1 })).IsSuccessStatusCode;
            }

            var picking = PickAsync();
            await Ok(requester.PostAsJsonAsync($"/api/issue-requests/{id}/cancel", new { reason = "Đua" }));
            var picked = await picking;

            await ServicesFixture.EventuallyAsync(async () => await fx.ScalarAsync(fx.RequisitionDb,
                "SELECT COUNT(1) FROM dbo.IssueRequests WHERE Id = @id AND ApprovalStatus <> 'CancelRequested'", new { id }) == 1);

            var cancelled = await fx.ScalarAsync(fx.RequisitionDb,
                "SELECT COUNT(1) FROM dbo.IssueRequests WHERE Id = @id AND ApprovalStatus = 'Cancelled'", new { id }) == 1;
            Assert.NotEqual(cancelled, picked);
        }
    }

    [Fact]
    public async Task Lenh_huy_den_truoc_lenh_duyet_thi_kho_khong_mo_phieu()
    {
        const int id   = 800_001;
        var dispatcher = fx.Warehouse.Services.GetRequiredService<InboxDispatcher>();

        MessageEnvelope Wrap<T>(T e, long sequence) where T : IIntegrationEvent => new(
            Guid.NewGuid(), T.RoutingKey, JsonSerializer.Serialize(e, JsonSerializerOptions.Web), sequence, DateTime.UtcNow, null);

        // Bỏ qua Outbox trả lời: phiếu này không có thật ở Requisition.
        await dispatcher.DispatchAsync(Wrap(new IssueCancelRequested(id, "IR-X", "Hủy", new EventActor(2, "requester")), 2), default);
        await dispatcher.DispatchAsync(Wrap(new IssueRequestApproved(
            id, "IR-X", 2, 1, 1, null, null, null, DateTime.UtcNow, null, "x", null, 1, 1, DateTime.UtcNow, []), 1), default);

        Assert.Equal(0, await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.PickOrders WHERE Id = @id", new { id }));
    }

    [Fact]
    public async Task Vat_tu_moi_tao_o_MasterData_dung_duoc_ngay_ben_Requisition()
    {
        var admin   = (await fx.LoginAsync("admin")).MasterData;
        var created = await Ok(admin.PostAsJsonAsync("/api/materials", new
        {
            materialCode = "MAT-NEW-1", materialName = "Vật tư mới", categoryId = 1, uomId = 1, defaultWarehouseId = 1,
            materialRoutingType = "Normal", budgetRequired = true, packingRequired = false, masterMaterialSize = 1,
            fifoRequired = true, standardPrice = 1000, expiryDate = "2030-12-31"
        }));
        var requester = await fx.ClientAsync(fx.Requisition, "requester");

        await ServicesFixture.EventuallyAsync(async () => (await requester.PostAsJsonAsync("/api/issue-requests", new
        {
            warehouseId = 1, purpose = "Vật tư mới",
            lines = new[] { new { materialId = created.GetProperty("id").GetInt32(), requestedQuantity = 1 } }
        })).StatusCode == HttpStatusCode.Created);
    }
}

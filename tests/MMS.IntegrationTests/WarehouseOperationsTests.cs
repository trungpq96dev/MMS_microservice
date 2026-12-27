using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace MMS.IntegrationTests;

[Collection("services")]
public sealed class WarehouseOperationsTests(ServicesFixture fx)
{
    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task Fails(Task<HttpResponseMessage> call, HttpStatusCode status) =>
        Assert.Equal(status, (await call).StatusCode);

    /// <summary>Lô còn nhiều hàng nhất, tránh ba vật tư mà các test khác đang dùng.</summary>
    private Task<int> LotAsync(int skip) => fx.ScalarAsync(fx.WarehouseDb,
        """
        SELECT Id FROM dbo.InventoryLots WHERE WarehouseId = 1 AND MaterialId > 3 AND Status = N'Active' AND ReservedQuantity = 0
        ORDER BY OnHandQuantity DESC, Id OFFSET @skip ROWS FETCH NEXT 1 ROWS ONLY
        """, new { skip });

    private Task<int> MaterialAsync(int lot) =>
        fx.ScalarAsync(fx.WarehouseDb, "SELECT MaterialId FROM dbo.InventoryLots WHERE Id = @lot", new { lot });

    private Task<decimal> OnHandAsync(int lot) =>
        fx.DecimalAsync(fx.WarehouseDb, "SELECT OnHandQuantity FROM dbo.InventoryLots WHERE Id = @lot", new { lot });

    /// <summary>Số dư, tổng lô và sổ cái của vật tư phải bằng nhau.</summary>
    private async Task AssertBooksMatchAsync(int material)
    {
        var balance = await fx.DecimalAsync(fx.WarehouseDb,
            "SELECT OnHandQuantity FROM dbo.InventoryBalances WHERE MaterialId = @material AND WarehouseId = 1", new { material });
        Assert.Equal(balance, await fx.DecimalAsync(fx.WarehouseDb,
            "SELECT SUM(OnHandQuantity) FROM dbo.InventoryLots WHERE MaterialId = @material AND WarehouseId = 1", new { material }));
        Assert.Equal(balance, await fx.DecimalAsync(fx.WarehouseDb,
            "SELECT SUM(QuantityIn - QuantityOut) FROM dbo.InventoryLedger WHERE MaterialId = @material AND WarehouseId = 1", new { material }));
        Assert.Equal(balance, await fx.DecimalAsync(fx.WarehouseDb,
            "SELECT TOP 1 BalanceAfter FROM dbo.InventoryLedger WHERE MaterialId = @material AND WarehouseId = 1 ORDER BY Id DESC", new { material }));
    }

    [Theory]
    [InlineData(0, -3)]
    [InlineData(1, 5)]
    public async Task Duyet_kiem_ke_chinh_lo_so_du_va_so_cai(int skip, int variance)
    {
        var admin  = await fx.ClientAsync(fx.Warehouse, "admin");
        var lot    = await LotAsync(skip);
        var before = await OnHandAsync(lot);

        var session = await Ok(admin.PostAsJsonAsync("/api/stocktakes", new { warehouseId = 1 }));
        var id      = session.GetProperty("header").GetProperty("id").GetInt32();
        var line    = session.GetProperty("lines").EnumerateArray()
            .Single(l => l.GetProperty("lotId").GetInt32() == lot).GetProperty("id").GetInt32();

        await Ok(admin.PostAsJsonAsync($"/api/stocktakes/lines/{line}/count", new { countedQty = before + variance, adjustmentReason = "Đếm lại" }));
        await Fails(admin.PostAsync($"/api/stocktakes/{id}/approve", null), HttpStatusCode.Conflict);
        await Ok(admin.PostAsync($"/api/stocktakes/{id}/submit", null));
        await Ok(admin.PostAsync($"/api/stocktakes/{id}/approve", null));
        await Fails(admin.PostAsync($"/api/stocktakes/{id}/approve", null), HttpStatusCode.Conflict);

        Assert.Equal(before + variance, await OnHandAsync(lot));
        await AssertBooksMatchAsync(await MaterialAsync(lot));
    }

    private async Task<int> ApprovedReturnAsync(HttpClient admin, object line)
    {
        var id = (await Ok(admin.PostAsJsonAsync("/api/vendor-returns", new
        {
            supplierId = 1, warehouseId = 1, reason = "Hàng lỗi", lines = new[] { line }
        }))).GetProperty("header").GetProperty("id").GetInt32();
        await Ok(admin.PostAsync($"/api/vendor-returns/{id}/approve", null));
        return id;
    }

    [Fact]
    public async Task Hang_trong_kien_phai_chi_ro_kien_va_so_kien_khong_vuot_lo()
    {
        var admin    = await fx.ClientAsync(fx.Warehouse, "admin");
        var lot      = await fx.ScalarAsync(fx.WarehouseDb,
            """
            SELECT TOP 1 l.Id FROM dbo.InventoryLots l
            WHERE l.WarehouseId = 1 AND l.MaterialId > 3 AND l.OnHandQuantity > 0
              AND l.OnHandQuantity = (SELECT SUM(Quantity) FROM dbo.Packages p WHERE p.LotId = l.Id AND p.Status = N'Available')
            ORDER BY l.Id DESC
            """);
        var material = await MaterialAsync(lot);
        var before   = await OnHandAsync(lot);
        var package  = await fx.ScalarAsync(fx.WarehouseDb, "SELECT MAX(Id) FROM dbo.Packages WHERE LotId = @lot AND Status = N'Available'", new { lot });
        var quantity = await fx.DecimalAsync(fx.WarehouseDb, "SELECT Quantity FROM dbo.Packages WHERE Id = @package", new { package });

        var vague = await ApprovedReturnAsync(admin, new { materialId = material, returnQuantity = 1, lotId = lot });
        await Fails(admin.PostAsync($"/api/vendor-returns/{vague}/dispatch", null), HttpStatusCode.Conflict);

        var exact = await ApprovedReturnAsync(admin, new { materialId = material, returnQuantity = quantity, packageId = package });
        await Ok(admin.PostAsync($"/api/vendor-returns/{exact}/dispatch", null));

        Assert.Equal(before - quantity, await OnHandAsync(lot));
        Assert.Equal(await OnHandAsync(lot), await fx.DecimalAsync(fx.WarehouseDb,
            "SELECT ISNULL(SUM(Quantity), 0) FROM dbo.Packages WHERE LotId = @lot AND Status = N'Available'", new { lot }));
        await AssertBooksMatchAsync(material);
    }

    [Fact]
    public async Task Xuat_tra_NCC_tru_ton_dung_mot_lan_ke_ca_khi_bam_cung_luc()
    {
        var admin    = await fx.ClientAsync(fx.Warehouse, "admin");
        var lot      = await fx.ScalarAsync(fx.WarehouseDb,
            """
            SELECT TOP 1 l.Id FROM dbo.InventoryLots l
            WHERE l.WarehouseId = 1 AND l.MaterialId > 3 AND l.Status = N'Active' AND l.OnHandQuantity - 2 >=
                  ISNULL((SELECT SUM(Quantity) FROM dbo.Packages p WHERE p.LotId = l.Id AND p.Status IN (N'Available', N'Quarantine', N'Damaged')), 0)
            ORDER BY l.Id
            """);
        var material = await MaterialAsync(lot);
        var before   = await OnHandAsync(lot);
        var id       = await ApprovedReturnAsync(admin, new { materialId = material, returnQuantity = 2, lotId = lot });

        var results = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => admin.PostAsync($"/api/vendor-returns/{id}/dispatch", null)));

        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.All(results.Where(r => !r.IsSuccessStatusCode), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Equal(before - 2, await OnHandAsync(lot));
        await AssertBooksMatchAsync(material);
        await Ok(admin.PostAsync($"/api/vendor-returns/{id}/complete", null));
        await Fails(admin.PostAsync($"/api/vendor-returns/{id}/cancel", null), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Tra_NCC_qua_ton_thi_khong_doi_gi()
    {
        var admin    = await fx.ClientAsync(fx.Warehouse, "admin");
        var lot      = await LotAsync(3);
        var material = await MaterialAsync(lot);
        var id       = await ApprovedReturnAsync(admin, new { materialId = material, returnQuantity = 9_999_999 });

        await Fails(admin.PostAsync($"/api/vendor-returns/{id}/dispatch", null), HttpStatusCode.Conflict);

        Assert.Equal(1, await fx.ScalarAsync(fx.WarehouseDb,
            "SELECT COUNT(1) FROM dbo.VendorReturns WHERE Id = @id AND Status = N'Approved'", new { id }));
        await AssertBooksMatchAsync(material);
        await Fails(admin.PostAsync("/api/vendor-returns/999999/approve", null), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Kien_hang_qua_IQC_cat_vao_bin_roi_tra_mot_phan()
    {
        var staff    = await fx.ClientAsync(fx.Warehouse, "warehouse");
        var package  = await fx.ScalarAsync(fx.WarehouseDb,
            """
            SELECT TOP 1 p.Id FROM dbo.Packages p JOIN dbo.InventoryLots l ON l.Id = p.LotId
            WHERE p.WarehouseId = 1 AND p.MaterialId > 3 AND p.Status = N'Available' AND p.Quantity >= 5 AND l.OnHandQuantity >= p.Quantity
            ORDER BY p.Id DESC
            """);
        var material = await fx.ScalarAsync(fx.WarehouseDb, "SELECT MaterialId FROM dbo.Packages WHERE Id = @package", new { package });
        var quantity = await fx.DecimalAsync(fx.WarehouseDb, "SELECT Quantity FROM dbo.Packages WHERE Id = @package", new { package });
        var bin      = await fx.ScalarAsync(fx.WarehouseDb, "SELECT TOP 1 Id FROM dbo.BinReplicas WHERE WarehouseId = 1 AND IsActive = 1 ORDER BY Id DESC");
        var otherBin = await fx.ScalarAsync(fx.WarehouseDb, "SELECT TOP 1 Id FROM dbo.BinReplicas WHERE WarehouseId <> 1 AND IsActive = 1");
        Task<int> InStatus(string status) => fx.ScalarAsync(fx.WarehouseDb,
            "SELECT COUNT(1) FROM dbo.Packages WHERE Id = @package AND Status = @status", new { package, status });

        var iqc = (await Ok(staff.PostAsJsonAsync("/api/iqc", new { warehouseId = 1, materialId = material, inspectedQty = quantity, packageId = package })))
            .GetProperty("id").GetInt32();
        Assert.Equal(1, await InStatus("Quarantine"));

        await Fails(staff.PostAsJsonAsync($"/api/iqc/{iqc}/complete", new { passedQty = quantity, rejectedQty = 1, scrapQty = 0 }), HttpStatusCode.UnprocessableEntity);
        await Ok(staff.PostAsJsonAsync($"/api/iqc/{iqc}/complete", new { passedQty = quantity, rejectedQty = 0, scrapQty = 0 }));
        await Fails(staff.PostAsJsonAsync($"/api/iqc/{iqc}/complete", new { passedQty = 1, rejectedQty = 0, scrapQty = 0 }), HttpStatusCode.Conflict);

        var task = (await Ok(staff.GetAsync("/api/putaway"))).EnumerateArray()
            .Single(t => t.GetProperty("iqcInspectionId").GetInt32() == iqc).GetProperty("id").GetInt32();
        await Fails(staff.PostAsJsonAsync($"/api/putaway/{task}/complete", new { toBinId = otherBin, movedQty = quantity }), HttpStatusCode.UnprocessableEntity);

        var scan = new { toBinId = bin, movedQty = quantity, scanId = Guid.NewGuid() };
        await Ok(staff.PostAsJsonAsync($"/api/putaway/{task}/complete", scan));
        await Ok(staff.PostAsJsonAsync($"/api/putaway/{task}/complete", scan)); // quét lặp do mạng chập chờn
        Assert.Equal(1, await InStatus("Available"));

        var admin = await fx.ClientAsync(fx.Warehouse, "admin");
        var rtv   = await ApprovedReturnAsync(admin, new { materialId = material, returnQuantity = 1, packageId = package });
        await Ok(admin.PostAsync($"/api/vendor-returns/{rtv}/dispatch", null));
        Assert.Equal(quantity - 1, await fx.DecimalAsync(fx.WarehouseDb, "SELECT Quantity FROM dbo.Packages WHERE Id = @package", new { package }));
        await AssertBooksMatchAsync(material);
    }

    [Fact]
    public async Task Requester_khong_vao_duoc_bon_man_kho()
    {
        var requester = await fx.ClientAsync(fx.Warehouse, "requester");
        foreach (var path in new[] { "iqc", "putaway", "vendor-returns", "stocktakes" })
        {
            await Fails(requester.GetAsync($"/api/{path}"), HttpStatusCode.Forbidden);
        }
    }
}

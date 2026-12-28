using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Xunit;

namespace MMS.IntegrationTests;

/// <summary>Quy tắc nghiệp vụ theo mã case trong docs/KICH_BAN_TEST.md.</summary>
[Collection("services")]
public sealed class BusinessRuleTests(ServicesFixture fx)
{
    private const int Bearing = 10; // MAT-001: kiện 10, FIFO, ba lô ở kho 1
    private const int Loose   = 3;  // MAT-014: không chia kiện
    private const int LooseSupplier = 10;

    // ---------------------------------------------------------------- công cụ --

    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    /// <summary>Bị từ chối đúng lý do. Chỉ nhìn mã HTTP thì lỗi khác cũng lọt qua.</summary>
    private static async Task Fails(Task<HttpResponseMessage> call, params string[] codes)
    {
        var response = await call;
        var body     = await response.Content.ReadAsStringAsync();
        Assert.False(response.IsSuccessStatusCode, "Đáng ra phải bị từ chối: " + body);
        Assert.True((int)response.StatusCode < 500, body);
        Assert.Contains(JsonDocument.Parse(body).RootElement.GetProperty("code").GetString(), codes);
    }

    private static Task<HttpResponseMessage> Post(HttpClient client, string path, object? body = null) =>
        client.PostAsJsonAsync("/api/" + path, body ?? new { });

    private Task<HttpClient> Req(string user) => fx.ClientAsync(fx.Requisition, user);
    private Task<HttpClient> Wh(string user)  => fx.ClientAsync(fx.Warehouse, user);
    private Task<HttpClient> Pro(string user) => fx.ClientAsync(fx.Procurement, user);

    private static Task Until(Func<Task<bool>> condition) => ServicesFixture.EventuallyAsync(condition);

    private Task<decimal> Reserved(int department = 1) => fx.DecimalAsync(fx.RequisitionDb,
        "SELECT SUM(ReservedAmount) FROM dbo.DepartmentBudgets WHERE DepartmentId = @department", new { department });

    private static object Request(int material, decimal quantity) => new
    {
        warehouseId = 1, purpose = "Test", lines = new[] { new { materialId = material, requestedQuantity = quantity } }
    };

    private async Task<(int Id, string Number, int Line)> SubmittedAsync(int material, decimal quantity)
    {
        var requester = await Req("requester");
        var created   = await Ok(Post(requester, "issue-requests", Request(material, quantity)));
        var id        = created.GetProperty("id").GetInt32();
        await Ok(Post(requester, $"issue-requests/{id}/submit"));
        return (id, created.GetProperty("requestNumber").GetString()!, created.GetProperty("lines")[0].GetProperty("id").GetInt32());
    }

    private async Task<(int Id, string Number, int Line)> ApprovedAsync(int material, decimal quantity)
    {
        var doc = await SubmittedAsync(material, quantity);
        await Ok(Post(await Req("leader"), $"issue-requests/{doc.Id}/leader-approve"));
        await Ok(Post(await Req("gps"), $"issue-requests/{doc.Id}/gps-approve"));
        await Until(async () => await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.PickOrders WHERE Id = @Id", new { doc.Id }) == 1);
        return doc;
    }

    private async Task<(HttpClient Keeper, int Id, int Line)> ClaimedAsync(int material, decimal quantity)
    {
        var (id, number, line) = await ApprovedAsync(material, quantity);
        var keeper = await Wh("warehouse");
        await Ok(Post(keeper, "picking/claim", new { requestNumber = number }));
        return (keeper, id, line);
    }

    /// <summary>Kiện nguyên, chưa ai quét, của lô cũ nhất hoặc mới nhất.</summary>
    private async Task<string> PackageAsync(int material, bool oldest, int skip = 0)
    {
        var id = await fx.ScalarAsync(fx.WarehouseDb,
            $"""
            SELECT p.Id FROM dbo.Packages p JOIN dbo.InventoryLots l ON l.Id = p.LotId
            WHERE p.MaterialId = @material AND p.WarehouseId = 1 AND p.Status = N'Available' AND p.Quantity = 10
              AND NOT EXISTS (SELECT 1 FROM dbo.PickingScans s WHERE s.PackageId = p.Id AND s.VoidedAt IS NULL)
            ORDER BY l.ReceiptDate {(oldest ? "" : "DESC")}, p.Id OFFSET @skip ROWS FETCH NEXT 1 ROWS ONLY
            """, new { material, skip });
        var row = await Ok((await Wh("admin")).GetAsync($"/api/inventory/packages?page=1&pageSize=200&materialId={material}"));
        return row.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("id").GetInt32() == id)
            .GetProperty("packageNumber").GetString()!;
    }

    private static object Scan(string package) => new { scanId = Guid.NewGuid(), packageNumber = package };

    private static object Order(params object[] lines) => new
    {
        supplierId = 1, supplierName = "x", warehouseId = 1, orderDate = "2026-12-01", lines
    };

    private async Task<(int Id, int Line)> SentOrderAsync(int material, decimal quantity)
    {
        var buyer = await Pro("buyer");
        var order = await Ok(Post(buyer, "purchase-orders", Order(new { materialId = material, orderedQuantity = quantity, unitPrice = 1000 })));
        var id    = order.GetProperty("id").GetInt32();
        await Ok(Post(buyer, $"purchase-orders/{id}/submit"));
        await Ok(Post(buyer, $"purchase-orders/{id}/send"));
        await Until(async () => await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.ReceivingOrders WHERE Id = @id", new { id }) == 1);
        return (id, order.GetProperty("lines")[0].GetProperty("id").GetInt32());
    }

    private Task<decimal> OnHand(int material) => fx.DecimalAsync(fx.WarehouseDb,
        "SELECT ISNULL(SUM(OnHandQuantity), 0) FROM dbo.InventoryBalances WHERE MaterialId = @material AND WarehouseId = 1", new { material });

    // ------------------------------------------------------- A1. phân quyền --

    [Fact]
    public async Task AUTH_01_Sai_mat_khau_va_sai_ten_bao_giong_nhau()
    {
        var client = fx.Identity.CreateClient();
        var wrong  = await Post(client, "auth/login", new { userName = "requester", password = "sai" });
        var ghost  = await Post(client, "auth/login", new { userName = "khong_co", password = "sai" });

        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, ghost.StatusCode);
        async Task<string?> Detail(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("detail").GetString();
        Assert.Equal(await Detail(wrong), await Detail(ghost));
    }

    [Fact]
    public async Task AUTH_02_Khoa_tai_khoan_thi_khong_dang_nhap_duoc()
    {
        var admin = await fx.ClientAsync(fx.Identity, "admin");
        var id    = await fx.ScalarAsync(fx.IdentityDb, "SELECT Id FROM dbo.Users WHERE UserName = 'hse_req'");
        await fx.LoginAsync("hse_req");

        Assert.True((await Post(admin, $"users/{id}/deactivate")).IsSuccessStatusCode);
        await Assert.ThrowsAsync<HttpRequestException>(() => fx.LoginAsync("hse_req"));

        Assert.True((await Post(admin, $"users/{id}/activate")).IsSuccessStatusCode);
        await fx.LoginAsync("hse_req");
    }

    [Fact]
    public async Task AUTH_05_Moi_vai_chi_lam_viec_cua_minh()
    {
        (Func<string, Task<HttpClient>> Service, string User, string Path)[] forbidden =
        [
            (Req, "leader",     "issue-requests"),
            (Req, "viewer",     "issue-requests"),
            (Req, "requester",  "issue-requests/1/leader-approve"),
            (Req, "leader",     "issue-requests/1/gps-approve"),
            (Req, "gps",        "issue-requests/1/leader-approve"),
            (Req, "leader",     "budgets/adjustments"),
            (Req, "accounting", "issue-approval-rules"),
            (Wh,  "requester",  "picking/claim"),
            (Wh,  "buyer",      "picking/claim"),
            (Wh,  "warehouse",  "picking/1/force-release"),
            (Wh,  "warehouse",  "stocktakes/1/approve"),
            (Wh,  "gps",        "sap/periods/1/close"),
            (Pro, "requester",  "purchase-orders"),
            (Pro, "warehouse",  "purchase-orders"),
            (Pro, "buyer",      "purchase-requests/1/approve"),
            (Pro, "buyer",      "po-month/1/approve"),
        ];

        var open = new List<string>();
        foreach (var (service, user, path) in forbidden)
        {
            var status = (await Post(await service(user), path)).StatusCode;
            if (status != HttpStatusCode.Forbidden) open.Add($"{user} {path}: {(int)status}");
        }

        Assert.Empty(open);
    }

    // --------------------------------------------- A2. yêu cầu xuất và duyệt --

    [Fact]
    public async Task ISS_01_Phieu_rong_trung_vat_tu_hoac_so_luong_khong_duong_bi_tu_choi()
    {
        var requester = await Req("requester");
        object With(params object[] lines) => new { warehouseId = 1, purpose = "Test", lines };

        await Fails(Post(requester, "issue-requests", With()), "REQUEST_EMPTY", "VALIDATION_FAILED");
        await Fails(Post(requester, "issue-requests", Request(Bearing, 0)), "VALIDATION_FAILED");
        await Fails(Post(requester, "issue-requests", Request(Bearing, -5)), "VALIDATION_FAILED");
        await Fails(Post(requester, "issue-requests", With(
            new { materialId = Bearing, requestedQuantity = 1 }, new { materialId = Bearing, requestedQuantity = 2 })), "VALIDATION_FAILED");
    }

    [Fact]
    public async Task ISS_02_Khong_nhay_coc_buoc_duyet_va_khong_sua_phieu_da_gui()
    {
        var (id, _, _) = await SubmittedAsync(Bearing, 1);
        var requester  = await Req("requester");
        var version    = (await Ok(requester.GetAsync($"/api/issue-requests/{id}"))).GetProperty("rowVersion").GetString();

        await Fails(Post(await Req("gps"), $"issue-requests/{id}/gps-approve"), "INVALID_STATUS_TRANSITION");
        await Fails(requester.PutAsJsonAsync($"/api/issue-requests/{id}", new
        {
            warehouseId = 1, purpose = "Sửa lén", rowVersion = version, lines = new[] { new { materialId = Bearing, requestedQuantity = 99 } }
        }), "REQUEST_NOT_EDITABLE");
        await Fails(requester.DeleteAsync($"/api/issue-requests/{id}"), "INVALID_STATUS_TRANSITION");
    }

    [Fact]
    public async Task ISS_03_Leader_khong_duoc_phan_thi_khong_duyet_duoc()
    {
        var (id, _, _) = await SubmittedAsync(Bearing, 1);

        await Fails(Post(await Req("leader2"), $"issue-requests/{id}/leader-approve"), "DEPARTMENT_MISMATCH");   // khác phòng
        await Fails(Post(await Req("leader_sx2"), $"issue-requests/{id}/leader-approve"), "FORBIDDEN");          // cùng phòng, khác tổ
        await Ok(Post(await Req("leader"), $"issue-requests/{id}/leader-approve"));
    }

    [Fact]
    public async Task ISS_04_Leader_duyet_giu_tien_va_GPS_tu_choi_tra_du()
    {
        var before     = await Reserved();
        var (id, _, _) = await SubmittedAsync(Bearing, 2);
        Assert.Equal(before, await Reserved());

        var approved = await Ok(Post(await Req("leader"), $"issue-requests/{id}/leader-approve"));
        Assert.Equal(before + 200_000, await Reserved());

        // Màn chi tiết thay cả phiếu bằng câu trả lời này, nên phải đủ như lúc mở phiếu.
        var opened = await Ok((await Req("leader")).GetAsync($"/api/issue-requests/{id}"));
        Assert.Equal(JsonValueKind.String, opened.GetProperty("wbsCode").ValueKind);
        Assert.Equal(opened.ToString(), approved.ToString());

        var gps = await Req("gps");
        await Fails(Post(gps, $"issue-requests/{id}/gps-reject", new { comment = " " }), "REASON_REQUIRED", "VALIDATION_FAILED");
        Assert.Equal(before + 200_000, await Reserved());

        await Ok(Post(gps, $"issue-requests/{id}/gps-reject", new { comment = "Không cần thiết" }));
        Assert.Equal(before, await Reserved());
    }

    [Fact]
    public async Task ISS_05_Vuot_ngan_sach_thi_chan_va_khong_giu_dong_nao()
    {
        var before     = await Reserved();
        var (id, _, _) = await SubmittedAsync(Bearing, 5_000); // 500 triệu, phòng chỉ được cấp 100 triệu

        var response = await Post(await Req("leader"), $"issue-requests/{id}/leader-approve");
        var body     = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Contains("BUDGET_INSUFFICIENT", body);
        Assert.Contains("shortfallAmount", body);

        Assert.Equal(before, await Reserved());
        Assert.Equal(1, await fx.ScalarAsync(fx.RequisitionDb,
            "SELECT COUNT(1) FROM dbo.IssueRequests WHERE Id = @id AND ApprovalStatus = 'Submitted'", new { id }));
    }

    [Fact]
    public async Task ISS_06_Bam_duyet_nhieu_lan_cung_luc_chi_giu_tien_mot_lan()
    {
        var before     = await Reserved();
        var (id, _, _) = await SubmittedAsync(Bearing, 1);
        var leader     = await Req("leader");

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Post(leader, $"issue-requests/{id}/leader-approve")));

        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.DoesNotContain(results, r => (int)r.StatusCode >= 500);
        Assert.Equal(before + 100_000, await Reserved());
    }

    [Fact]
    public async Task ISS_07_Chi_chu_phieu_xoa_duoc_phieu_nhap()
    {
        var requester = await Req("requester");
        var id        = (await Ok(Post(requester, "issue-requests", Request(Bearing, 1)))).GetProperty("id").GetInt32();

        await Fails((await Req("req_line2")).DeleteAsync($"/api/issue-requests/{id}"), "FORBIDDEN", "NOT_REQUEST_OWNER");
        await Fails(Post(await Req("req_line2"), $"issue-requests/{id}/submit"), "FORBIDDEN", "NOT_REQUEST_OWNER");
        Assert.True((await requester.DeleteAsync($"/api/issue-requests/{id}")).IsSuccessStatusCode);
    }

    // ---------------------------------------------------------- A3. lấy hàng --

    [Fact]
    public async Task PICK_01_Hai_thu_kho_cung_nhan_thi_chi_mot_nguoi_duoc()
    {
        var (id, number, _) = await ApprovedAsync(Bearing, 10);
        HttpClient[] keepers = [await Wh("warehouse"), await Wh("warehouse2")];

        var claims = await Task.WhenAll(keepers.Select(k => Post(k, "picking/claim", new { requestNumber = number })));

        Assert.Single(claims, r => r.IsSuccessStatusCode);
        var loser = keepers[claims[0].IsSuccessStatusCode ? 1 : 0];
        await Fails(Post(loser, $"picking/{id}/scan-package", Scan(await PackageAsync(Bearing, oldest: true))), "NOT_CLAIM_OWNER");
    }

    [Fact]
    public async Task PICK_02_Phieu_chua_duyet_xong_thi_kho_khong_lay_duoc()
    {
        var (id, number, _) = await SubmittedAsync(Bearing, 1);
        await Ok(Post(await Req("leader"), $"issue-requests/{id}/leader-approve"));
        await Fails(Post(await Wh("warehouse"), "picking/claim", new { requestNumber = number }), "NOT_FOUND", "REQUEST_NOT_PICKABLE");
    }

    [Fact]
    public async Task PICK_03_Lo_cu_con_hang_thi_khong_duoc_lay_lo_moi()
    {
        var (keeper, id, _) = await ClaimedAsync(Bearing, 10);
        await Fails(Post(keeper, $"picking/{id}/scan-package", Scan(await PackageAsync(Bearing, oldest: false))), "FIFO_VIOLATION");
        await Ok(Post(keeper, $"picking/{id}/scan-package", Scan(await PackageAsync(Bearing, oldest: true))));
    }

    [Fact]
    public async Task PICK_04_Quet_lap_sai_vat_tu_hoac_vuot_so_deu_bi_chan()
    {
        var (keeper, id, _) = await ClaimedAsync(Bearing, 15);
        var first = await PackageAsync(Bearing, oldest: true);
        await Ok(Post(keeper, $"picking/{id}/scan-package", Scan(first)));

        await Fails(Post(keeper, $"picking/{id}/scan-package", Scan(first)), "PACKAGE_ALREADY_SCANNED");
        await Fails(Post(keeper, $"picking/{id}/scan-package", Scan(await PackageAsync(Bearing, oldest: true))), "EXCEEDS_REQUESTED");
        await Fails(Post(keeper, $"picking/{id}/scan-package", Scan(await PackageAsync(4, oldest: true))), "MATERIAL_NOT_IN_REQUEST");
        await Fails(Post(keeper, $"picking/{id}/scan-package", Scan("KHONG-CO")), "PACKAGE_NOT_FOUND");
        Assert.Equal(10, await fx.DecimalAsync(fx.WarehouseDb,
            "SELECT SUM(Quantity) FROM dbo.PickingScans WHERE IssueRequestId = @id AND VoidedAt IS NULL", new { id }));
    }

    [Fact]
    public async Task PICK_05_Bo_quet_phai_co_ly_do_va_quet_lai_duoc()
    {
        var (keeper, id, _) = await ClaimedAsync(Bearing, 10);
        var package = await PackageAsync(Bearing, oldest: true);
        await Ok(Post(keeper, $"picking/{id}/scan-package", Scan(package)));
        var scan = await fx.ScalarAsync(fx.WarehouseDb, "SELECT Id FROM dbo.PickingScans WHERE IssueRequestId = @id", new { id });

        await Fails(Post(keeper, $"picking/{id}/scans/{scan}/void", new { reason = "" }), "REASON_REQUIRED", "VALIDATION_FAILED");
        await Ok(Post(keeper, $"picking/{id}/scans/{scan}/void", new { reason = "Quét nhầm" }));
        await Fails(Post(keeper, $"picking/{id}/scans/{scan}/void", new { reason = "Lần hai" }), "SCAN_ALREADY_VOIDED");
        await Ok(Post(keeper, $"picking/{id}/scan-package", Scan(package)));
    }

    [Fact]
    public async Task PICK_06_Chua_lay_thi_khong_chot_va_lay_thieu_phai_co_ly_do()
    {
        var (keeper, id, _) = await ClaimedAsync(Bearing, 20);
        await Fails(Post(keeper, $"picking/{id}/complete", new { closeShort = false }), "NOTHING_PICKED");

        await Ok(Post(keeper, $"picking/{id}/scan-package", Scan(await PackageAsync(Bearing, oldest: true))));
        await Fails(Post(keeper, $"picking/{id}/complete", new { closeShort = false }), "PICKING_INCOMPLETE");
        await Fails(Post(keeper, $"picking/{id}/complete", new { closeShort = true }), "REASON_REQUIRED");
    }

    [Fact]
    public async Task PICK_07_Xuat_du_theo_kien_thi_ton_lo_kien_va_so_cung_giam()
    {
        var before          = await OnHand(Bearing);
        var (keeper, id, _) = await ClaimedAsync(Bearing, 20);
        for (var i = 0; i < 2; i++)
        {
            await Ok(Post(keeper, $"picking/{id}/scan-package", Scan(await PackageAsync(Bearing, oldest: true))));
        }

        await Ok(Post(keeper, $"picking/{id}/complete", new { closeShort = false }));
        await Fails(Post(keeper, $"picking/{id}/complete", new { closeShort = false }), "ALREADY_ISSUED", "NO_ACTIVE_CLAIM");

        Assert.Equal(before - 20, await OnHand(Bearing));
        Assert.Equal(before - 20, await fx.DecimalAsync(fx.WarehouseDb,
            "SELECT SUM(OnHandQuantity) FROM dbo.InventoryLots WHERE MaterialId = @Bearing AND WarehouseId = 1", new { Bearing }));
        Assert.Equal(before - 20, await fx.DecimalAsync(fx.WarehouseDb,
            "SELECT SUM(QuantityIn - QuantityOut) FROM dbo.InventoryLedger WHERE MaterialId = @Bearing AND WarehouseId = 1", new { Bearing }));
        Assert.Equal(2, await fx.ScalarAsync(fx.WarehouseDb,
            "SELECT COUNT(1) FROM dbo.Packages p JOIN dbo.PickingScans s ON s.PackageId = p.Id WHERE s.IssueRequestId = @id AND p.Status = N'Issued'", new { id }));
    }

    // ---------------------------------------------------------- A4. mua hàng --

    private static object Need(int material, decimal quantity) => new
    {
        warehouseId = 1, purpose = "Bổ sung tồn",
        lines = new[] { new { materialId = material, suggestedSupplierId = 1, requestedQuantity = quantity, estimatedUnitPrice = 1000 } }
    };

    [Fact]
    public async Task PUR_01_PR_duyet_xong_moi_ra_PO_va_chi_ra_mot_lan()
    {
        var buyer = await Pro("buyer");
        var id    = (await Ok(Post(buyer, "purchase-requests", Need(Loose, 7)))).GetProperty("id").GetInt32();
        var convert = new { defaultSupplierId = 1 };

        await Fails(Post(buyer, $"purchase-requests/{id}/convert-to-po", convert), "INVALID_STATUS_TRANSITION");
        await Ok(Post(buyer, $"purchase-requests/{id}/submit"));
        await Fails(Post(buyer, $"purchase-requests/{id}/convert-to-po", convert), "INVALID_STATUS_TRANSITION");
        await Ok(Post(await Pro("pm"), $"purchase-requests/{id}/approve"));

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(buyer, $"purchase-requests/{id}/convert-to-po", convert)));
        var orders  = await results.Single(r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<JsonElement>();
        var line    = Assert.Single(Assert.Single(orders.EnumerateArray()).GetProperty("lines").EnumerateArray());
        Assert.Equal((Loose, 7m), (line.GetProperty("materialId").GetInt32(), line.GetProperty("orderedQuantity").GetDecimal()));
    }

    [Fact]
    public async Task PUR_02_Tu_choi_PR_phai_co_ly_do()
    {
        var buyer = await Pro("buyer");
        var pm    = await Pro("pm");
        var id    = (await Ok(Post(buyer, "purchase-requests", Need(Loose, 1)))).GetProperty("id").GetInt32();
        await Ok(Post(buyer, $"purchase-requests/{id}/submit"));

        await Fails(Post(pm, $"purchase-requests/{id}/reject", new { reason = " " }), "REASON_REQUIRED", "VALIDATION_FAILED");
        await Ok(Post(pm, $"purchase-requests/{id}/reject", new { reason = "Còn đủ tồn" }));
        await Fails(Post(buyer, $"purchase-requests/{id}/convert-to-po", new { defaultSupplierId = 1 }), "INVALID_STATUS_TRANSITION");
    }

    private static object Plan(int month, decimal quantity) => new
    {
        planYear = 2031, planMonth = month, warehouseId = 1,
        items = new[] { new { materialId = Loose, supplierId = LooseSupplier, plannedQuantity = quantity, unitPrice = 1000 } }
    };

    [Fact]
    public async Task PUR_03_Ke_hoach_thang_phai_duyet_va_khong_dat_qua_so_ke_hoach()
    {
        var buyer = await Pro("buyer");
        var id    = (await Ok(Post(buyer, "po-month", Plan(1, 30)))).GetProperty("id").GetInt32();

        await Fails(Post(buyer, $"po-month/{id}/create-purchase-orders"), "INVALID_STATUS_TRANSITION");
        await Ok(Post(buyer, $"po-month/{id}/submit"));
        await Ok(Post(await Pro("pm"), $"po-month/{id}/approve"));

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(buyer, $"po-month/{id}/create-purchase-orders")));
        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.DoesNotContain(results, r => (int)r.StatusCode >= 500);
        await Fails(Post(buyer, $"po-month/{id}/create-purchase-orders"), "VALIDATION_FAILED", "INVALID_STATUS_TRANSITION");
    }

    [Fact]
    public async Task PUR_04_Moi_kho_moi_thang_mot_ke_hoach()
    {
        var buyer = await Pro("buyer");
        await Ok(Post(buyer, "po-month", Plan(2, 5)));
        await Fails(Post(buyer, "po-month", Plan(2, 9)), "DUPLICATE_CODE");
    }

    private Task<decimal> OrderedAsync(int plan) => fx.DecimalAsync(fx.ProcurementDb,
        "SELECT SUM(OrderedQuantity) FROM dbo.MonthlyPurchasePlanItems WHERE PlanId = @plan", new { plan });

    private async Task<(int Plan, int Request, int Line)> PlannedInboundAsync(HttpClient admin, int month, decimal quantity)
    {
        var plan = (await Ok(Post(admin, "po-month", Plan(month, quantity)))).GetProperty("id").GetInt32();
        await Ok(Post(admin, $"po-month/{plan}/submit"));
        await Ok(Post(admin, $"po-month/{plan}/approve"));

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(admin, $"po-month/{plan}/generate-inbound-requests")));
        var created = await results.Single(r => r.IsSuccessStatusCode).Content.ReadFromJsonAsync<JsonElement>();
        Assert.DoesNotContain(results, r => (int)r.StatusCode >= 500);
        return (plan, created[0].GetProperty("id").GetInt32(), created[0].GetProperty("lines")[0].GetProperty("id").GetInt32());
    }

    [Fact]
    public async Task PUR_08_Ke_hoach_thang_khong_sinh_trung_phieu_nhap()
    {
        var admin = await Pro("admin");
        var (plan, request, _) = await PlannedInboundAsync(admin, 3, 30);
        await Fails(Post(admin, $"po-month/{plan}/generate-inbound-requests"), "VALIDATION_FAILED");
        await Fails(Post(admin, $"po-month/{plan}/create-purchase-orders"), "VALIDATION_FAILED"); // PO và phiếu nhập dùng chung một trần
        Assert.Equal(30, await OrderedAsync(plan));

        var detail = await Ok(admin.GetAsync($"/api/po-month/{plan}"));
        Assert.Equal(request, Assert.Single(detail.GetProperty("linkedInbounds").EnumerateArray()).GetProperty("id").GetInt32());

        // Sửa phiếu nháp bớt số lượng thì trả phần dư, hủy thì trả hết.
        await Ok(admin.PutAsJsonAsync($"/api/inbound-requests/{request}", new
        {
            inboundType = "PurchaseOrder", warehouseId = 1, supplierId = LooseSupplier, purpose = "Bớt",
            lines = new[] { new { materialId = Loose, requestedQuantity = 12 } }
        }));
        Assert.Equal(12, await OrderedAsync(plan));
        await Ok(Post(admin, $"inbound-requests/{request}/cancel", new { comment = "Thôi" }));
        Assert.Equal(0, await OrderedAsync(plan));
        await Ok(Post(admin, $"po-month/{plan}/generate-inbound-requests"));
        Assert.Equal(30, await OrderedAsync(plan));
    }

    [Fact]
    public async Task PUR_09_Huy_phieu_nhap_da_nhan_do_chi_tra_ke_hoach_phan_chua_ve()
    {
        var admin = await Pro("admin");
        var (plan, request, line) = await PlannedInboundAsync(admin, 4, 30);
        await Ok(Post(admin, $"inbound-requests/{request}/submit"));
        await Ok(Post(admin, $"inbound-requests/{request}/send"));
        await Until(async () => await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.InboundOrders WHERE Id = @request", new { request }) == 1);
        await Ok(Post(await Wh("warehouse"), $"inbound-requests/{request}/receive", new { lines = new[] { new { detailId = line, receivedQuantity = 10 } } }));
        await Until(async () => await fx.ScalarAsync(fx.ProcurementDb,
            "SELECT COUNT(1) FROM dbo.InboundRequests WHERE Id = @request AND ApprovalStatus = 'PartiallyReceived'", new { request }) == 1);
        Assert.Equal(30, await OrderedAsync(plan));

        await Ok(Post(admin, $"inbound-requests/{request}/cancel", new { comment = "NCC không giao nữa" }));
        await Until(async () => await OrderedAsync(plan) == 10);
        Assert.Equal(10, (await Ok(admin.GetAsync($"/api/po-month/{plan}"))).GetProperty("items")[0].GetProperty("receivedQuantity").GetDecimal());
    }

    [Fact]
    public async Task PUR_10_Goi_y_dung_nha_cung_cap_va_chan_sai_ngay_luc_luu()
    {
        var suggested = (await Ok((await Wh("buyer")).GetAsync("/api/po-month/suggestions?warehouseId=1"))).EnumerateArray()
            .Single(s => s.GetProperty("materialId").GetInt32() == Loose);
        Assert.Equal(LooseSupplier, suggested.GetProperty("supplierId").GetInt32());

        await Fails(Post(await Pro("buyer"), "po-month", new
        {
            planYear = 2031, planMonth = 5, warehouseId = 1,
            items = new[] { new { materialId = Loose, supplierId = 1, plannedQuantity = 5, unitPrice = 1000 } }
        }), "VALIDATION_FAILED");
    }

    [Fact]
    public async Task PUR_05_PO_trung_vat_tu_so_luong_0_hoac_gia_am_bi_tu_choi()
    {
        var buyer = await Pro("buyer");
        object Line(decimal quantity, decimal price) => new { materialId = Loose, orderedQuantity = quantity, unitPrice = price };

        await Fails(Post(buyer, "purchase-orders", Order(Line(1, 1), Line(2, 1))), "PO_DUPLICATE_MATERIAL");
        await Fails(Post(buyer, "purchase-orders", Order(Line(0, 1))), "VALIDATION_FAILED");
        await Fails(Post(buyer, "purchase-orders", Order(Line(1, -1))), "VALIDATION_FAILED");
        await Fails(Post(buyer, "purchase-orders", Order()), "PO_NO_LINES", "VALIDATION_FAILED");
    }

    [Fact]
    public async Task PUR_06_PO_di_dung_thu_tu_va_da_gui_thi_khong_sua()
    {
        var buyer = await Pro("buyer");
        var line  = new { materialId = Loose, orderedQuantity = 2, unitPrice = 1000 };
        var id    = (await Ok(Post(buyer, "purchase-orders", Order(line)))).GetProperty("id").GetInt32();

        await Fails(Post(buyer, $"purchase-orders/{id}/send"), "INVALID_STATUS_TRANSITION");
        await Ok(Post(buyer, $"purchase-orders/{id}/submit"));
        await Ok(Post(buyer, $"purchase-orders/{id}/send"));

        var version = (await Ok(buyer.GetAsync($"/api/purchase-orders/{id}"))).GetProperty("rowVersion").GetString();
        using var edit = new HttpRequestMessage(HttpMethod.Put, $"/api/purchase-orders/{id}") { Content = JsonContent.Create(Order(line)) };
        edit.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        await Fails(buyer.SendAsync(edit), "PO_NOT_EDITABLE");
        await Fails(Post(buyer, $"purchase-orders/{id}/cancel", new { reason = " " }), "VALIDATION_FAILED", "REASON_REQUIRED");
    }

    // --------------------------------------------------------- A5. nhận hàng --

    [Fact]
    public async Task RCV_03_Quet_lai_kien_hoac_kien_cua_PO_khac_bi_chan()
    {
        var (mine, _)  = await SentOrderAsync(2, 40); // kiện 20
        var (other, _) = await SentOrderAsync(2, 20);
        var keeper     = await Wh("warehouse");
        async Task<string> First(int order) => (await Ok(keeper.GetAsync($"/api/purchase-orders/{order}/packages")))[0].GetProperty("packageNumber").GetString()!;
        var package = await First(mine);

        await Ok(Post(keeper, $"receiving/{mine}/scan-package", Scan(package)));
        await Fails(Post(keeper, $"receiving/{mine}/scan-package", Scan(package)), "PACKAGE_ALREADY_RECEIVED");
        await Fails(Post(keeper, $"receiving/{mine}/scan-package", Scan(await First(other))), "PACKAGE_WRONG_PO");
    }

    [Fact]
    public async Task RCV_04_Chot_thieu_phai_co_ly_do_tung_dong()
    {
        var before     = await OnHand(Loose);
        var (id, line) = await SentOrderAsync(Loose, 10);
        var keeper     = await Wh("warehouse");
        await Ok(Post(keeper, $"receiving/{id}/lines/{line}/actual-quantity", new { quantity = 6 }));

        await Fails(Post(keeper, $"receiving/{id}/confirm", new { closeShort = true }), "REASON_REQUIRED");
        Assert.Equal(before, await OnHand(Loose));
        await Fails(Post(keeper, $"receiving/{id}/lines/{line}/shortage-reason", new { shortageReasonId = 1 }), "VALIDATION_FAILED"); // lý do của lấy hàng
        await Ok(Post(keeper, $"receiving/{id}/lines/{line}/shortage-reason", new { shortageReasonId = 5 }));
        await Ok(Post(keeper, $"receiving/{id}/confirm", new { closeShort = true }));

        Assert.Equal(before + 6, await OnHand(Loose));
        await Until(async () => await fx.ScalarAsync(fx.ProcurementDb,
            "SELECT COUNT(1) FROM dbo.PurchaseOrders o JOIN dbo.PurchaseOrderDetails d ON d.PurchaseOrderId = o.Id WHERE o.Id = @id AND o.Status = 'Completed' AND d.ReceivedQuantity = 6",
            new { id }) == 1);
    }

    [Fact]
    public async Task RCV_05_Hang_hong_va_hang_tra_khong_vao_ton()
    {
        var before = await OnHand(Loose);
        var admin  = await Pro("admin");
        var doc    = await Ok(Post(admin, "inbound-requests", new
        {
            inboundType = "Sample", warehouseId = 1, purpose = "Test", lines = new[] { new { materialId = Loose, requestedQuantity = 10 } }
        }));
        var id   = doc.GetProperty("id").GetInt32();
        var line = doc.GetProperty("lines")[0].GetProperty("id").GetInt32();
        await Ok(Post(admin, $"inbound-requests/{id}/submit"));
        await Ok(Post(admin, $"inbound-requests/{id}/send"));
        await Until(async () => await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.InboundOrders WHERE Id = @id", new { id }) == 1);

        await Ok(Post(await Wh("warehouse"), $"inbound-requests/{id}/receive", new
        {
            lines = new[] { new { detailId = line, receivedQuantity = 7, damagedQuantity = 2, rejectedQuantity = 1, discrepancyReason = "Vỡ" } }
        }));

        Assert.Equal(before + 7, await OnHand(Loose));
    }

    // --------------------------------------------------------- A7. tài chính --

    [Fact]
    public async Task FIN_01_Dieu_chinh_ngan_sach_co_ly_do_va_khong_lam_am()
    {
        var accounting = await Req("accounting");
        object Adjust(decimal amount, string reason) => new { departmentId = 4, budgetPeriodId = 1, amount, reason };
        Task<decimal> Available() => fx.DecimalAsync(fx.RequisitionDb, "SELECT AvailableAmount FROM dbo.DepartmentBudgets WHERE DepartmentId = 4 AND BudgetPeriodId = 1");
        var before = await Available();

        await Fails(Post(accounting, "budgets/adjustments", Adjust(0, "x")), "VALIDATION_FAILED");
        await Fails(Post(accounting, "budgets/adjustments", Adjust(1000, " ")), "REASON_REQUIRED", "VALIDATION_FAILED");
        await Fails(Post(accounting, "budgets/adjustments", Adjust(-before - 1, "Rút quá")), "BUDGET_INSUFFICIENT");
        Assert.Equal(before, await Available());

        await Ok(Post(accounting, "budgets/adjustments", Adjust(1000, "Bổ sung")));
        await Ok(Post(accounting, "budgets/adjustments", Adjust(-1000, "Trả lại")));
        Assert.Equal(before, await Available());
    }

    private static object Allocate(params (int Department, decimal Amount)[] rows) =>
        rows.Select(r => new { departmentId = r.Department, amount = r.Amount }).ToArray();

    private static async Task AllMatched(HttpClient accounting, int period, int departments)
    {
        var rows = (await Ok(accounting.GetAsync($"/api/budgets/reconciliation?periodId={period}"))).EnumerateArray().ToList();
        Assert.Equal(departments, rows.Count);
        Assert.All(rows, row => Assert.True(row.GetProperty("isMatched").GetBoolean(), row.ToString()));
    }

    [Theory]
    [InlineData("2027-01-01T00:00:00Z")]
    [InlineData("2027-12-31T23:59:59Z")]
    public async Task FIN_06_Phieu_nam_2027_gan_dung_ky_2027_va_khong_dung_tien_2026(string now)
    {
        var period = await fx.BudgetPeriodAsync(2027);
        await using var service = fx.RequisitionAt(DateTime.Parse(now).ToUniversalTime());
        var accounting = await fx.ClientAsync(service, "accounting");
        Task<decimal> ReservedIn(int id) => fx.DecimalAsync(fx.RequisitionDb,
            "SELECT ReservedAmount FROM dbo.DepartmentBudgets WHERE DepartmentId = 1 AND BudgetPeriodId = @id", new { id });
        var (before2026, before2027) = (await ReservedIn(1), await ReservedIn(period));

        var requester = await fx.ClientAsync(service, "requester");
        var created   = await Ok(Post(requester, "issue-requests", Request(Bearing, 2)));
        var id        = created.GetProperty("id").GetInt32();
        Assert.Equal(period, created.GetProperty("budgetPeriodId").GetInt32());
        Assert.Equal("FY2027", (await Ok(accounting.GetAsync("/api/budgets/periods/current"))).GetProperty("code").GetString());

        await Ok(Post(requester, $"issue-requests/{id}/submit"));
        await Ok(Post(await fx.ClientAsync(service, "leader"), $"issue-requests/{id}/leader-approve"));
        Assert.Equal(before2027 + 200_000, await ReservedIn(period));
        await AllMatched(accounting, period, 4);

        await Ok(Post(await fx.ClientAsync(service, "gps"), $"issue-requests/{id}/gps-reject", new { reason = "Test", comment = "Test" }));
        Assert.Equal(before2027, await ReservedIn(period));
        Assert.Equal(before2026, await ReservedIn(1));
        await AllMatched(accounting, period, 4);
    }

    [Fact]
    public async Task FIN_07_Chua_co_ky_thi_khong_lap_duoc_phieu_mo_ky_xong_thi_lap_duoc()
    {
        await using var service = fx.RequisitionAt(new DateTime(2043, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        var requester  = await fx.ClientAsync(service, "requester");
        var accounting = await fx.ClientAsync(service, "accounting");
        await Fails(Post(requester, "issue-requests", Request(Bearing, 1)), "BUDGET_NOT_CONFIGURED");

        // Hai người bấm mở kỳ cùng lúc: chỉ một kỳ được tạo.
        var body    = new { year = 2043, allocations = Allocate((1, 1_000_000)) };
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Post(accounting, "budgets/periods", body)));
        Assert.Single(results, r => r.IsSuccessStatusCode);
        Assert.DoesNotContain(results, r => (int)r.StatusCode >= 500);

        var period = await fx.BudgetPeriodAsync(2043);
        Assert.Equal(period, (await Ok(Post(requester, "issue-requests", Request(Bearing, 1)))).GetProperty("budgetPeriodId").GetInt32());

        // Phòng 5 được cấp sau; phòng đã có thì phải dùng điều chỉnh.
        await Ok(Post(accounting, $"budgets/periods/{period}/allocations", new { allocations = Allocate((5, 2_000_000)) }));
        await Fails(Post(accounting, $"budgets/periods/{period}/allocations", new { allocations = Allocate((6, 1), (1, 1)) }), "CONFLICT");
        await AllMatched(accounting, period, 2);
    }

    [Fact]
    public async Task FIN_08_Mo_ky_sai_thi_bi_tu_choi_va_khong_de_lai_gi()
    {
        var accounting = await Req("accounting");
        object Open(int year, params (int, decimal)[] rows) => new { year, allocations = Allocate(rows) };

        Assert.Equal(HttpStatusCode.Forbidden, (await Post(await Req("leader"), "budgets/periods", Open(2044, (1, 1)))).StatusCode);
        await Fails(Post(accounting, "budgets/periods", Open(2026, (1, 1))), "DUPLICATE_CODE");
        await Fails(Post(accounting, "budgets/periods", Open(2044)), "VALIDATION_FAILED");
        await Fails(Post(accounting, "budgets/periods", Open(2044, (1, 0))), "VALIDATION_FAILED");
        await Fails(Post(accounting, "budgets/periods", Open(2044, (1, 1), (1, 2))), "VALIDATION_FAILED");
        await Fails(Post(accounting, "budgets/periods", Open(2044, (1, 1), (999, 1))), "VALIDATION_FAILED");
        await Fails(Post(accounting, "budgets/periods/999/allocations", new { allocations = Allocate((1, 1)) }), "BUDGET_NOT_CONFIGURED");

        Assert.Equal(0, await fx.ScalarAsync(fx.RequisitionDb, "SELECT COUNT(1) FROM dbo.BudgetPeriods WHERE Code = 'FY2044'"));
    }

    private static Task<HttpResponseMessage> ImportAsync(HttpClient client, string period)
    {
        var form = new MultipartFormDataContent { { new StringContent(period), "periodCode" } };
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(
            "MaterialCode,MaterialName,WarehouseCode,QuantityIn,QuantityOut,Amount,AveragePrice\nMAT-001,a,,20,20,3800000,95000\n"));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "sap.csv");
        return client.PostAsync("/api/sap/import", form);
    }

    private static async Task<int> PeriodAsync(HttpClient client, int month) =>
        (await Ok(Post(client, "sap/periods", new { year = 2041, month }))).GetProperty("id").GetInt32();

    [Fact]
    public async Task FIN_02_Ky_da_dong_thi_khong_nap_duoc_va_mo_lai_phai_co_ly_do()
    {
        var accounting = await Wh("accounting");
        var id         = await PeriodAsync(accounting, 1);
        await Ok(Post(accounting, $"sap/periods/{id}/close"));

        await Fails(ImportAsync(accounting, "2041-01"), "PERIOD_CLOSED");
        await Fails(Post(accounting, $"sap/periods/{id}/close"), "PERIOD_CLOSED");
        await Fails(Post(accounting, $"sap/periods/{id}/reopen", new { reason = "" }), "REASON_REQUIRED", "VALIDATION_FAILED");
        await Ok(Post(accounting, $"sap/periods/{id}/reopen", new { reason = "Nạp bổ sung" }));
        await Ok(ImportAsync(accounting, "2041-01"));
    }

    [Fact]
    public async Task FIN_03_Khong_tao_trung_ky()
    {
        var accounting = await Wh("accounting");
        await PeriodAsync(accounting, 2);
        await Fails(Post(accounting, "sap/periods", new { year = 2041, month = 2 }), "DUPLICATE_CODE");
        await Fails(Post(accounting, "sap/periods", new { year = 2041, month = 13 }), "VALIDATION_FAILED");
    }

    [Fact]
    public async Task FIN_04_Con_lech_vuot_nguong_thi_khong_dong_ky()
    {
        var accounting = await Wh("accounting");
        var id         = await PeriodAsync(accounting, 3);
        var batch      = (await Ok(ImportAsync(accounting, "2041-03"))).GetProperty("batch").GetProperty("id").GetInt32();
        await Ok(Post(accounting, $"sap/batches/{batch}/reconcile"));
        await Fails(Post(accounting, $"sap/periods/{id}/close"), "PERIOD_NOT_READY_TO_CLOSE");
    }

    // --------------------------------------------------------- A8. danh mục --

    [Fact]
    public async Task MD_01_Trung_ma_bi_tu_choi_va_ban_cu_khong_de_len_ban_moi()
    {
        var admin = (await fx.LoginAsync("admin")).MasterData;
        object New(string code) => new
        {
            materialCode = code, materialName = "Vật tư thử", categoryId = 1, uomId = 1, defaultWarehouseId = 1,
            materialRoutingType = "Normal", budgetRequired = true, packingRequired = false, masterMaterialSize = 1,
            fifoRequired = true, standardPrice = 1000, expiryDate = "2030-12-31"
        };
        await Fails(Post(admin, "materials", New("MAT-001")), "DUPLICATE_CODE");

        var created = await Ok(Post(admin, "materials", New("MAT-MD01")));
        var id      = created.GetProperty("id").GetInt32();
        object Edit(string name) => new
        {
            materialName = name, categoryId = 1, uomId = 1, defaultWarehouseId = 1, materialRoutingType = "Normal", budgetRequired = true,
            packingRequired = false, masterMaterialSize = 1, fifoRequired = true, standardPrice = 1000, isActive = true,
            expiryDate = "2030-12-31", rowVersion = created.GetProperty("rowVersion").GetString()
        };

        await Ok(admin.PutAsJsonAsync($"/api/materials/{id}", Edit("Người thứ nhất")));
        await Fails(admin.PutAsJsonAsync($"/api/materials/{id}", Edit("Người thứ hai")), "CONCURRENCY_CONFLICT");
    }
}

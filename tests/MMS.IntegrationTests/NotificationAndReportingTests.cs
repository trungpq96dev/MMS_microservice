using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MMS.BuildingBlocks;
using MMS.Contracts;
using Xunit;

namespace MMS.IntegrationTests;

[Collection("services")]
public sealed class NotificationAndReportingTests(ServicesFixture fx)
{
    private static async Task<JsonElement> Ok(Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private Task Until(string db, string sql, object args) =>
        ServicesFixture.EventuallyAsync(async () => await fx.ScalarAsync(db, sql, args) >= 1);

    private static MessageEnvelope Wrap<T>(T e, long sequence) where T : IIntegrationEvent => new(
        Guid.NewGuid(), T.RoutingKey, JsonSerializer.Serialize(e, JsonSerializerOptions.Web), sequence, DateTime.UtcNow, null);

    private async Task<int> SubmittedRequestAsync()
    {
        var requester = await fx.ClientAsync(fx.Requisition, "requester");
        var id = (await Ok(requester.PostAsJsonAsync("/api/issue-requests", new
        {
            warehouseId = 1, purpose = "Thư", lines = new[] { new { materialId = 1, requestedQuantity = 1 } }
        }))).GetProperty("id").GetInt32();
        await Ok(requester.PostAsJsonAsync($"/api/issue-requests/{id}/submit", new { }));
        return id;
    }

    [Fact]
    public async Task Gui_phieu_thi_leader_nhan_thu_va_SMTP_hong_thi_gui_lai()
    {
        fx.Mailbox.FailNext(2);
        var id = await SubmittedRequestAsync();

        await ServicesFixture.EventuallyAsync(
            async () => await fx.ScalarAsync(fx.NotificationDb,
                "SELECT COUNT(1) FROM dbo.EmailNotifications WHERE EntityId = @id AND EventType = 'RequestSubmitted' AND Status = 'Sent'", new { id }) == 1,
            () => fx.MailStateAsync(id));

        Assert.Single(fx.Mailbox.Sent, m => m.EntityId == id && m.EventType == "RequestSubmitted" && m.ToAddresses.Contains("leader"));
    }

    [Fact]
    public async Task Event_don_mua_den_hai_lan_chi_co_mot_thu_nhung_gui_lai_thi_co_them()
    {
        var dispatcher = fx.Notification.Services.GetRequiredService<InboxDispatcher>();
        var order = new PurchaseOrderSent(
            600_001, "PO-MAIL", 1, "NCC", "S", "ncc@example.test", 1, null, new DateOnly(2026, 12, 1), null, 100, null, 1, null,
            DateTime.UtcNow, DateTime.UtcNow, [new PurchaseOrderLineSent(1, 1, 2, 20, 5, 100, true, 20, null)],
            [new ExpectedPackage("PO-MAIL-01", 2, 1, null, 20)]);

        // Khác MessageId nên Inbox không lọc; DedupKey của email là lớp chặn thứ hai.
        await dispatcher.DispatchAsync(Wrap(order, 1), default);
        await dispatcher.DispatchAsync(Wrap(order, 2), default);
        Assert.Equal(1, await fx.ScalarAsync(fx.NotificationDb, "SELECT COUNT(1) FROM dbo.EmailNotifications WHERE EntityId = 600001"));

        await dispatcher.DispatchAsync(Wrap(new SupplierEmailRequested(order, new EventActor(1, "admin")), 3), default);
        Assert.Equal(2, await fx.ScalarAsync(fx.NotificationDb, "SELECT COUNT(1) FROM dbo.EmailNotifications WHERE EntityId = 600001"));
        Assert.Equal(2, await fx.ScalarAsync(fx.NotificationDb,
            "SELECT COUNT(1) FROM dbo.EmailDocuments d JOIN dbo.EmailNotifications e ON e.Id = d.EmailId WHERE e.EntityId = 600001"));
    }

    [Fact]
    public async Task Audit_cua_nhieu_service_ve_mot_cho_va_khong_trung()
    {
        var id = await SubmittedRequestAsync();
        await Until(fx.ReportingDb,
            "SELECT COUNT(1) FROM dbo.AuditLogs WHERE SourceService = 'mms-requisition' AND EntityId = @id AND Action = 'Submit'", new { id = id.ToString() });
        await Until(fx.ReportingDb, "SELECT COUNT(1) FROM dbo.AuditLogs WHERE SourceService = 'mms-identity' AND Action = 'Login'", new { });

        var dispatcher = fx.Reporting.Services.GetRequiredService<InboxDispatcher>();
        var record     = new AuditRecorded("mms-test", 7, 1, "admin", "Create", "X", "1", null, null, null, null, "d", null, DateTime.UtcNow);
        await dispatcher.DispatchAsync(Wrap(record, 1), default);
        await dispatcher.DispatchAsync(Wrap(record, 2), default);
        Assert.Equal(1, await fx.ScalarAsync(fx.ReportingDb, "SELECT COUNT(1) FROM dbo.AuditLogs WHERE SourceService = 'mms-test'"));
    }

    [Fact]
    public async Task Dashboard_van_hien_khi_mot_service_khong_tra_loi()
    {
        var admin = await fx.ClientAsync(fx.Reporting, "admin");
        var data  = default(JsonElement);

        // Lần gọi đầu có thể vượt hạn 3 giây khi service vừa khởi động trên máy chậm; số liệu phải về ở lần sau.
        await ServicesFixture.EventuallyAsync(async () =>
        {
            data = await Ok(admin.GetAsync("/api/dashboard"));
            return data.GetProperty("stats").EnumerateArray().Any(
                s => s.GetProperty("key").GetString() == "inventory" && s.GetProperty("value").GetDecimal() > 0)
                && data.GetProperty("budgets").GetArrayLength() > 0;
        });

        Assert.Contains(data.GetProperty("systemAlerts").EnumerateArray(),
            a => a.GetProperty("id").GetString() == "partial-data" && a.GetProperty("title").GetString()!.Contains("Notification"));
    }

    [Fact]
    public async Task Bo_sung_ngan_sach_tu_SAP_ghi_so_hoac_bao_that_bai()
    {
        var accounting = await fx.ClientAsync(fx.Warehouse, "accounting");
        var batch      = await ReconciledBatchAsync(accounting);
        var rows       = (await Ok(accounting.GetAsync($"/api/sap/batches/{batch}/reconciliation"))).GetProperty("rows").EnumerateArray()
            .Where(r => !r.GetProperty("withinTolerance").GetBoolean()).Select(r => r.GetProperty("materialId").GetInt32()).ToList();

        Task<JsonElement> TopUp(int material, int department) => Ok(accounting.PostAsJsonAsync($"/api/sap/batches/{batch}/adjustments", new
        {
            materialId = material, adjustmentType = "BudgetTopUp", departmentId = department, budgetPeriodId = 1, amount = 1_000_000, reason = "Cấp thêm"
        }));

        // Test khác cũng điều chỉnh ngân sách trong cùng database, nên chỉ đếm phần tăng thêm.
        Task<int> Adjustments() => fx.ScalarAsync(fx.RequisitionDb, "SELECT COUNT(1) FROM dbo.BudgetTransactions WHERE TransactionType = 'Adjustment'");
        var before = await Adjustments();

        var good = (await TopUp(rows[0], 1)).GetProperty("id").GetInt32();
        var bad  = (await TopUp(rows[1], 8)).GetProperty("id").GetInt32(); // phòng 8 chưa được cấp ngân sách

        await Until(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.AccountingAdjustments WHERE Id = @good AND BudgetTransactionId IS NOT NULL", new { good });
        await Until(fx.WarehouseDb,
            """
            SELECT COUNT(1) FROM dbo.AccountingAdjustments a JOIN dbo.ReconciliationResults r ON r.Id = a.ReconciliationResultId
            WHERE a.Id = @bad AND a.FailedReason IS NOT NULL AND r.IsResolved = 0
            """, new { bad });
        Assert.Equal(1, await Adjustments() - before);
    }

    private static async Task<int> ReconciledBatchAsync(HttpClient accounting)
    {
        // Kỳ riêng để không ảnh hưởng các test nhập xuất đang chạy trong tháng hiện tại.
        await Ok(accounting.PostAsJsonAsync("/api/sap/periods", new { year = 2040, month = 1 }));

        var csv = "MaterialCode,MaterialName,WarehouseCode,QuantityIn,QuantityOut,Amount,AveragePrice\n"
                  + "MAT-001,a,,20,20,3800000,95000\nMAT-003,b,,15,15,2461500,82050\n";
        using var form = new MultipartFormDataContent { { new StringContent("2040-01"), "periodCode" } };
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", "sap.csv");

        var id = (await Ok(accounting.PostAsync("/api/sap/import", form))).GetProperty("batch").GetProperty("id").GetInt32();
        await Ok(accounting.PostAsJsonAsync($"/api/sap/batches/{id}/reconcile", new { }));
        return id;
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MMS.BuildingBlocks;
using Xunit;

namespace MMS.IntegrationTests;

[Collection("services")]
public sealed class MasterExcelTests(ServicesFixture fx)
{
    private static readonly ClosedXmlMasterExcelCodec Codec = new();

    private static async Task<JsonElement> ImportAsync(HttpClient client, string entity, string[] headers, params object?[][] rows)
    {
        var response = await PostAsync(client, entity, headers, rows);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string entity, string[] headers, params object?[][] rows)
    {
        var file = new ByteArrayContent(Codec.WriteWorkbook("Data", headers, rows));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var form = new MultipartFormDataContent { { file, "file", "in.xlsx" } };
        return await client.PostAsync($"/api/master-excel/{entity}/import", form);
    }

    private static (int Created, int Updated, int Failed) Counts(JsonElement r) =>
        (r.GetProperty("createdCount").GetInt32(), r.GetProperty("updatedCount").GetInt32(), r.GetProperty("failedCount").GetInt32());

    [Fact]
    public async Task Nap_vat_tu_o_trong_giu_gia_cu_va_ban_sao_o_service_khac_doi_theo()
    {
        var (_, admin, _) = await fx.LoginAsync("admin");
        var price = await fx.DecimalAsync(fx.MasterDataDb, "SELECT StandardPrice FROM dbo.Materials WHERE MaterialCode = 'MAT-030'");
        var row   = Codec.ReadRows(new MemoryStream(await admin.GetByteArrayAsync("/api/master-excel/materials/export")))
            .Single(r => r.Values["MaterialCode"] == "MAT-030").Values;

        var result = await ImportAsync(admin, "materials", ["MaterialCode", "MaterialName", "CategoryCode", "UomCode"],
            ["MAT-030", "Tên từ Excel", row["CategoryCode"], row["UomCode"]],
            ["MAT-XL1", "Vật tư mới", row["CategoryCode"], row["UomCode"]],
            ["MAT-XL2", "Sai nhóm", "KHONG-CO", row["UomCode"]]);

        Assert.Equal((1, 1, 1), Counts(result));
        Assert.Equal(4, result.GetProperty("errors")[0].GetProperty("rowNumber").GetInt32());
        Assert.Equal(price, await fx.DecimalAsync(fx.MasterDataDb, "SELECT StandardPrice FROM dbo.Materials WHERE MaterialCode = 'MAT-030'"));

        foreach (var db in new[] { fx.WarehouseDb, fx.RequisitionDb, fx.ProcurementDb, fx.NotificationDb })
        {
            await ServicesFixture.EventuallyAsync(async () => await fx.ScalarAsync(db,
                "SELECT COUNT(1) FROM dbo.MaterialReplicas WHERE (MaterialCode = 'MAT-030' AND MaterialName = N'Tên từ Excel') OR MaterialCode = 'MAT-XL1'") == 2);
        }
    }

    [Fact]
    public async Task Nap_nguoi_dung_can_mat_khau_dang_nhap_duoc_va_khong_tu_go_quyen_Admin()
    {
        var (admin, _, _) = await fx.LoginAsync("admin");
        string[] headers = ["UserName", "FullName", "Email", "DepartmentCode", "RoleCodes", "Password"];
        var department   = await fx.ScalarAsync(fx.IdentityDb, "SELECT MIN(Id) FROM dbo.DepartmentReplicas");

        var result = await ImportAsync(admin, "users", headers,
            ["excel01", "Từ Excel", "excel01@example.test", null, "Requester", "Test@123456"],
            ["excel02", "Thiếu mật khẩu", "excel02@example.test", null, "Requester", null],
            ["excel03", "Sai phòng", "excel03@example.test", "KHONG-CO", "Requester", "Test@123456"],
            ["admin", "Admin", "admin@example.test", null, "Requester", null]);

        Assert.True(department > 0);
        Assert.Equal((1, 0, 3), Counts(result));
        await fx.LoginAsync("excel01");
        await ServicesFixture.EventuallyAsync(async () =>
            await fx.ScalarAsync(fx.WarehouseDb, "SELECT COUNT(1) FROM dbo.UserReplicas WHERE UserName = 'excel01'") == 1);
    }

    [Fact]
    public async Task Xuat_roi_nap_lai_nguyen_file_khong_loi_dong_nao()
    {
        var (identity, masterData, _) = await fx.LoginAsync("admin");

        foreach (var (client, entity) in new[]
                 {
                     (masterData, "materials"), (masterData, "categories"), (masterData, "uoms"), (masterData, "suppliers"),
                     (masterData, "warehouses"), (masterData, "departments"), (identity, "users"), (identity, "roles")
                 })
        {
            using var form = new MultipartFormDataContent
            {
                { new ByteArrayContent(await client.GetByteArrayAsync($"/api/master-excel/{entity}/export")), "file", "x.xlsx" }
            };
            var result = await (await client.PostAsync($"/api/master-excel/{entity}/import", form)).Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(Counts(result) is { Created: 0, Updated: > 0, Failed: 0 }, $"{entity}: {result}");
        }
    }

    [Fact]
    public async Task Quyen_xuat_nhap_theo_tung_danh_muc()
    {
        var (identity, masterData, _) = await fx.LoginAsync("requester");
        Assert.Equal(HttpStatusCode.Forbidden, (await identity.GetAsync("/api/master-excel/users/export")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(masterData, "materials", ["MaterialCode"], ["X"])).StatusCode);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MMS.BuildingBlocks;
using MMS.Contracts;
using Xunit;

namespace MMS.IntegrationTests;

[Collection("services")]
public sealed class CrossServiceTests(ServicesFixture fx)
{
    private static MessageEnvelope UserEvent(int id, string name, long sequence) => new(
        Guid.NewGuid(), UserChanged.RoutingKey,
        JsonSerializer.Serialize(new UserChanged(id, "u" + id, name, null, true), JsonSerializerOptions.Web),
        sequence, DateTime.UtcNow, null);

    private Task<int> CountUsers(int id, string name) => fx.ScalarAsync(fx.MasterDataDb,
        "SELECT COUNT(1) FROM dbo.UserReplicas WHERE Id = @id AND FullName = @name", new { id, name });

    [Fact]
    public async Task Doi_ten_user_o_Identity_thi_MasterData_thay_ten_truong_phong_moi()
    {
        var (identity, masterData, _) = await fx.LoginAsync("admin");

        var departments = await masterData.GetFromJsonAsync<JsonElement>("/api/departments?pageSize=50");
        var department  = departments.GetProperty("items").EnumerateArray().First();
        var manager     = await identity.GetFromJsonAsync<JsonElement>("/api/users/2");

        (await masterData.PutAsJsonAsync($"/api/departments/{department.GetProperty("id").GetInt32()}", new
        {
            name = "Phòng đã đổi tên", managerUserId = 2, isActive = true,
            rowVersion = department.GetProperty("rowVersion").GetString()
        })).EnsureSuccessStatusCode();

        var roles = await identity.GetFromJsonAsync<JsonElement>("/api/lookups/roles");
        var code  = manager.GetProperty("roles")[0].GetString();

        (await identity.PutAsJsonAsync("/api/users/2", new
        {
            fullName = "Tên Mới Qua Event", email = manager.GetProperty("email").GetString(),
            departmentId = department.GetProperty("id").GetInt32(), isActive = true, mustChangePassword = false,
            roleIds = new[] { roles.EnumerateArray().First(r => r.GetProperty("code").GetString() == code).GetProperty("id").GetInt32() },
            rowVersion = manager.GetProperty("rowVersion").GetString()
        })).EnsureSuccessStatusCode();

        await ServicesFixture.EventuallyAsync(async () =>
            (await masterData.GetFromJsonAsync<JsonElement>($"/api/departments/{department.GetProperty("id").GetInt32()}"))
            .GetProperty("managerUserName").GetString() == "Tên Mới Qua Event");

        // Chiều ngược lại: tên phòng ban mới hiện ở Identity.
        await ServicesFixture.EventuallyAsync(async () =>
            (await identity.GetFromJsonAsync<JsonElement>("/api/users/2"))
            .GetProperty("departmentName").GetString() == "Phòng đã đổi tên");
    }

    [Fact]
    public async Task Message_gui_lap_dong_thoi_chi_duoc_xu_ly_mot_lan()
    {
        var dispatcher = fx.MasterData.Services.GetRequiredService<InboxDispatcher>();
        var message    = UserEvent(90001, "Gửi lặp", 5_000_001);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => dispatcher.DispatchAsync(message, default)));

        Assert.Single(results, handled => handled);
        Assert.False(await dispatcher.DispatchAsync(message, default));
        Assert.Equal(1, await fx.ScalarAsync(fx.MasterDataDb,
            "SELECT COUNT(1) FROM dbo.InboxMessages WHERE MessageId = @MessageId", new { message.MessageId }));
    }

    [Fact]
    public async Task Event_cu_den_muon_khong_de_len_du_lieu_moi()
    {
        var dispatcher = fx.MasterData.Services.GetRequiredService<InboxDispatcher>();

        await dispatcher.DispatchAsync(UserEvent(90002, "Mới", 5_000_020), default);
        await dispatcher.DispatchAsync(UserEvent(90002, "Cũ", 5_000_010), default);

        Assert.Equal(1, await CountUsers(90002, "Mới"));
    }

    [Fact]
    public async Task Handler_loi_thi_Inbox_rollback_de_message_duoc_giao_lai()
    {
        var dispatcher = fx.MasterData.Services.GetRequiredService<InboxDispatcher>();
        var good       = UserEvent(90003, "Lần hai thành công", 5_000_030);
        var broken     = good with { Payload = """{"id":90003,"userName":"u","fullName":null,"isActive":true}""" };

        await Assert.ThrowsAnyAsync<Exception>(() => dispatcher.DispatchAsync(broken, default));

        Assert.True(await dispatcher.DispatchAsync(good, default));
        Assert.Equal(1, await CountUsers(90003, "Lần hai thành công"));
    }

    [Fact]
    public async Task Message_hong_tren_broker_khong_chan_message_sau()
    {
        var transport = fx.MasterData.Services.GetRequiredService<IMessageTransport>();
        await transport.PublishAsync(UserEvent(90004, "x", 5_000_040) with { Payload = "khong phai json" }, default);
        await transport.PublishAsync(UserEvent(90005, "Vẫn tới nơi", 5_000_041), default);

        await ServicesFixture.EventuallyAsync(async () => await CountUsers(90005, "Vẫn tới nơi") == 1);
    }

    [Fact]
    public async Task Outbox_bat_buoc_co_transaction_va_mat_theo_rollback()
    {
        await using var scope = fx.Identity.Services.CreateAsyncScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
        var uow    = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var ghost  = new UserChanged(90006, "ghost", "Không được phát", null, true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => outbox.EnqueueAsync(ghost));

        await uow.BeginTransactionAsync();
        await outbox.EnqueueAsync(ghost);
        await uow.RollbackAsync();

        Assert.Equal(0, await fx.ScalarAsync(fx.IdentityDb,
            "SELECT COUNT(1) FROM dbo.OutboxMessages WHERE Payload LIKE N'%ghost%'"));
    }

    [Fact]
    public async Task Doi_quyen_o_Identity_co_hieu_luc_o_MasterData()
    {
        var (admin, _, _)  = await fx.LoginAsync("admin");
        var (_, viewer, _) = await fx.LoginAsync("viewer");
        var body           = new { code = "LK-TEST", name = "Đơn vị thử", isActive = true };

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync("/api/units-of-measure", body)).StatusCode);

        var session = await admin.GetFromJsonAsync<JsonElement>("/api/roles");
        var me      = await viewer.GetAsync("/api/units-of-measure");
        me.EnsureSuccessStatusCode();

        var role  = session.EnumerateArray().First(r => r.GetProperty("code").GetString() == "Viewer");
        var codes = role.GetProperty("policies").EnumerateArray().Select(c => c.GetString()!).Append("Uoms.Create").ToArray();

        (await admin.PutAsJsonAsync($"/api/roles/{role.GetProperty("id").GetInt32()}", new
        {
            name = role.GetProperty("name").GetString(), isActive = true, permissionCodes = codes
        })).EnsureSuccessStatusCode();

        await ServicesFixture.EventuallyAsync(async () =>
            (await viewer.PostAsJsonAsync("/api/units-of-measure", body)).StatusCode == HttpStatusCode.Created);
    }

    [Fact]
    public async Task Token_bi_sua_hoac_da_dang_xuat_bi_MasterData_tu_choi()
    {
        var (identity, masterData, session) = await fx.LoginAsync("requester");
        (await masterData.GetAsync("/api/materials")).EnsureSuccessStatusCode();

        var token  = session.GetProperty("accessToken").GetString()!;
        var parts  = token.Split('.');
        var forged = fx.MasterData.CreateClient();
        forged.DefaultRequestHeaders.Authorization = new("Bearer", $"{parts[0]}.{parts[1]}.{new string('A', parts[2].Length)}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await forged.GetAsync("/api/materials")).StatusCode);

        (await identity.PostAsJsonAsync("/api/auth/logout",
            new { refreshToken = session.GetProperty("refreshToken").GetString() })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await masterData.GetAsync("/api/materials")).StatusCode);
    }

    [Fact]
    public async Task Truong_phong_khong_ton_tai_bi_tu_choi_du_khong_con_FK()
    {
        var (_, masterData, _) = await fx.LoginAsync("admin");
        var response = await masterData.PostAsJsonAsync("/api/departments",
            new { code = "KHONGCO", name = "Sai trưởng phòng", managerUserId = 987654 });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Jwks_chi_lo_khoa_cong_khai()
    {
        var jwks = await fx.Identity.CreateClient().GetFromJsonAsync<JsonElement>("/.well-known/jwks.json");
        var key  = jwks.GetProperty("keys")[0];

        Assert.False(key.TryGetProperty("d", out _));
        Assert.False(key.TryGetProperty("p", out _));
    }

    [Fact]
    public async Task Khoa_nen_tu_gia_han_khi_con_giu_va_nha_ngay_khi_xong()
    {
        var locks = fx.MasterData.Services.GetRequiredService<IDistributedLock>();
        var ttl   = TimeSpan.FromSeconds(1);
        var held  = await locks.TryAcquireAsync("test-lock", ttl);

        await Task.Delay(2500);
        Assert.Null(await locks.TryAcquireAsync("test-lock", ttl));

        await held!.DisposeAsync();
        await using var next = await locks.TryAcquireAsync("test-lock", ttl);
        Assert.NotNull(next);
    }

    [Fact]
    public async Task Hai_giao_dich_khoa_cheo_nhau_thi_ca_hai_van_xong()
    {
        var meet = new Barrier(2);

        async Task Run(int first, int second)
        {
            await using var scope = fx.MasterData.Services.CreateAsyncScope();
            var uow     = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var attempt = 0;

            await uow.ExecuteInTransactionAsync(async ct =>
            {
                await uow.ExecuteAsync("UPDATE dbo.Suppliers SET UpdatedAt = SYSUTCDATETIME() WHERE Id = @first;", new { first }, ct);
                if (++attempt == 1)
                {
                    await Task.Run(() => meet.SignalAndWait(TimeSpan.FromSeconds(20)), ct); // cả hai đã giữ khóa đầu tiên
                }

                return await uow.ExecuteAsync("UPDATE dbo.Suppliers SET UpdatedAt = SYSUTCDATETIME() WHERE Id = @second;", new { second }, ct);
            });
        }

        await Task.WhenAll(Run(14, 15), Run(15, 14));
    }
}

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MMS.Identity.Seeding;

/// <summary>
/// Đặt mật khẩu cho các tài khoản demo mà script SQL để placeholder.
///
/// Nhờ vậy repository không chứa hash hay mật khẩu nào: script 13 chỉ ghi
/// "!SEED!", còn mật khẩu thật lấy từ configuration lúc chạy (spec 23).
/// </summary>
public sealed class DemoUserSeeder
{
    private readonly IUserRepository          _users;
    private readonly IPasswordHasher          _passwordHasher;
    private readonly IUnitOfWork              _uow;
    private readonly DemoSeedOptions          _options;
    private readonly ILogger<DemoUserSeeder>  _logger;

    public DemoUserSeeder(
        IUserRepository users,
        IPasswordHasher passwordHasher,
        IUnitOfWork uow,
        IOptions<DemoSeedOptions> options,
        ILogger<DemoUserSeeder> logger)
    {
        _users          = users;
        _passwordHasher = passwordHasher;
        _uow            = uow;
        _options        = options.Value;
        _logger         = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_options.DefaultPassword))
        {
            _logger.LogWarning(
                "DemoUsers:DefaultPassword chưa được cấu hình; bỏ qua seed mật khẩu demo.");
            return;
        }

        var pending = await _users.GetPendingSeedUserNamesAsync(_options.Placeholder, cancellationToken);

        if (pending.Count == 0)
        {
            return;
        }

        await _uow.ExecuteInTransactionAsync(async ct =>
        {
            // Một hash cho mỗi tài khoản: BCrypt tự sinh salt riêng nên hai tài khoản
            // cùng mật khẩu vẫn có hash khác nhau.
            foreach (var userName in pending)
            {
                await _users.SetPasswordHashAsync(
                    userName,
                    _passwordHasher.Hash(_options.DefaultPassword),
                    ct);
            }

            return pending.Count;
        }, cancellationToken: cancellationToken);

        // Không log giá trị mật khẩu (spec 19.4).
        _logger.LogInformation(
            "Đã đặt mật khẩu demo cho {Count} tài khoản: {Users}.",
            pending.Count,
            string.Join(", ", pending));
    }
}

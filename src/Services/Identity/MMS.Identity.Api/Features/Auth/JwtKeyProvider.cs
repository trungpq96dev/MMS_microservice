using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MMS.Identity.Features.Auth;

/// <summary>
/// Giữ khóa ký RSA. Ngoài Development, thiếu khóa thì từ chối khởi động thay vì
/// tự sinh khóa mới sau mỗi lần restart làm chết mọi token đang dùng.
/// </summary>
public sealed class JwtKeyProvider
{
    public RsaSecurityKey Key { get; }

    public JwtKeyProvider(IOptions<JwtOptions> options, IHostEnvironment environment, ILogger<JwtKeyProvider> logger)
    {
        var rsa = RSA.Create();
        rsa.ImportFromPem(LoadPem(options.Value, environment, logger));

        if (rsa.KeySize < 2048)
        {
            throw new InvalidOperationException("Khóa RSA phải từ 2048 bit.");
        }

        Key = new RsaSecurityKey(rsa);
        Key.KeyId = Base64UrlEncoder.Encode(Key.ComputeJwkThumbprint());
    }

    private static string LoadPem(JwtOptions options, IHostEnvironment environment, ILogger logger)
    {
        if (!string.IsNullOrWhiteSpace(options.PrivateKeyPem))
        {
            return options.PrivateKeyPem;
        }

        if (!string.IsNullOrWhiteSpace(options.PrivateKeyPath) && File.Exists(options.PrivateKeyPath))
        {
            return File.ReadAllText(options.PrivateKeyPath);
        }

        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Thiếu khóa ký JWT. Đặt MMS_Jwt__PrivateKeyPem hoặc MMS_Jwt__PrivateKeyPath.");
        }

        // Thư mục .local bị .gitignore chặn.
        var path = Path.Combine(environment.ContentRootPath, ".local", "jwt-dev-key.pem");

        if (!File.Exists(path))
        {
            using var generated = RSA.Create(2048);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, generated.ExportPkcs8PrivateKeyPem());
            logger.LogWarning("Đã sinh khóa JWT phát triển tại {Path}.", path);
        }

        return File.ReadAllText(path);
    }
}

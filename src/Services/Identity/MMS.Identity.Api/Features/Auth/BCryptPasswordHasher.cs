namespace MMS.Identity.Features.Auth;

/// <summary>
/// Băm mật khẩu bằng BCrypt (có salt riêng từng mật khẩu, chi phí cấu hình được).
/// Không bao giờ ghi mật khẩu thô ra log (spec 19.4).
/// </summary>
public sealed class BCryptPasswordHasher : IPasswordHasher
{
    private const int WorkFactor = 11;

    public string Hash(string password) =>
        BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);

    public bool Verify(string password, string passwordHash)
    {
        if (string.IsNullOrEmpty(passwordHash) || string.IsNullOrEmpty(password))
        {
            return false;
        }

        try
        {
            return BCrypt.Net.BCrypt.Verify(password, passwordHash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            // Hash chưa được seed (placeholder !SEED!) hoặc dữ liệu hỏng: coi như sai mật khẩu.
            return false;
        }
    }
}

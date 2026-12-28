namespace MMS.Identity.Features.Auth;

/// <summary>Băm và kiểm tra mật khẩu. Không bao giờ log giá trị thô (spec 19.4).</summary>
public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string passwordHash);
}

namespace MMS.BuildingBlocks;

/// <summary>Chưa xác thực hoặc thông tin đăng nhập sai -> HTTP 401.</summary>
public sealed class UnauthorizedException : DomainException
{
    public UnauthorizedException(string code, string message)
        : base(code, message, 401) { }
}

namespace MMS.BuildingBlocks;

/// <summary>
/// Xung đột trạng thái hoặc đồng thời -> HTTP 409.
/// Dùng khi hai thao tác tranh nhau (approve, claim) và chỉ một được thắng.
/// </summary>
public sealed class ConflictException : DomainException
{
    public ConflictException(string message)
        : base(ErrorCodes.Conflict, message, 409) { }

    public ConflictException(string code, string message)
        : base(code, message, 409) { }
}

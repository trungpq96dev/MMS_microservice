namespace MMS.BuildingBlocks;

/// <summary>Không đủ quyền -> HTTP 403. Kiểm tra ở Backend, không chỉ ẩn nút ở Frontend (spec 2.2).</summary>
public sealed class ForbiddenException : DomainException
{
    public ForbiddenException(string message)
        : base(ErrorCodes.Forbidden, message, 403) { }

    /// <summary>Dùng khi muốn mã lỗi cụ thể hơn, ví dụ NOT_REQUEST_OWNER.</summary>
    public ForbiddenException(string code, string message)
        : base(code, message, 403) { }
}

namespace MMS.Notification.Features.Emails;

/// <summary>
/// Một file đính kèm email. <see cref="ContentId"/> khác null thì ảnh còn được
/// nhúng trong thân mail qua <c>cid:</c>, để nhà cung cấp mở mail là thấy tem.
/// </summary>
public sealed record EmailAttachment(
    string FileName,
    string ContentType,
    byte[] Content,
    string? ContentId = null,
    string? Caption = null);

/// <summary>
/// Sinh file đính kèm cho một email ngay lúc gửi, từ dữ liệu nghiệp vụ hiện có.
///
/// Không lưu file vào bảng hàng đợi: tem QR tái tạo được bất cứ lúc nào từ mã
/// kiện (spec 6.1, QR chỉ chứa mã), nên lưu thêm vài trăm KB ảnh cho mỗi email
/// chỉ làm bảng phình ra. Gửi lại (Requeue) cũng tự sinh lại tem mới nhất.
/// </summary>
public interface IEmailAttachmentProvider
{
    Task<IReadOnlyList<EmailAttachment>> GetAttachmentsAsync(EmailNotification notification, CancellationToken ct = default);
}

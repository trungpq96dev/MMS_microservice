using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using MimeKit.Text;

namespace MMS.Notification.Features.Emails;

/// <summary>
/// Gửi email qua SMTP bằng MailKit.
///
/// Không dùng System.Net.Mail.SmtpClient: chính Microsoft khuyến cáo không
/// dùng cho code mới, nó không hỗ trợ STARTTLS hiện đại và không có API bất
/// đồng bộ thực sự huỷ được. MailKit là thư viện chuẩn của hệ sinh thái .NET
/// cho việc này.
///
/// Mỗi lần gửi mở một kết nối riêng rồi đóng. Với vài chục email mỗi ngày của
/// demo thì giữ kết nối thường trực chỉ thêm việc phải xử lý khi nó rớt.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    private readonly MailOptions                  _options;
    private readonly IEmailAttachmentProvider     _attachments;
    private readonly ILogger<SmtpEmailSender>     _logger;

    public SmtpEmailSender(
        IOptions<MailOptions> options,
        IEmailAttachmentProvider attachments,
        ILogger<SmtpEmailSender> logger)
    {
        _options     = options.Value;
        _attachments = attachments;
        _logger      = logger;
    }

    public bool IsEnabled => _options.Enabled;

    public async Task SendAsync(EmailNotification notification, CancellationToken ct = default)
    {
        var recipients = notification.Recipients();

        if (recipients.Count == 0)
        {
            throw new InvalidOperationException("Email không có người nhận.");
        }

        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));

        foreach (var address in recipients)
        {
            message.To.Add(MailboxAddress.Parse(address));
        }

        message.Subject = notification.Subject;
        message.Body    = await BuildBodyAsync(notification, ct);

        using var client = new SmtpClient { Timeout = _options.TimeoutSeconds * 1000 };

        var security = _options.UseStartTls
            ? SecureSocketOptions.StartTls
            : SecureSocketOptions.None;

        await client.ConnectAsync(_options.Host, _options.Port, security, ct);

        if (!string.IsNullOrWhiteSpace(_options.UserName))
        {
            await client.AuthenticateAsync(_options.UserName, _options.Password, ct);
        }

        await client.SendAsync(message, ct);
        await client.DisconnectAsync(quit: true, ct);

        // Ghi địa chỉ nhận chứ không ghi nội dung: thân email có mục đích sử
        // dụng và ý kiến phê duyệt, không nên nằm trong file log (spec 19.4).
        _logger.LogInformation(
            "Đã gửi email {EmailId} ({EventType}) tới {RecipientCount} người nhận.",
            notification.Id, notification.EventType, recipients.Count);
    }

    /// <summary>
    /// Thân mail HTML, cộng tem QR nếu loại email này có: mỗi tem vừa là file
    /// đính kèm (để in), vừa nhúng vào thân mail qua cid (để nhìn thấy ngay).
    /// Sinh tem hỏng thì vẫn gửi mail không tem, vì mail có danh sách mã kiện
    /// và đường dẫn in tem từ hệ thống; không để một lỗi ảnh chặn cả thông báo.
    /// </summary>
    private async Task<MimeEntity> BuildBodyAsync(EmailNotification notification, CancellationToken ct)
    {
        IReadOnlyList<EmailAttachment> attachments;
        try
        {
            attachments = await _attachments.GetAttachmentsAsync(notification, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Không sinh được tem QR đính kèm cho email {EmailId}; gửi không kèm tem.", notification.Id);
            attachments = [];
        }

        if (attachments.Count == 0)
        {
            return new TextPart(TextFormat.Html) { Text = notification.BodyHtml };
        }

        var builder = new BodyBuilder();
        var html    = new System.Text.StringBuilder(notification.BodyHtml);

        var fileAttachments = attachments.Where(a => a.ContentId is null).ToList();
        var inlineItems     = attachments.Where(a => a.ContentId is not null).ToList();

        foreach (var file in fileAttachments)
        {
            builder.Attachments.Add(file.FileName, file.Content, ContentType.Parse(file.ContentType));
        }

        if (inlineItems.Count > 0)
        {
            var pdfNote = fileAttachments.Count > 0
                ? $" — open attached <strong>{System.Net.WebUtility.HtmlEncode(fileAttachments[0].FileName)}</strong> to print and stick on each carton."
                : string.Empty;

            html.Append("<hr style=\"border:none;border-top:1px solid #e2e8f0;margin:16px 0\"/>");
            html.Append($"<p style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px\"><strong>QR Package Labels ({inlineItems.Count})</strong>{pdfNote}</p>");
            html.Append("<table cellpadding=\"10\" cellspacing=\"0\" style=\"border-collapse:collapse;width:100%;max-width:760px\"><tr>");

            var column = 0;
            foreach (var attachment in inlineItems)
            {
                var cid  = attachment.ContentId!;
                var part = new MimePart(attachment.ContentType)
                {
                    Content                 = new MimeContent(new MemoryStream(attachment.Content)),
                    ContentDisposition      = new ContentDisposition(ContentDisposition.Inline),
                    ContentTransferEncoding = ContentEncoding.Base64,
                    FileName                = attachment.FileName,
                    ContentId               = cid,
                };
                builder.LinkedResources.Add(part);

                if (column == 2)
                {
                    html.Append("</tr><tr>");
                    column = 0;
                }
                column++;

                var code = System.Net.WebUtility.HtmlEncode(Path.GetFileNameWithoutExtension(attachment.FileName));
                var cap  = System.Net.WebUtility.HtmlEncode(attachment.Caption ?? string.Empty).Replace(" | ", "<br/>");
                html.Append(
                    "<td valign=\"top\" style=\"border:1px dashed #94a3b8;width:50%;font-family:Segoe UI,Arial,sans-serif;font-size:12px\">"
                    + "<table cellpadding=\"0\" cellspacing=\"0\"><tr>"
                    + $"<td valign=\"top\" style=\"padding-right:10px\"><img src=\"cid:{cid}\" width=\"96\" height=\"96\" alt=\"{code}\" style=\"display:block\"/></td>"
                    + $"<td valign=\"top\"><div style=\"font-family:Consolas,monospace;font-weight:700;font-size:13px;color:#0f172a;margin-bottom:4px\">{code}</div>"
                    + $"<div style=\"color:#334155;line-height:1.45\">{cap}</div></td>"
                    + "</tr></table></td>");
            }

            if (column == 1)
            {
                html.Append("<td style=\"width:50%\"></td>");
            }

            html.Append("</tr></table>");
        }

        builder.HtmlBody = html.ToString();

        return builder.ToMessageBody();
    }
}

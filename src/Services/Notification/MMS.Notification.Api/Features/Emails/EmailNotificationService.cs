using System.Net;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MMS.Notification.Features.Emails;

/// <summary>
/// Dựng và xếp hàng email thông báo (spec 14).
///
/// Service này KHÔNG gửi email. Nó chỉ ghi một dòng Pending vào hàng đợi,
/// trong cùng transaction với nghiệp vụ gọi nó. Việc gửi thật do job nền làm.
/// Lý do ở ngay đầu script 14: SMTP chậm thì giữ khóa dòng, còn gửi trước khi
/// commit thì rollback xong người ta đã đọc được một email nói về việc chưa
/// từng xảy ra.
///
/// Một lần xếp hàng hỏng không được phép làm hỏng nghiệp vụ: nếu không dựng
/// được email thì ghi log và đi tiếp, chứ không rollback cả lần duyệt.
/// </summary>
public sealed class EmailNotificationService
{
    private readonly IEmailNotificationRepository          _emails;
    private readonly DirectoryRepository                       _users;
    private readonly MailOptions                           _options;
    private readonly IDateTimeProvider                     _clock;
    private readonly ICurrentUser                          _currentUser;
    private readonly ILogger<EmailNotificationService>     _logger;

    public EmailNotificationService(
        IEmailNotificationRepository emails,
        DirectoryRepository users,
        IOptions<MailOptions> options,
        IDateTimeProvider clock,
        ICurrentUser currentUser,
        ILogger<EmailNotificationService> logger)
    {
        _emails        = emails;
        _users         = users;
        _options       = options.Value;
        _clock         = clock;
        _currentUser   = currentUser;
        _logger        = logger;
    }

    // ------------------------------------------------------------ xếp hàng --

    /// <summary>
    /// Xếp hàng email cho một sự kiện của yêu cầu xuất. Gọi bên trong
    /// transaction của nghiệp vụ; không ném lỗi ra ngoài.
    /// </summary>
    public async Task EnqueueIssueRequestEventAsync(
        IssueRequestInfo info,
        CancellationToken ct = default)
    {
        var request   = info.Notice;
        var eventType = request.EventType;
        var recipients = await ResolveRecipientsAsync(eventType, request, ct);
        var actor      = await ResolveActorNameAsync(ct);

        if (recipients.Count == 0)
        {
            _logger.LogWarning(
                "Không tìm được người nhận cho sự kiện {EventType} của {RequestNumber}.",
                eventType, request.RequestNumber);
            return;
        }

        var notification = new EmailNotification
        {
            EventType       = eventType,
            EntityType      = AuditEntityTypes.IssueRequest,
            EntityId        = request.Id,
            ReferenceNo     = request.RequestNumber,
            DedupKey        = $"{AuditEntityTypes.IssueRequest}:{request.Id}:{eventType}",
            ToAddresses     = string.Join(';', recipients.Select(r => r.Email).Distinct(StringComparer.OrdinalIgnoreCase)),
            Subject         = BuildSubject(eventType, request),
            BodyHtml        = BuildBody(eventType, info, actor, request.Comment),
            Status          = EmailStatuses.Pending,
            AttemptCount    = 0,
            MaxAttempts     = Math.Max(1, _options.MaxAttempts),
            NextAttemptAt   = null,
            CreatedByUserId = _currentUser.UserId,
            CreatedAt       = _clock.UtcNow,
        };

        var emailId = await _emails.InsertAsync(notification, ct);
    }

    /// <summary>
    /// Xếp hàng email gửi đơn mua hàng kèm danh sách dòng hàng và mã kiện QR tới Nhà cung cấp.
    /// Gọi bên trong transaction khi gửi PO; không làm hỏng giao dịch nếu NCC chưa có email.
    /// </summary>
    public async Task EnqueuePurchaseOrderSentAsync(
        SupplierDocument order,
        bool isResend = false,
        CancellationToken ct = default)
    {
        var recipients = new List<string>();
        if (!string.IsNullOrWhiteSpace(order.SupplierEmail))
        {
            recipients.Add(order.SupplierEmail.Trim());
        }

        foreach (var pm in await _users.GetRecipientsByRoleAsync(RoleCodes.Pm, null, ct))
        {
            if (!string.IsNullOrWhiteSpace(pm.Email))
            {
                recipients.Add(pm.Email.Trim());
            }
        }

        var distinct = recipients.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (distinct.Count == 0)
        {
            return;
        }

        var actor = await ResolveActorNameAsync(ct);
        var dedup = isResend
            ? null
            : $"{AuditEntityTypes.PurchaseOrder}:{order.Id}:{EmailEventTypes.PurchaseOrderSent}";

        var notification = new EmailNotification
        {
            EventType       = EmailEventTypes.PurchaseOrderSent,
            EntityType      = AuditEntityTypes.PurchaseOrder,
            EntityId        = order.Id,
            ReferenceNo     = order.Number,
            DedupKey        = dedup,
            ToAddresses     = string.Join(';', distinct),
            Subject         = $"[MMS] Purchase Order {order.Number} — {order.SupplierName}",
            BodyHtml        = BuildPurchaseOrderBody(order, actor),
            Status          = EmailStatuses.Pending,
            AttemptCount    = 0,
            MaxAttempts     = Math.Max(1, _options.MaxAttempts),
            NextAttemptAt   = null,
            CreatedByUserId = _currentUser.UserId,
            CreatedAt       = _clock.UtcNow,
        };

        var emailId = await _emails.InsertAsync(notification, ct);
        await _emails.SaveDocumentAsync(emailId, order, ct);
    }

    private string BuildPurchaseOrderBody(
        SupplierDocument order, string actor)
    {
        var packages = order.Packages;
        var link = $"{_options.AppBaseUrl.TrimEnd('/')}/purchase-orders/{order.Id}";
        var html = new StringBuilder();

        html.Append("""
            <div style="font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#0f172a">
            """);

        html.Append($"<h2 style=\"margin:0 0 4px\">Purchase Order {E(order.Number)}</h2>");
        html.Append(
            $"<p style=\"margin:0 0 16px;color:#475569\">Dear <strong>{E(order.SupplierName)}</strong>, "
            + "please confirm this purchase order and affix the corresponding package QR labels prior to delivery.</p>");

        html.Append("<table cellpadding=\"6\" cellspacing=\"0\" style=\"border-collapse:collapse;margin-bottom:16px\">");
        Row(html, "Purchase Order (PO)", order.Number);
        Row(html, "Supplier",            string.IsNullOrWhiteSpace(order.SupplierCode) ? order.SupplierName ?? "—" : $"{order.SupplierCode} — {order.SupplierName}");
        Row(html, "Receiving Warehouse", $"{order.WarehouseCode} — {order.WarehouseName}");
        Row(html, "Order Date",          order.OrderDate.ToString("dd/MM/yyyy"));
        Row(html, "Expected Delivery",   order.ExpectedDate?.ToString("dd/MM/yyyy") ?? "—");
        Row(html, "Total Amount",        $"{order.TotalAmount:N0} ₫");
        Row(html, "Sent By",             actor);
        html.Append("</table>");

        if (order.Lines.Count > 0)
        {
            html.Append("<table cellpadding=\"6\" cellspacing=\"0\" style=\"border-collapse:collapse;margin-bottom:16px;width:100%\">");
            html.Append("""
                <tr style="background:#eef2f7">
                  <th align="left">Material</th>
                  <th align="right">Ordered Qty</th>
                  <th align="right">Unit Price</th>
                  <th align="right">Line Total</th>
                </tr>
                """);

            foreach (var line in order.Lines.OrderBy(d => d.LineNumber))
            {
                html.Append("<tr style=\"border-top:1px solid #e2e8f0\">");
                html.Append($"<td>{E(line.MaterialCode)} — {E(line.MaterialName)}</td>");
                html.Append($"<td align=\"right\">{line.Quantity:N0} {E(line.UomCode)}</td>");
                html.Append($"<td align=\"right\">{line.UnitPrice:N0} ₫</td>");
                html.Append($"<td align=\"right\"><strong>{line.LineAmount:N0} ₫</strong></td>");
                html.Append("</tr>");
            }

            html.Append("</table>");
        }

        if (packages.Count > 0)
        {
            html.Append($"<p style=\"margin:0 0 6px\"><strong>Package QR Labels to Affix ({packages.Count} package(s)):</strong></p>");
            html.Append("<ul style=\"margin:0 0 16px;padding-left:20px\">");
            foreach (var pkg in packages.Take(50))
            {
                html.Append($"<li><code>{E(pkg.PackageNumber)}</code> — Qty: {pkg.Quantity:N0}</li>");
            }
            if (packages.Count > 50)
            {
                html.Append($"<li>... and {packages.Count - 50} more package(s) (open the PO detail page to print all QR labels).</li>");
            }
            html.Append("</ul>");
        }

        html.Append(
            $"""
            <p><a href="{E(link)}" style="background:#2563eb;color:#fff;padding:10px 18px;border-radius:8px;text-decoration:none">Open PO Details &amp; Print QR Labels</a></p>
            <p style="color:#64748b;font-size:12px;margin-top:20px">Automated notification from MMS GPS Warehouse.</p>
            </div>
            """);

        return html.ToString();
    }

    /// <summary>
    /// Tên người thao tác để in vào email. Ưu tiên họ tên vì email là thứ
    /// người đọc, "Trần Thị Trưởng" rõ hơn "leader"; không tra được thì lùi về
    /// tên đăng nhập.
    /// </summary>
    private async Task<string> ResolveActorNameAsync(CancellationToken ct)
    {
        if (_currentUser.UserId is not int userId)
        {
            return "System";
        }

        var actor = await _users.GetRecipientAsync(userId, ct);

        return actor?.FullName ?? _currentUser.UserName ?? "System";
    }

    /// <summary>
    /// Ai nhận email nào — ưu tiên tra từ Ma trận phân quyền duyệt xuất kho (IssueApprovalRules)
    /// để gửi đúng Email của Sếp phụ trách (LeaderEmail + BackupLeaderEmail), GPS phụ trách (GpsEmail)
    /// và danh sách CcEmails. Nếu chưa cấu hình rule thì tự động fallback về Trưởng phòng / vai trò GPS.
    /// </summary>
    private async Task<List<NotificationRecipient>> ResolveRecipientsAsync(
        string eventType, IssueRequestNotice request, CancellationToken ct)
    {
        var recipients = new List<NotificationRecipient>();

        void Add(NotificationRecipient? recipient)
        {
            if (recipient is not null && !string.IsNullOrWhiteSpace(recipient.Email))
            {
                recipients.Add(recipient);
            }
        }

        void AddEmail(string? email, string fullName = "")
        {
            if (!string.IsNullOrWhiteSpace(email))
            {
                recipients.Add(new NotificationRecipient
                {
                    UserId   = 0,
                    Email    = email.Trim(),
                    FullName = fullName
                });
            }
        }

        void AddCcList(string? ccEmails)
        {
            if (string.IsNullOrWhiteSpace(ccEmails)) return;
            foreach (var raw in ccEmails.Split([';', ','], StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmed = raw.Trim();
                if (!string.IsNullOrWhiteSpace(trimmed))
                {
                    AddEmail(trimmed, "CC");
                }
            }
        }

        var requester = await _users.GetRecipientAsync(request.RequesterUserId, ct);
        var rule      = request.Approvers;

        switch (eventType)
        {
            case EmailEventTypes.RequestCreated:
                Add(requester);
                break;

            case EmailEventTypes.RequestSubmitted:
                if (rule is not null && !string.IsNullOrWhiteSpace(rule.LeaderEmail))
                {
                    AddEmail(rule.LeaderEmail, rule.LeaderFullName ?? string.Empty);
                    if (!string.IsNullOrWhiteSpace(rule.BackupLeaderEmail))
                    {
                        AddEmail(rule.BackupLeaderEmail, rule.BackupLeaderFullName ?? string.Empty);
                    }
                    AddCcList(rule.CcEmails);
                }
                else
                {
                    foreach (var leader in await LeadersOfAsync(request.DepartmentId, ct)) Add(leader);
                }
                break;

            case EmailEventTypes.LeaderApproved:
                if (rule is not null && !string.IsNullOrWhiteSpace(rule.GpsEmail))
                {
                    AddEmail(rule.GpsEmail, rule.GpsFullName ?? "GPS");
                    AddCcList(rule.CcEmails);
                }
                else
                {
                    foreach (var gps in await _users.GetRecipientsByRoleAsync(RoleCodes.Gps, null, ct)) Add(gps);
                }
                Add(requester);
                break;

            case EmailEventTypes.LeaderRejected:
                Add(requester);
                AddCcList(rule?.CcEmails);
                break;

            case EmailEventTypes.GpsApproved:
            case EmailEventTypes.GpsRejected:
                Add(requester);
                if (rule is not null && !string.IsNullOrWhiteSpace(rule.LeaderEmail))
                {
                    AddEmail(rule.LeaderEmail, rule.LeaderFullName ?? string.Empty);
                    AddCcList(rule.CcEmails);
                }
                else
                {
                    foreach (var leader in await LeadersOfAsync(request.DepartmentId, ct)) Add(leader);
                }
                break;
        }

        return recipients;
    }

    /// <summary>
    /// Trưởng phòng ban nếu đã chỉ định; nếu chưa thì mọi người có vai trò
    /// Leader trong phòng đó. Dữ liệu demo mới gán ManagerUserId cho một phòng,
    /// không có bước lui này thì ba phòng còn lại gửi email vào hư không.
    /// </summary>
    private async Task<IReadOnlyList<NotificationRecipient>> LeadersOfAsync(
        int departmentId, CancellationToken ct)
    {
        var manager = await _users.GetDepartmentManagerAsync(departmentId, ct);

        if (manager is not null)
        {
            return [manager];
        }

        var inDepartment = await _users.GetRecipientsByRoleAsync(RoleCodes.Leader, departmentId, ct);

        return inDepartment.Count > 0
            ? inDepartment
            : await _users.GetRecipientsByRoleAsync(RoleCodes.Leader, null, ct);
    }

    // -------------------------------------------------------------- template --

    private static string BuildSubject(string eventType, IssueRequestNotice request) =>
        $"[MMS] {EmailEventTypes.Label(eventType)} — {request.RequestNumber}";

    /// <summary>
    /// Nội dung theo spec 14: số chứng từ, người thao tác, vật tư, số lượng,
    /// trạng thái, thời điểm và link đến màn hình chi tiết.
    ///
    /// Mọi giá trị đều đi qua HtmlEncode. Mục đích sử dụng và lý do từ chối là
    /// chữ người dùng gõ vào, nên ghép thẳng vào HTML là mở cửa cho script lạ
    /// chạy trong hộp thư người khác.
    /// </summary>
    private string BuildBody(string eventType, IssueRequestInfo info, string actor, string? comment)
    {
        var request = info.Notice;
        var link = $"{_options.AppBaseUrl.TrimEnd('/')}/issue-requests/{request.Id}";
        var html = new StringBuilder();

        html.Append("""
            <div style="font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#1b1b1f">
            """);

        html.Append($"<h2 style=\"margin:0 0 4px\">{E(EmailEventTypes.Label(eventType))}</h2>");
        html.Append($"<p style=\"margin:0 0 16px;color:#44474e\">Material Issue Request <strong>{E(request.RequestNumber)}</strong></p>");

        html.Append("<table cellpadding=\"6\" cellspacing=\"0\" style=\"border-collapse:collapse;margin-bottom:16px\">");
        Row(html, "Request No.",    request.RequestNumber);
        Row(html, "Requester",      info.RequesterFullName ?? "—");
        Row(html, "Department",     info.DepartmentName ?? "—");
        Row(html, "Source Warehouse", $"{info.WarehouseCode} — {info.WarehouseName}");
        Row(html, "Purpose",        request.Purpose);
        Row(html, "Status",         StatusLabel(request.ApprovalStatus));
        Row(html, "Action By",      actor);

        // Hệ thống lưu UTC, nhưng người đọc email ở Việt Nam. Cộng cứng 7 giờ
        // chứ không tra timezone: Việt Nam không có DST và đã ở UTC+7 từ 1975,
        // nên phép này không bao giờ sai, lại không phụ thuộc tên timezone của
        // hệ điều hành (Windows gọi là "SE Asia Standard Time", Linux gọi là
        // "Asia/Ho_Chi_Minh").
        Row(html, "Timestamp",      _clock.UtcNow.AddHours(7).ToString("dd/MM/yyyy HH:mm") + " (UTC+7)");
        Row(html, "Total Amount",   $"{request.TotalAmount:N0} ₫");
        Row(html, "Budget Impact",  $"{request.BudgetAmount:N0} ₫");

        if (!string.IsNullOrWhiteSpace(comment))
        {
            Row(html, "Comment", comment);
        }

        html.Append("</table>");

        if (info.Lines.Count > 0)
        {
            html.Append("<table cellpadding=\"6\" cellspacing=\"0\" style=\"border-collapse:collapse;margin-bottom:16px\">");
            html.Append("""
                <tr style="background:#eef1f8">
                  <th align="left">Material</th>
                  <th align="right">Quantity</th>
                  <th align="right">Unit Price</th>
                  <th align="right">Line Total</th>
                </tr>
                """);

            foreach (var line in info.Lines)
            {
                html.Append("<tr style=\"border-top:1px solid #dfe2eb\">");
                html.Append($"<td>{E(line.MaterialCode)} — {E(line.MaterialName)}</td>");
                html.Append($"<td align=\"right\">{line.RequestedQuantity:N0} {E(line.UomCode)}</td>");
                html.Append($"<td align=\"right\">{line.UnitPrice:N0}</td>");
                html.Append($"<td align=\"right\"><strong>{line.TotalAmount:N0}</strong></td>");
                html.Append("</tr>");
            }

            html.Append("</table>");
        }

        html.Append(
            $"""
            <p><a href="{E(link)}" style="background:#2f5bd0;color:#fff;padding:10px 18px;border-radius:6px;text-decoration:none">Open Request Details</a></p>
            <p style="color:#74777f;font-size:12px;margin-top:20px">Automated notification from MMS GPS Warehouse. Please do not reply to this email.</p>
            </div>
            """);

        return html.ToString();
    }

    private static string StatusLabel(string status) => status switch
    {
        "Submitted"      => "Pending Leader Approval",
        "LeaderApproved" => "Pending GPS Approval",
        "LeaderRejected" => "Rejected by Leader",
        "GPSApproved"    => "Approved, Ready for Picking",
        "GPSRejected"    => "Rejected by GPS",
        _                => status,
    };

    /// <summary>Phiếu nhập không qua PO, gửi thẳng cho nhà cung cấp.</summary>
    public async Task EnqueueInboundRequestSentAsync(SupplierDocument doc, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(doc.SupplierEmail))
        {
            return;
        }

        var packages = doc.Packages.Count > 0
            ? "<ul>" + string.Concat(doc.Packages.Select(p =>
                $"<li><code>{E($"{p.PackageNumber} ({doc.Lines.First(l => l.MaterialId == p.MaterialId).MaterialCode} x {p.Quantity:N0})")}</code></li>")) + "</ul>"
            : "<p><em>(Loose receipt — no QR package labels required)</em></p>";

        var emailId = await _emails.InsertAsync(new EmailNotification
        {
            EventType       = EmailEventTypes.InboundRequestSent,
            EntityType      = AuditEntityTypes.InboundRequest,
            EntityId        = doc.Id,
            ReferenceNo     = doc.Number,
            DedupKey        = $"InboundRequest:{doc.Id}:Sent",
            ToAddresses     = doc.SupplierEmail,
            Subject         = $"[MMS] Delivery Request {doc.Number}"
                              + (string.IsNullOrWhiteSpace(doc.ReferencePoNumber) ? "" : $" ({doc.ReferencePoNumber})"),
            BodyHtml        = $"<p>Dear <strong>{E(doc.SupplierName ?? "Supplier")}</strong>,</p>"
                              + $"<p>Please deliver the materials for inbound request <strong>{E(doc.Number)}</strong> (Expected date: {doc.ExpectedDate?.ToString("dd/MM/yyyy") ?? "as agreed"}).</p>"
                              + "<p>Please print the attached QR labels and affix one to each carton; the document QR goes on the delivery slip. Package list:</p>"
                              + packages + "<p>Best regards,<br/>MMS.</p>",
            Status          = EmailStatuses.Pending,
            MaxAttempts     = Math.Max(1, _options.MaxAttempts),
            CreatedByUserId = _currentUser.UserId,
            CreatedAt       = _clock.UtcNow,
        }, ct);

        await _emails.SaveDocumentAsync(emailId, doc, ct);
    }

    public async Task EnqueueBudgetTopUpAsync(BudgetTopUpRequested e, CancellationToken ct = default)
    {
        var requester = e.Actor.UserId is int id ? await _users.GetRecipientAsync(id, ct) : null;
        var html      = new StringBuilder("<h3>Budget Top-Up Request</h3><table cellpadding=\"6\">");
        Row(html, "Month", e.YearMonth);
        Row(html, "Budget / WBS", e.ScopeLabel);
        Row(html, "Requested Additional Amount", $"{e.Amount:N0} VND");
        Row(html, "Reason", e.Reason);
        Row(html, "Requested By", requester is null ? e.Actor.UserName : $"{requester.FullName} ({requester.Email})");
        html.Append("</table>");

        await _emails.InsertAsync(new EmailNotification
        {
            EventType       = EmailEventTypes.BudgetTopUp,
            EntityType      = AuditEntityTypes.DepartmentBudget,
            EntityId        = e.Id,
            ReferenceNo     = e.YearMonth,
            DedupKey        = $"BudgetTopUp:{e.Id}",
            ToAddresses     = e.ContactEmail,
            Subject         = $"[MMS] Budget Top-Up Request ({e.YearMonth}) — {e.ScopeLabel}",
            BodyHtml        = html.ToString(),
            Status          = EmailStatuses.Pending,
            MaxAttempts     = Math.Max(1, _options.MaxAttempts),
            CreatedByUserId = e.Actor.UserId,
            CreatedAt       = _clock.UtcNow,
        }, ct);
    }

    private static void Row(StringBuilder html, string label, string? value) =>
        html.Append(
            $"""<tr><td style="color:#44474e">{E(label)}</td><td><strong>{E(value ?? "—")}</strong></td></tr>""");

    private static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);

    // ------------------------------------------------------------------ đọc --

    public async Task<PagedResult<EmailNotificationDto>> SearchAsync(
        PagedQuery query, EmailNotificationFilter filter, CancellationToken ct = default)
    {
        var result = await _emails.SearchAsync(query, filter, ct);

        return result.Map(ToDto);
    }

    public async Task<EmailNotificationDetailDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var email = await _emails.GetByIdAsync(id, ct)
                    ?? throw new NotFoundException("Email notification not found.");

        return new EmailNotificationDetailDto(ToDto(email), email.BodyHtml);
    }

    public async Task<IReadOnlyList<EmailStatusCountDto>> GetStatusSummaryAsync(CancellationToken ct = default)
    {
        var counts = await _emails.CountByStatusAsync(ct);

        // Trả đủ bốn trạng thái kể cả khi chưa có dòng nào, để màn hình không
        // nhảy cột mỗi lần hàng đợi đổi.
        return [.. EmailStatuses.All.Select(status => new EmailStatusCountDto(
            status,
            counts.FirstOrDefault(c => c.Status == status)?.Count ?? 0))];
    }

    /// <summary>Đưa một email hỏng trở lại hàng đợi để job nền thử lại.</summary>
    public async Task<EmailNotificationDetailDto> RequeueAsync(int id, CancellationToken ct = default)
    {
        var email = await _emails.GetByIdAsync(id, ct)
                    ?? throw new NotFoundException("Email notification not found.");

        if (email.Status == EmailStatuses.Sent)
        {
            throw new BusinessRuleException(
                NotificationErrors.EmailAlreadySent, "This email has already been sent and cannot be requeued.");
        }

        await _emails.RequeueAsync(id, _clock.UtcNow, ct);

        return await GetByIdAsync(id, ct);
    }

    /// <summary>
    /// Xếp hàng email cảnh báo tồn kho thấp cho GPS &amp; PM, chống trùng 1 email/ngày
    /// cho mỗi cặp (Vật tư, Kho) qua DedupKey (QĐ-40).
    /// </summary>
    public async Task<bool> EnqueueLowStockAlertAsync(
        LowStockDetected balance, MaterialInfo material, CodeName warehouse, CancellationToken ct = default)
    {
        var gps = await _users.GetRecipientsByRoleAsync(RoleCodes.Gps, null, ct);
        var pm  = await _users.GetRecipientsByRoleAsync(RoleCodes.Pm,  null, ct);

        var addresses = gps.Concat(pm)
            .Select(r => r.Email)
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (addresses.Count == 0)
        {
            return false;
        }

        var dayKey = _clock.UtcNow.ToString("yyyyMMdd");
        var min    = balance.MinStockLevel;
        var link   = $"{_options.AppBaseUrl.TrimEnd('/')}/inventory";
        var html   = new StringBuilder();
        html.Append("<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;color:#1b1b1f\">");
        html.Append("<h2 style=\"margin:0 0 8px;color:#b3261e\">Low Stock Alert: Below Minimum Level</h2>");
        html.Append("<table cellpadding=\"6\" cellspacing=\"0\" style=\"border-collapse:collapse;margin-bottom:16px\">");
        Row(html, "Material", $"{material.MaterialCode} — {material.MaterialName}");
        Row(html, "Warehouse", $"{warehouse.Code} — {warehouse.Name}");
        Row(html, "Available Stock", $"{balance.AvailableQuantity:N2} {material.UomCode}");
        Row(html, "Minimum Level", $"{min:N2} {material.UomCode}");
        Row(html, "Timestamp", _clock.UtcNow.AddHours(7).ToString("dd/MM/yyyy HH:mm") + " (UTC+7)");
        html.Append("</table>");
        html.Append($"<p><a href=\"{E(link)}\" style=\"background:#2f5bd0;color:#fff;padding:10px 18px;border-radius:6px;text-decoration:none\">Open Inventory Screen</a></p>");
        html.Append("</div>");

        var notification = new EmailNotification
        {
            EventType       = EmailEventTypes.LowStockAlert,
            EntityType      = AuditEntityTypes.Material,
            EntityId        = balance.MaterialId,
            ReferenceNo     = $"{material.MaterialCode}@{warehouse.Code}",
            DedupKey        = $"LowStock:{balance.MaterialId}:{balance.WarehouseId}:{dayKey}",
            ToAddresses     = string.Join(';', addresses),
            Subject         = $"[MMS] Low Stock Alert: {material.MaterialCode} ({warehouse.Code})",
            BodyHtml        = html.ToString(),
            Status          = EmailStatuses.Pending,
            AttemptCount    = 0,
            MaxAttempts     = Math.Max(1, _options.MaxAttempts),
            NextAttemptAt   = null,
            CreatedByUserId = _currentUser.UserId,
            CreatedAt       = _clock.UtcNow,
        };

        var emailId = await _emails.InsertAsync(notification, ct);
        if (emailId > 0)
        {
            return true;
        }

        return false;
    }

    private static EmailNotificationDto ToDto(EmailNotification e) => new(
        e.Id, e.EventType, EmailEventTypes.Label(e.EventType), e.EntityType, e.EntityId,
        e.ReferenceNo, e.ToAddresses, e.Subject, e.Status, e.AttemptCount, e.MaxAttempts,
        e.NextAttemptAt, e.LastError, e.SentAt, e.CreatedAt);
}

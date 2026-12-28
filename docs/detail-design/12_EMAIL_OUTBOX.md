# 12 — Email

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Notification/MMS.Notification.Api`, cổng dev 5106 |
| Màn hình | `frontend/mms-web/src/app/features/system/emails` |
| Test | `NotificationAndReportingTests` |

## 1. Phạm vi

Service khác chỉ phát event. Notification soạn thư, xếp hàng đợi, gửi SMTP và thử lại. SMTP hỏng không làm chậm hay chặn nghiệp vụ.

## 2. Trạng thái

| Trạng thái | Ý nghĩa |
|---|---|
| `Pending` | Chờ gửi |
| `Sent` | Đã gửi |
| `Failed` | Gửi hỏng, còn lượt thử |
| `Dead` | Hết lượt thử; phải có người bấm gửi lại |

| Loại thư | Gửi cho |
|---|---|
| `RequestCreated` | Người tạo |
| `RequestSubmitted` | Leader được phân, người dự phòng, danh sách CC |
| `LeaderApproved` | GPS và người tạo |
| `LeaderRejected`, `GpsApproved`, `GpsRejected` | Người tạo và người liên quan |
| `PurchaseOrderSent`, `InboundRequestSent` | Nhà cung cấp, kèm tem QR |
| `LowStockAlert` | GPS, PM |
| `BudgetTopUp` | Người phụ trách ngân sách |

## 3. Quy tắc nghiệp vụ

- Job nền chạy theo nhịp (`Mail:PumpIntervalSeconds`), mỗi nhịp tối đa 20 thư. Khóa Redis `email-pump` giữ cho nhiều bản không gửi cùng một thư.
- Tối đa 5 lần thử, khoảng chờ tăng dần từ 30 giây.
- Chống gửi trùng bằng hai lớp: Inbox chặn event lặp, `DedupKey` chặn hai thư cùng nội dung. Bấm **Gửi lại** thì tạo thư mới có chủ ý.
- Thư gửi nhà cung cấp kèm một file PDF A4 gồm tem QR của từng kiện. Tem sinh lúc gửi từ dữ liệu đã lưu, không nằm trong hàng đợi.
- QR chỉ chứa mã kiện.
- `Mail:Enabled = false` thì thư vẫn xếp hàng, chỉ không gửi.

## 4. API

<!-- AUTO:BEGIN api Notification EmailNotifications -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/email-notifications` | Danh sách email đã xếp hàng, lọc theo trạng thái và sự kiện. | `Email.Read` | `Emails.View` | Admin, PM |
| `GET /api/email-notifications/summary` | Đếm email theo trạng thái, cho dải tổng quan. | `Email.Read` | `Emails.View` | Admin, PM |
| `GET /api/email-notifications/{id}` | Chi tiết một email, kèm nội dung HTML đã dựng. | `Email.Read` | `Emails.View` | Admin, PM |
| `POST /api/email-notifications/{id}/requeue` | Đưa một email hỏng trở lại hàng đợi. Email đã gửi thành công thì từ chối, không để người vận hành vô tình gửi trùng cho người nhận. | `Email.Manage` | `Emails.Manage` | Admin |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/email-notifications/{id}

Chi tiết một email, kèm nội dung HTML đã dựng.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Email notification not found. |

#### POST /api/email-notifications/{id}/requeue

Đưa một email hỏng trở lại hàng đợi. Email đã gửi thành công thì từ chối, không để người vận hành vô tình gửi trùng cho người nhận.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Email notification not found. |
| 422 | `EMAIL_ALREADY_SENT` | This email has already been sent and cannot be requeued. |

<!-- AUTO:END api Notification EmailNotifications -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Notification EmailNotifications EmailDocuments -->

Database `MMS_Notification`.

### `EmailNotifications`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `EventType` | `NVARCHAR(64)` | Không | — | — |
| `EntityType` | `NVARCHAR(64)` | Không | — | — |
| `EntityId` | `INT` | Có | — | — |
| `ReferenceNo` | `NVARCHAR(64)` | Có | — | — |
| `DedupKey` | `NVARCHAR(128)` | Có | — | — |
| `ToAddresses` | `NVARCHAR(1024)` | Không | — | — |
| `Subject` | `NVARCHAR(256)` | Không | — | — |
| `BodyHtml` | `NVARCHAR(MAX)` | Không | — | — |
| `Status` | `NVARCHAR(16)` | Không | — | — |
| `AttemptCount` | `INT` | Không | `(0)` | — |
| `MaxAttempts` | `INT` | Không | `(5)` | — |
| `NextAttemptAt` | `DATETIME2(3)` | Có | — | — |
| `LastError` | `NVARCHAR(1024)` | Có | — | — |
| `SentAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedByUserId` | `INT` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_EmailNotifications_Status] CHECK ([Status]=N'Dead' OR [Status]=N'Failed' OR [Status]=N'Sent' OR [Status]=N'Pending')`
- `CONSTRAINT [CK_EmailNotifications_Attempt] CHECK ([AttemptCount]>=(0))`
- `CREATE INDEX [IX_EmailNotifications_Queue] ON dbo.[EmailNotifications] ([NextAttemptAt], [Id]) INCLUDE ([Status]) WHERE ([Status] IN (N'Pending', N'Failed'))`
- `CREATE UNIQUE INDEX [UX_EmailNotifications_DedupKey] ON dbo.[EmailNotifications] ([DedupKey]) WHERE ([DedupKey] IS NOT NULL)`
- `CREATE INDEX [IX_EmailNotifications_Entity] ON dbo.[EmailNotifications] ([EntityType], [EntityId]) INCLUDE ([EventType], [Status], [CreatedAt])`

### `EmailDocuments`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `EmailId` | `INT` | Không | — | khóa chính |
| `Payload` | `NVARCHAR(MAX)` | Không | — | — |

<!-- AUTO:END tables Notification EmailNotifications EmailDocuments -->

## 6. Phụ thuộc và điểm cần biết

- **Nghe:** sáu event nghiệp vụ và các bản sao để lấy tên, email người nhận.
- Hàng đợi email khác Outbox: Outbox chuyển event giữa các service, còn `EmailNotifications` là danh sách thư của riêng service này.
- Dev dùng `smtp4dev` (cổng 2525), Docker dùng Mailpit. Gửi thật thì đặt `MAIL_*` trong `.env`.

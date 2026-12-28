# 13 — Audit và dashboard

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Reporting/MMS.Reporting.Api`, cổng dev 5107 |
| Màn hình | `frontend/mms-web/src/app/features/dashboard`, `system/audit-logs` |
| Test | `NotificationAndReportingTests` |

## 1. Phạm vi

Gom nhật ký của mọi service về một chỗ để tra, và ghép số liệu tổng quan.

## 2. Trạng thái

Không có vòng đời. Audit chỉ thêm, không sửa, không xóa.

## 3. Quy tắc nghiệp vụ

**Audit**

- Bản gốc nằm ở từng service, ghi cùng transaction với việc nó mô tả: việc bị rollback thì dòng audit cũng mất.
- Mỗi dòng phát `AuditRecorded`; Reporting lưu một bản. Cặp *service, mã gốc* là duy nhất nên không bao giờ nhân đôi.
- Mỗi dòng có người làm, việc, đối tượng, giá trị trước và sau, thiết bị, địa chỉ IP, mã tương quan.
- Việc do event gây ra ghi tên người bấm nút đầu tiên, không ghi "hệ thống".
- IP lấy từ `X-Forwarded-For`, chỉ tin khi request đi qua mạng nội bộ.

**Dashboard**

- Đây là chỗ duy nhất service gọi HTTP sang service khác: Reporting hỏi `/internal/dashboard` của Warehouse, Requisition và Notification.
- Mỗi service có 3 giây để trả lời. Quá giờ thì dùng số gần nhất và hiện cảnh báo "Some figures may be outdated".
- Kết quả 7 ngày được cache 5 giây.

## 4. API

<!-- AUTO:BEGIN api Reporting AuditLogs Dashboard -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/audit-logs` | Danh sách audit log, lọc theo đối tượng, hành động, người dùng và khoảng thời gian. | `Audit.Read` | `AuditLogs.View` | Admin, PM |
| `GET /api/dashboard` | Toàn bộ số liệu tổng quan trong một lần gọi: KPI kèm xu hướng, ngân sách theo phòng ban, vật tư dưới tồn tối thiểu, nhập/xuất sáu tháng, việc chờ duyệt, hoạt động gần đây và thông báo hệ thống. | — | — | Mọi người đã đăng nhập |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

<!-- AUTO:END api Reporting AuditLogs Dashboard -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Reporting AuditLogs -->

Database `MMS_Reporting`.

### `AuditLogs`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `BIGINT` | Không | — | IDENTITY |
| `SourceService` | `NVARCHAR(64)` | Không | — | — |
| `SourceId` | `BIGINT` | Không | — | — |
| `UserId` | `INT` | Có | — | — |
| `UserName` | `NVARCHAR(64)` | Có | — | — |
| `Action` | `NVARCHAR(64)` | Không | — | — |
| `EntityType` | `NVARCHAR(64)` | Không | — | — |
| `EntityId` | `NVARCHAR(64)` | Có | — | — |
| `OldValue` | `NVARCHAR(MAX)` | Có | — | — |
| `NewValue` | `NVARCHAR(MAX)` | Có | — | — |
| `DeviceId` | `NVARCHAR(128)` | Có | — | — |
| `IPAddress` | `NVARCHAR(64)` | Có | — | — |
| `Description` | `NVARCHAR(500)` | Có | — | — |
| `CorrelationId` | `UNIQUEIDENTIFIER` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CREATE INDEX [IX_AuditLogs_Entity] ON dbo.[AuditLogs] ([EntityType], [EntityId], [CreatedAt] DESC)`
- `CREATE INDEX [IX_AuditLogs_CreatedAt] ON dbo.[AuditLogs] ([CreatedAt] DESC) INCLUDE ([UserName], [Action], [EntityType], [EntityId])`
- `CREATE INDEX [IX_AuditLogs_UserId] ON dbo.[AuditLogs] ([UserId], [CreatedAt] DESC)`
- `CREATE UNIQUE INDEX [UX_AuditLogs_Source] ON dbo.[AuditLogs] ([SourceService], [SourceId])`

<!-- AUTO:END tables Reporting AuditLogs -->

## 6. Phụ thuộc và điểm cần biết

- **Nghe:** `audit.recorded`, `identity.user.changed`, `identity.role-permissions.changed`.
- Reporting dừng thì các service khác vẫn chạy bình thường; dòng audit nằm chờ trong queue.

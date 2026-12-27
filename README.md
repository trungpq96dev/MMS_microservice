# MMS Microservices

Bản microservice của MMS. Đã xong **Phase 0–3**: nền tảng, Gateway, Identity,
MasterData, Requisition (yêu cầu xuất, duyệt, ngân sách) Warehouse (tồn kho, picking,
nhận hàng, QR) và Procurement (PR, PO, kế hoạch tháng, phiếu nhập).

```
Angular ─► Gateway (YARP) ─┬─► Identity    ─ MMS_Identity
                           ├─► MasterData  ─ MMS_MasterData
                           ├─► Requisition ─ MMS_Requisition
                           ├─► Warehouse   ─ MMS_Warehouse
                           └─► Procurement ─ MMS_Procurement
        các service trao đổi event qua RabbitMQ (dev: Redis Streams)
```

| Service | Sở hữu | Bản sao nhận qua event |
|---|---|---|
| Identity (5101) | User, role, quyền, token | Phòng ban |
| MasterData (5102) | Vật tư, danh mục, NCC, kho/bin, phòng ban, lookup | User, quyền theo role |
| Requisition (5103) | Yêu cầu xuất, ma trận duyệt, ngân sách, cost center/WBS | User, phòng ban, vật tư, đơn vị, kho |
| Warehouse (5104) | Tồn kho, lô, kiện, lệnh lấy hàng, phiếu xuất, nhận hàng, phiếu nhập kho, sai lệch, kỳ kế toán | Như trên, thêm bin, lý do thiếu, NCC, nhóm vật tư |
| Procurement (5105) | PR, PO, kế hoạch tháng, phiếu nhập không qua PO | Như Warehouse |
| Gateway (5100) | Định tuyến, giới hạn đăng nhập | |

## Chạy trên máy dev (không cần Docker)

Cần .NET SDK 10+, Node 22+, SQL Server Express (`.\SQLEXPRESS`), Redis ở cổng 6379.

```powershell
.\scripts\start-dev.ps1
```

Mở http://localhost:4200. Tài khoản mẫu `admin`, `gps`, `requester`…; mật khẩu nằm ở
`src/Services/Identity/MMS.Identity.Api/appsettings.Development.json`. Database tự tạo ở lần chạy đầu.

Môi trường dev truyền event bằng **Redis Streams**; Docker dùng **RabbitMQ**. Outbox và Inbox giống hệt nhau,
chỉ khác lớp `IMessageTransport` (`Messaging:Transport`).

## Chạy bằng Docker

```powershell
Copy-Item .env.example .env   # rồi điền mật khẩu
.\scripts\new-jwt-key.ps1
docker compose up -d --build
```

Web http://localhost:8080 · RabbitMQ http://localhost:15673 · Jaeger http://localhost:16686

## Test

```powershell
dotnet test tests\MMS.IntegrationTests
```

Chạy năm service thật với database tạm và broker thật, xong tự xóa.

## Luồng xuất kho

1. GPS duyệt → `IssueRequestApproved` → Warehouse chụp phiếu thành `PickOrders`.
2. Nhận/thả phiên → `PickingProgressChanged` → Requisition cập nhật tiến độ.
3. Chốt xuất: Warehouse trừ tồn và ghi `GoodsIssued` cùng transaction → Requisition trừ phần thực xuất, hoàn phần dư.
4. Hủy phiếu đã duyệt: phiếu sang `CancelRequested`, ngân sách vẫn giữ. Kho đồng ý thì `Cancelled` và hoàn tiền;
   đã có người lấy hàng thì kho từ chối, phiếu về `GPSApproved` kèm lý do.

Khác bản monolith: trạng thái và ngân sách trễ một chút sau khi kho chốt (đo trên máy dev: dưới 1,5 giây), và hủy phiếu đã
duyệt trả lời hai bước. Quyết toán được phép cả khi kỳ ngân sách đã đóng, vì hàng đã rời kho.
Báo cáo đối soát ngân sách cũng đã sửa lỗi cộng đôi `Reserve` và `Consume` có sẵn ở bản cũ.

## Luồng mua và nhận hàng

1. Gửi NCC → `PurchaseOrderSent` / `InboundRequestSent` (kèm mã kiện đã in tem) → Warehouse mở `ReceivingOrders` / `InboundOrders`
   và tạo kiện `Expected`. Từ đây kho sở hữu số đã nhận và chặn nhận vượt.
2. Chốt nhận: kho cộng tồn, sinh lô và ghi `PurchaseOrderReceived` / `InboundRequestReceived` cùng transaction. Event mang số
   **lũy kế**, nên nhận lặp hay nhận trễ vẫn ra cùng kết quả.
3. Hủy chứng từ đã gửi NCC: `CancelRequested` → kho trả lời. PO đã nhận hàng thì từ chối; phiếu nhập nhận dở thì hủy phần chưa
   về, giữ hàng đã nhận. Phần đã đặt của kế hoạch tháng chỉ trả lại khi kho đồng ý.

Gợi ý mua (`low-stock-suggestions`, `po-month/suggestions`) tính theo tồn và hàng đang về nên do Warehouse trả lời; cùng với
`/packages`, `/receive`, `/discrepancies`, Gateway tách các đường dẫn này khỏi Procurement.
Khác bản cũ: ghi nhận sai lệch cho phiếu nhập dùng được khi phiếu đã gửi NCC (bản cũ đòi trạng thái `GPSApproved`, trạng thái
phiếu nhập không còn có).

## Quy tắc

1. Service không đọc database của service khác. Cần dữ liệu thì nghe event và giữ bản sao `*Replicas`.
2. Event ghi qua `IOutbox` trong **cùng transaction** với thay đổi. Không có transaction thì ném lỗi.
3. Handler chạy trong transaction của Inbox: message lặp bị bỏ qua, lỗi thì giao lại, quá `MaxDeliveries` thì sang dlq.
4. Broker không đảm bảo thứ tự. Bản sao chỉ nhận event có `Version` lớn hơn bản đang giữ.
5. Chỉ Identity có khóa ký JWT (RS256). Service khác lấy khóa công khai từ `/.well-known`.
6. Lỗi trả về dạng ProblemDetails kèm `code`, giống bản monolith.

## Thêm một service

1. Tạo project trong `src/Services`, gọi `AddMmsService(...)`, `AddReplicatedPermissions()`, `InitializeMmsServiceAsync()`, `UseMmsService()`.
2. Đặt script vào `Database/` (gồm `02_messaging.sql` và `03_replicas.sql`); đăng ký bản sao bằng `AddReplica<TEvent>("dbo.XReplicas")`.
3. Khai báo queue và event nó nghe trong `EventTopology`.
4. Khởi động lại Identity/MasterData một lần với `MMS_Messaging__RepublishSnapshots=true` để service mới có dữ liệu ban đầu.
5. Thêm route ở Gateway và mở menu trong `frontend/mms-web/src/app/core/migration/migrated-features.ts`.

## Chưa có

- Import/Export Excel danh mục (Phase 5): nút đang ẩn, API trả 501 `NOT_MIGRATED`.
- **Email gửi NCC khi gửi PO/phiếu nhập**: trạng thái chuyển sang Sent nhưng chưa có thư nào được gửi (Phase 4).
- Email thông báo duyệt/từ chối, cảnh báo tồn thấp, email xin bổ sung ngân sách (Phase 4, Notification).
- API `inventory/stock-inbound` (Angular không dùng); kiểm kê, IQC, put-away, trả NCC (Phase 5).
- Đóng kỳ kế toán: Warehouse đã chặn theo `FiscalPeriods`, thao tác đóng kỳ đi cùng SAP ở Phase 4.
- Xem audit log: mỗi service ghi `dbo.AuditLogs` của mình, Phase 4 mới gom về một màn hình.
- Notification, Reporting.

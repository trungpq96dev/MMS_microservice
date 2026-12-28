# MMS Microservices

Bản microservice của MMS. Đã xong **Phase 0–6**: nền tảng, Gateway, Identity,
MasterData, Requisition (yêu cầu xuất, duyệt, ngân sách) Warehouse (tồn kho, picking,
nhận hàng, QR, đối chiếu SAP), Procurement (PR, PO, kế hoạch tháng, phiếu nhập), Notification (email) và
Reporting (dashboard, audit).

```
Angular ─► Gateway (YARP) ─┬─► Identity    ─ MMS_Identity
                           ├─► MasterData  ─ MMS_MasterData
                           ├─► Requisition ─ MMS_Requisition
                           ├─► Warehouse   ─ MMS_Warehouse
                           ├─► Procurement ─ MMS_Procurement
                           ├─► Notification─ MMS_Notification
                           └─► Reporting   ─ MMS_Reporting
        các service trao đổi event qua RabbitMQ (dev: Redis Streams)
```

| Service | Sở hữu | Bản sao nhận qua event |
|---|---|---|
| Identity (5101) | User, role, quyền, token | Phòng ban |
| MasterData (5102) | Vật tư, danh mục, NCC, kho/bin, phòng ban, lookup | User, quyền theo role |
| Requisition (5103) | Yêu cầu xuất, ma trận duyệt, ngân sách, cost center/WBS | User, phòng ban, vật tư, đơn vị, kho |
| Warehouse (5104) | Tồn kho, lô, kiện, lệnh lấy hàng, phiếu xuất, nhận hàng, phiếu nhập kho, sai lệch, kỳ kế toán, đối chiếu SAP | Như trên, thêm bin, lý do thiếu, NCC, nhóm vật tư |
| Procurement (5105) | PR, PO, kế hoạch tháng, phiếu nhập không qua PO | Như Warehouse |
| Notification (5106) | Hàng đợi email, tem QR đính kèm, gửi SMTP | Như Warehouse |
| Reporting (5107) | Audit gom từ mọi service, dashboard | User |
| Gateway (5100) | Định tuyến, giới hạn đăng nhập | |

Tài liệu đầy đủ: [docs](docs/README.md).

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

Web http://localhost:8080 · RabbitMQ http://localhost:15673 · Hộp thư thử http://localhost:8025 · Jaeger http://localhost:16686

## Test

```powershell
dotnet test tests\MMS.IntegrationTests
```

Chạy bảy service thật với database tạm và broker thật, xong tự xóa.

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

## Email, audit, dashboard, SAP

- **Email:** service nghiệp vụ chỉ phát event; Notification soạn thư, lưu hàng đợi rồi gửi SMTP, lỗi thì thử lại giãn dần. Hai lớp chống
  trùng: Inbox và `DedupKey`. Dev dùng `smtp4dev` (cổng 2525), Docker dùng Mailpit; gửi thật thì đặt `MAIL_*` trong `.env`.
- **Audit:** bản gốc ghi ở từng service, cùng transaction với nghiệp vụ; `AuditRecorded` đưa một bản về Reporting để tra một chỗ.
- **Dashboard:** Reporting hỏi `/internal/dashboard` của Warehouse, Requisition, Notification rồi ghép lại. Đây là chỗ duy nhất gọi HTTP
  giữa các service; service nào không trả lời trong 3 giây thì dùng số gần nhất kèm cảnh báo.
- **SAP nằm trong Warehouse:** đóng kỳ phải chung transaction với sổ kho. Riêng bổ sung ngân sách đi qua `BudgetTopUpApproved` →
  Requisition → `BudgetTopUpPosted`; bị từ chối thì dòng lệch trở lại chưa xử lý kèm lý do.

## Nghiệp vụ kho và Excel danh mục

- **IQC, put-away, kiểm kê, trả NCC** nằm trong Warehouse (`Features/Quality`, `Stocktakes`, `VendorReturns`), chung transaction với lô, số dư và sổ cái.
- **Duyệt kiểm kê** áp phần chênh lệch vào lô, số dư và ghi sổ `Adjustment`. Đếm theo lô nên khi thiếu hàng, hệ thống không biết thùng nào mất:
  `inventory/reconciliation` báo `excessPackageLots` để người kho xử lý kiện.
- **Xuất trả NCC** trừ tồn và ghi sổ `ReturnToVendor`. Hàng còn nằm trong kiện thì dòng trả phải có `packageId`.
- **Excel danh mục:** người dùng và vai trò ở Identity, sáu danh mục còn lại ở MasterData; gateway chia theo đường dẫn. Dòng vừa nạp được phát
  event như khi sửa tay. Phòng ban và người dùng tham chiếu chéo nhau: nạp phòng ban mới xong, chờ một giây rồi nạp người dùng.

## Thử tải

```powershell
$env:MMS_LOAD_PASSWORD = '<mật khẩu tài khoản demo>'
dotnet run -c Release --project tests/MMS.LoadTest -- --url http://localhost:5100 --readers 20 --writers 6 --seconds 30
```

Công cụ tạo phiếu và xuất kho thật, nên chỉ chạy trên database thử. Hết tải nó chờ event chạy xong rồi kiểm sổ: tồn phải giảm đúng số đã
xuất, sổ kho và sổ ngân sách phải khớp. Sai một dòng là trả mã lỗi 1. Thêm `--max-p95 <ms>` và `--max-error-percent <số>` để đặt ngưỡng.

## Chạy nhiều bản và Kubernetes

Mọi service chạy được nhiều bản cùng lúc: dựng schema, gửi thư và dọn phiên có khóa; Inbox chặn xử lý trùng; đổi quyền có hiệu lực ở các bản
khác sau tối đa 10 giây; Angular vào thẳng WebSocket nên không cần sticky session. Giao dịch bị SQL Server chọn làm nạn nhân deadlock tự chạy
lại tối đa 3 lần, nên trong `ExecuteInTransactionAsync` không được sửa biến khai báo bên ngoài.

```powershell
kubectl create namespace mms
kubectl -n mms create secret generic mms-secrets --from-literal=sql-password='...' --from-literal=rabbitmq-password='...' --from-literal=demo-password='...' --from-file=jwt-key.pem=secrets/jwt-key.pem
kubectl apply -k deploy/k8s/overlays/demo
kubectl -n mms port-forward svc/web 8080:80
```

- `deploy/k8s/base`: chín Deployment, không có hạ tầng. `overlays/demo` thêm SQL Server, Redis, RabbitMQ một bản và tài khoản demo, **chỉ để chạy thử**.
- Môi trường thật: tạo overlay riêng, trỏ `mms-config` sang dịch vụ có dự phòng, dùng tài khoản SQL riêng thay cho `sa`.
- Mất database thì pod bị rút khỏi Service chứ không khởi động lại (`/health` khác `/health/live`).
- CI triển khai overlay này lên `kind` rồi cập nhật Warehouse và Requisition ngay giữa lúc có tải.

## Quy tắc

1. Service không đọc database của service khác. Cần dữ liệu thì nghe event và giữ bản sao `*Replicas`.
2. Event ghi qua `IOutbox` trong **cùng transaction** với thay đổi. Không có transaction thì ném lỗi.
3. Handler chạy trong transaction của Inbox: message lặp bị bỏ qua, lỗi thì giao lại, quá `MaxDeliveries` thì sang dlq.
4. Broker không đảm bảo thứ tự. Bản sao chỉ nhận event có `Version` lớn hơn bản đang giữ.
5. Chỉ Identity có khóa ký JWT (RS256). Service khác lấy khóa công khai từ `/.well-known`.
6. Lỗi trả về dạng ProblemDetails kèm `code`, giống bản monolith.

## Cấu trúc code

Bảy service có cùng một khung. Tìm code theo nghiệp vụ, không theo loại lớp:

```
src/Services/<Tên>/MMS.<Tên>.Api/
  Features/<Nghiệp vụ>/   controller, service, repository, DTO, entity của nghiệp vụ đó
  Common/                 quyền (Policies.cs) và mã lỗi (<Tên>Errors.cs) của service
  Messaging/              event nhận về và event phát đi
  Replicas/               bản sao dữ liệu của service khác, chỉ đọc
  Database/               script SQL, tự chạy khi khởi động
  Program.cs
```

| Service | Nghiệp vụ trong `Features/` |
|---|---|
| Identity | `Auth`, `Excel`, `Roles`, `Users` |
| MasterData | `Categories`, `Departments`, `Excel`, `Lookups`, `Materials`, `ShortageReasons`, `Suppliers`, `Units`, `Warehouses` |
| Requisition | `ApprovalRules`, `Budgets`, `Dashboard`, `IssueRequests` |
| Warehouse | `Dashboard`, `Inventory`, `Picking`, `QrCodes`, `Quality`, `Receiving`, `Sap`, `Stocktakes`, `VendorReturns` |
| Procurement | `InboundRequests`, `MonthlyPlans`, `PurchaseOrders`, `PurchaseRequests` |
| Notification | `Dashboard`, `Emails`, `Labels` |
| Reporting | `Audit`, `Dashboard` |

Namespace trùng đường dẫn thư mục. Warehouse giữ `PickOrder`, `ReceivingOrder`, `InboundOrder`: đó là bản của kho về phiếu xuất
(Requisition), đơn mua và phiếu nhập (Procurement), không phải chứng từ gốc.

## Thêm một service

1. Tạo project trong `src/Services`, gọi `AddMmsService(...)`, `AddReplicatedPermissions()`, `InitializeMmsServiceAsync()`, `UseMmsService()`.
   Quyền khai ở `Common/Policies.cs`, đăng ký bằng `AddSingleton(Policies.Permissions)`.
2. Đặt script vào `Database/` (gồm `02_messaging.sql` và `03_replicas.sql`); đăng ký bản sao bằng `AddReplica<TEvent>("dbo.XReplicas")`.
3. Khai báo queue và event nó nghe trong `EventTopology`.
4. Khởi động lại Identity/MasterData một lần với `MMS_Messaging__RepublishSnapshots=true` để service mới có dữ liệu ban đầu.
5. Thêm route ở Gateway; menu Angular theo quyền của người dùng.
6. Thêm service vào `SERVICES` trong `scripts/gen-detail-design.py` và viết file trong `docs/detail-design`.

## Chưa có

- API `inventory/stock-inbound`: Angular không dùng, gateway trả 501 `NOT_MIGRATED`.
- `FreezeInventory` của phiên kiểm kê chỉ được lưu, chưa chặn xuất nhập (bản gốc cũng vậy).
- Môi trường thật: SQL Server, Redis, RabbitMQ có dự phòng và sao lưu; TLS/Ingress; gom log và cảnh báo.

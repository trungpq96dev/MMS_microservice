# Kiến trúc hệ thống

MMS Microservices quản lý vật tư nhà máy: xin vật tư, duyệt, xuất kho, mua hàng, nhận hàng, đối chiếu kế toán. Hệ thống gồm bảy service nghiệp vụ và một gateway; mỗi service có database riêng và trao đổi với nhau bằng event.

Vì sao thiết kế như vậy: [quyết định kỹ thuật](../00_DECISIONS.md). Chi tiết từng phần: [thiết kế chi tiết](../detail-design/README.md).

## 1. Toàn cảnh

```mermaid
flowchart LR
    U[Trình duyệt, tablet, máy quét] --> W[Web<br/>nginx + Angular]
    W --> G[Gateway<br/>YARP]
    G --> ID[Identity]
    G --> MD[MasterData]
    G --> RQ[Requisition]
    G --> WH[Warehouse]
    G --> PR[Procurement]
    G --> NT[Notification]
    G --> RP[Reporting]
    ID & MD & RQ & WH & PR & NT & RP <--> B{{RabbitMQ}}
    ID --- D1[(MMS_Identity)]
    MD --- D2[(MMS_MasterData)]
    RQ --- D3[(MMS_Requisition)]
    WH --- D4[(MMS_Warehouse)]
    PR --- D5[(MMS_Procurement)]
    NT --- D6[(MMS_Notification)]
    RP --- D7[(MMS_Reporting)]
    NT --> S[SMTP]
    RP -. HTTP nội bộ, chỉ dashboard .-> RQ & WH & NT
```

Mọi service còn dùng chung một Redis: cache, khóa phân tán, danh sách token đã thu hồi, tín hiệu SignalR giữa các bản.

| Service | Cổng dev | Làm chủ |
|---|---|---|
| Gateway | 5100 | Định tuyến, giới hạn đăng nhập. Không có database |
| Identity | 5101 | Người dùng, vai trò, quyền, token |
| MasterData | 5102 | Vật tư, danh mục, nhà cung cấp, kho, bin, phòng ban |
| Requisition | 5103 | Yêu cầu xuất, duyệt, ngân sách |
| Warehouse | 5104 | Tồn kho, lấy hàng, nhận hàng, IQC, kiểm kê, kỳ kế toán, đối chiếu SAP |
| Procurement | 5105 | PR, PO, kế hoạch tháng, phiếu nhập |
| Notification | 5106 | Soạn và gửi email, tem QR |
| Reporting | 5107 | Audit gom, dashboard |

## 2. Đường đi của một request

1. Trình duyệt gọi `/api/...` ở cùng địa chỉ với trang web. nginx (hoặc proxy của `ng serve`) chuyển sang gateway.
2. Gateway chọn service theo đường dẫn. Đường chưa chuyển sang trả 501 `NOT_MIGRATED`.
3. Service kiểm chữ ký token bằng khóa công khai của Identity, kiểm token có bị thu hồi không, rồi kiểm quyền trên bản sao của mình.
4. Bộ lọc kiểm dạng dữ liệu, sai thì trả 400.
5. Service nghiệp vụ chạy trong một transaction: khóa dòng, kiểm quy tắc, ghi dữ liệu, ghi audit, ghi event vào Outbox.
6. Lỗi nào cũng về một dạng ProblemDetails có `code`.

Một số đường dẫn trông thuộc service này nhưng do service khác trả lời, để giao diện không phải đổi so với bản cũ:

| Đường dẫn | Service trả lời | Vì sao |
|---|---|---|
| `/api/purchase-orders/{id}/packages`, `/api/inbound-requests/{id}/packages`, `/receive`, `/discrepancies` | Warehouse | Kho làm chủ kiện và số đã nhận |
| `/api/purchase-requests/low-stock-suggestions`, `/api/po-month/suggestions` | Warehouse | Cần số tồn |
| `/api/master-excel/users`, `/roles` | Identity | Cần băm mật khẩu và kiểm quyền Admin |
| `/api/lookups/roles` | Identity | Vai trò nằm ở đó |

## 3. Ai làm chủ dữ liệu nào

Mỗi loại dữ liệu có đúng một service được sửa. Service khác cần thì giữ **bản sao** hoặc **bản chụp**.

- **Bản sao** (`*Replicas`): luôn chạy theo bản gốc. Ví dụ tên vật tư, tên phòng ban.
- **Bản chụp**: cố định tại thời điểm chứng từ được gửi đi. Ví dụ đơn giá trên phiếu xuất, số lượng đặt trên PO. Danh mục đổi sau đó không làm đổi chứng từ cũ.

Khi chứng từ sang service khác, quyền sửa cũng sang theo:

| Chứng từ | Trước | Sau khi chuyển |
|---|---|---|
| Phiếu xuất | Requisition làm chủ tới lúc GPS duyệt | Warehouse làm chủ việc lấy hàng; Requisition chỉ nghe kết quả |
| PO, phiếu nhập | Procurement làm chủ tới lúc gửi nhà cung cấp | Warehouse làm chủ số đã nhận; Procurement chỉ nghe kết quả |

## 4. Cách các service nói chuyện

### Gửi: Outbox

Event ghi vào `OutboxMessages` **trong cùng transaction** với thay đổi. Không có transaction thì code ném lỗi ngay. Job nền đẩy event lên broker, broker xác nhận thì mới đánh dấu đã gửi.

Vì vậy không có chuyện "đã đổi dữ liệu mà quên báo" hay "đã báo mà dữ liệu bị rollback". Broker hỏng thì event nằm chờ, thử lại giãn dần tới tối đa 60 giây.

### Nhận: Inbox

Broker có thể giao một message hơn một lần. Bên nhận ghi mã message vào `InboxMessages` trong cùng transaction với việc xử lý; trùng mã thì bỏ qua.

### Sai thứ tự

Broker không bảo đảm thứ tự, nên mỗi event mang số tăng dần của bên gửi:

- Bản sao chỉ nhận bản có số lớn hơn.
- Kết quả nhận hàng mang **số lũy kế**, không phải số của từng đợt.
- Lệnh hủy đến trước lệnh mở thì kho ghi nhớ, chứng từ đến sau không được mở.
- Chứng từ nhắc tới vật tư chưa biết thì để giao lại sau.

### Lỗi mãi không xử lý được

Quá 10 lần thì message sang hàng chết `<queue>.dlq`, các message khác vẫn chạy. Cách xử lý: [vận hành, mục 5](../OPERATIONS_AND_CUTOVER.md).

### Hai đường truyền

Docker và môi trường thật dùng RabbitMQ (quorum queue). Máy dev không có RabbitMQ thì dùng Redis Streams. Outbox và Inbox giống hệt nhau; CI chạy đủ bộ test trên cả hai.

### Danh sách event

Bảng đầy đủ: [00_OVERVIEW, mục 5](../detail-design/00_OVERVIEW_AND_CONVENTIONS.md).

## 5. Luồng xuất kho

```mermaid
sequenceDiagram
    actor R as Requester
    actor L as Leader
    actor P as GPS
    actor K as Thủ kho
    participant Q as Requisition
    participant W as Warehouse
    R->>Q: Tạo và gửi phiếu
    L->>Q: Duyệt
    Note over Q: Giữ ngân sách
    P->>Q: Duyệt
    Q--)W: IssueRequestApproved
    Note over W: Mở lệnh lấy hàng
    K->>W: Nhận phiếu, quét kiện
    W--)Q: PickingProgressChanged
    K->>W: Chốt
    Note over W: Trừ lô, số dư, kiện, ghi sổ trong một transaction
    W--)Q: GoodsIssued
    Note over Q: Chuyển tiền giữ thành đã dùng, hoàn phần thiếu
```

### Hủy phiếu đã duyệt

```mermaid
sequenceDiagram
    actor R as Người hủy
    participant Q as Requisition
    participant W as Warehouse
    R->>Q: Hủy, kèm lý do
    Note over Q: CancelRequested, tiền vẫn giữ
    Q--)W: IssueCancelRequested
    alt Chưa ai động vào hàng
        W--)Q: Đồng ý
        Note over Q: Cancelled, hoàn tiền
    else Đã quét hoặc đang có người giữ phiếu
        W--)Q: Từ chối, kèm lý do
        Note over Q: Về GPSApproved
    end
```

Kho khóa dòng phiếu trước khi trả lời, nên "hủy" và "lấy hàng" bấm cùng lúc thì chỉ một bên thắng.

## 6. Luồng mua và nhận hàng

```mermaid
sequenceDiagram
    actor B as Buyer
    actor K as Thủ kho
    participant P as Procurement
    participant W as Warehouse
    participant N as Notification
    B->>P: Lập và gửi PO
    Note over P: Chốt mã kiện để in tem
    P--)W: PurchaseOrderSent
    P--)N: PurchaseOrderSent
    Note over W: Tạo kiện Expected
    Note over N: Thư kèm PDF tem QR
    K->>W: Quét kiện, chốt đợt nhận
    Note over W: Tạo lô, cộng tồn, ghi sổ
    W--)P: PurchaseOrderReceived, số lũy kế
```

Phiếu nhập không qua PO đi y như vậy với `InboundRequestSent` và `InboundRequestReceived`. Phiếu nhập và PO sinh từ kế hoạch tháng đều giữ chỗ trên kế hoạch, nên không đặt trùng được.

## 7. Bảo vệ số liệu

| Nguy cơ | Thứ chặn |
|---|---|
| Hai người nhận một phiếu | Chỉ mục duy nhất trên phiên đang mở |
| Một kiện quét hai lần | Chỉ mục duy nhất trên lần quét còn hiệu lực |
| Gửi lại do mạng chập chờn | `ScanId` duy nhất |
| Event đến hai lần | Inbox |
| Giữ tiền hai lần | Khóa dòng ngân sách, cộng chỉ mục duy nhất theo phiếu |
| Tồn âm, ngân sách âm | `UPDATE` có điều kiện, cộng ràng buộc `CHECK` |
| Đặt quá kế hoạch tháng | Trần nằm trong chính câu `UPDATE` |
| Hai transaction khóa chéo | Khóa theo cùng thứ tự; bị chọn làm nạn nhân thì tự chạy lại |

Giữa hai service không có transaction chung. Số liệu hai bên khớp sau khi event chạy xong, thường khoảng một giây.

## 8. Bảo mật

- Identity ký token bằng khóa riêng RS256. Service khác chỉ có khóa công khai nên không tự làm ra token được.
- Quyền kiểm ở service, không chỉ ẩn nút trên giao diện.
- Chỉ web và gateway nhận kết nối từ ngoài. `/internal/*`, `/.well-known/*` và database không có đường vào.
- Mật khẩu và khóa truyền bằng biến môi trường `MMS_*` hoặc secret, không nằm trong code.
- Container chạy bằng tài khoản thường, bỏ mọi capability.

## 9. Theo dõi

- **Trace:** mỗi thao tác mang một mã xuyên qua gateway, service và cả event. Đặt `OTEL_EXPORTER_OTLP_ENDPOINT` thì xem được trong Jaeger.
- **Log:** Serilog ra console, có tên service.
- **Sức khỏe:** `/health` trả 503 khi mất database. Mất broker hay Redis chỉ là `degraded`, vì service vẫn phục vụ được. `/health/live` chỉ cho biết tiến trình còn sống.
- **Audit:** xem gom ở **System → Audit Logs**.

## 10. Khi một service dừng

| Service dừng | Còn làm được | Không làm được |
|---|---|---|
| Identity | Ai đã đăng nhập vẫn làm việc tới khi token hết hạn | Đăng nhập, làm mới token |
| MasterData | Mọi chứng từ, nhờ bản sao | Sửa và tra danh mục |
| Requisition | Lấy hàng phiếu đã sang kho, mua, nhận hàng | Lập và duyệt phiếu xuất |
| Warehouse | Lập, duyệt phiếu; lập, gửi PO. Phiếu tự vào kho khi có lại | Lấy hàng, nhận hàng, xem tồn |
| Procurement | Xuất kho, nhận hàng của đơn đã gửi | Lập đơn mua |
| Notification | Mọi nghiệp vụ; thư gửi sau | Email |
| Reporting | Mọi nghiệp vụ | Dashboard, tra audit |
| RabbitMQ | Từng service riêng lẻ; event nằm chờ | Chuyển việc giữa các service |
| Redis | Phần lớn nghiệp vụ | Thu hồi token tức thì, khóa giữa nhiều bản, đồng bộ màn hình giữa nhiều bản |
| SQL Server | Không gì cả | Mọi thứ |

Hai trường hợp đã thử thật: tắt Warehouse trong lúc GPS duyệt, và tắt hẳn một bản Warehouse, một bản Requisition trong lúc có tải. Các dòng còn lại suy ra từ thiết kế.

## 11. Triển khai

- **Dev:** `scripts/start-dev.ps1`, không cần Docker.
- **Docker Compose:** một máy, đủ mọi thành phần.
- **Kubernetes:** `deploy/k8s`. Gateway, Identity, Requisition và Warehouse có hai bản trở lên; cập nhật cuốn chiếu.

Xem [kế hoạch triển khai](../DEPLOY_PLAN.md).

## 12. Kiểm thử

| Loại | Ở đâu |
|---|---|
| Tích hợp | `tests/MMS.IntegrationTests`: bảy service thật, database tạm, broker thật |
| Tải | `tests/MMS.LoadTest`: đọc và xuất kho song song, rồi đối chiếu sổ |
| UAT | [Kịch bản test](../KICH_BAN_TEST.md) |
| CI | Năm job: backend với RabbitMQ, backend với Redis Streams, frontend, Docker Compose, Kubernetes có tải |

## 13. Chỗ còn thiếu

- SQL Server, Redis và RabbitMQ trong bản triển khai mẫu chỉ có một bản, không sao lưu.
- Chưa có HTTPS, Ingress, nơi gom log và cảnh báo.
- Chưa có công cụ chuyển dữ liệu từ bản monolith.
- Dashboard và audit vào sau nghiệp vụ một nhịp.

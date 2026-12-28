# Quyết định kỹ thuật

Mỗi mục ghi điều đã chọn, vì sao, và cái giá phải trả. Mã `MS-` để phân biệt với `QĐ-` của bản monolith.

## Tách service

### MS-01 — Tách theo người làm chủ dữ liệu, không theo màn hình

Bảy service ứng với bảy nhóm dữ liệu có một người chịu trách nhiệm rõ ràng. Màn hình giữ nguyên như bản cũ và có thể gọi vài service.

**Giá:** gateway phải tách một số đường dẫn, ví dụ kiện của PO nằm ở Warehouse.

### MS-02 — Ngân sách ở chung với phiếu xuất

Leader duyệt phải giữ tiền và đổi trạng thái phiếu cùng lúc. Tách ngân sách thành service riêng thì mỗi lần duyệt là một giao dịch xuyên service, có thể kẹt giữa chừng.

**Giá:** Requisition là service có nhiều quy tắc nhất về tiền.

### MS-03 — Đối chiếu SAP và kỳ kế toán nằm trong Warehouse

Đóng kỳ phải chặn được giao dịch kho ngay lập tức. Nếu kỳ nằm ở service khác, một phiếu xuất có thể lọt vào kỳ vừa đóng trong lúc event đang đi.

**Giá:** Warehouse là service lớn nhất.

### MS-04 — Nhận hàng thuộc Warehouse, đơn mua thuộc Procurement

Số đã nhận gắn với lô, kiện và sổ kho. Procurement chỉ nghe kết quả.

## Trao đổi dữ liệu

### MS-05 — Mỗi service một database, chia sẻ bằng event

Không service nào đọc database của service khác. Cần dữ liệu thì giữ bản sao.

**Vì sao không gọi HTTP lẫn nhau:** service này chết kéo theo service kia, và mỗi màn hình danh sách thành hàng chục lời gọi.

**Giá:** dữ liệu trùng ở nhiều nơi và trễ khoảng một giây.

### MS-06 — Outbox và Inbox bắt buộc

Event ghi chung transaction với dữ liệu; nhận thì ghi mã để chống trùng. Không có transaction thì code từ chối ghi event, để không ai vô tình gửi thẳng lên broker.

### MS-07 — Bản sao nhận theo số thứ tự

Mỗi event mang Id của dòng Outbox. Bản sao bỏ qua số nhỏ hơn. Nhờ vậy không cần broker bảo đảm thứ tự, và chạy được nhiều bản cùng nghe một queue.

### MS-08 — Kết quả nhận hàng gửi số lũy kế

Gửi "đã nhận tổng cộng 12" thay vì "nhận thêm 7". Mất, lặp hay đảo thứ tự thì tin cuối cùng vẫn cho số đúng.

### MS-09 — Chụp dữ liệu lên chứng từ khi gửi đi

Phiếu sang kho mang theo số lượng, đơn giá, cờ đóng kiện. Danh mục đổi sau đó không ảnh hưởng.

### MS-10 — Ngoại lệ duy nhất gọi HTTP: dashboard

Reporting hỏi ba service rồi ghép. Dashboard cần số hiện tại và chịu được việc thiếu một phần. Mỗi service có 3 giây; quá thì dùng số cũ kèm cảnh báo.

### MS-11 — Hai đường truyền sau một giao diện

RabbitMQ cho môi trường thật, Redis Streams cho máy dev không cài được RabbitMQ. CI chạy cả hai để đường ít dùng không hỏng âm thầm.

## Nhất quán

### MS-12 — Hủy chứng từ đã sang service khác là một câu hỏi

Requisition và Procurement không tự hủy; chúng hỏi kho rồi chờ. Trạng thái trung gian là `CancelRequested`.

**Vì sao:** chỉ kho biết hàng đã bị động vào chưa. Hủy ngay rồi báo sau thì có lúc phiếu đã hủy mà hàng vẫn ra khỏi kho.

**Giá:** người dùng thấy thêm một trạng thái trong khoảng một giây, hoặc lâu hơn khi kho dừng.

### MS-13 — Ngân sách quyết toán theo số lượng, tự tính tiền

`GoodsIssued` chỉ mang số lượng. Requisition nhân với đơn giá trên phiếu gốc, nên số đã dùng cộng số hoàn luôn bằng số đã giữ.

### MS-14 — Quyết toán được cả khi kỳ ngân sách đã đóng

Hàng đã rời kho là việc đã rồi. Từ chối ghi sổ chỉ làm sổ sai.

### MS-15 — Tự chạy lại khi bị deadlock

Transaction bị SQL Server chọn làm nạn nhân được chạy lại tối đa 3 lần.

**Ràng buộc cho người viết code:** không sửa biến khai báo bên ngoài lambda, vì lambda có thể chạy hơn một lần. Mã cần giữ nguyên giữa các lần, ví dụ `ScanId`, thì sinh ở ngoài.

### MS-16 — Khóa kiện trước, khóa lô sau

Thử tải phát hiện hai phiếu chốt cùng lúc khóa chéo nhau. Mọi đường ghi tồn theo cùng một thứ tự khóa.

## Bảo mật

### MS-17 — Token RS256, khóa riêng chỉ ở Identity

Bản cũ dùng một khóa chung cho cả ký lẫn kiểm. Khi có nhiều service, ai giữ khóa cũng làm giả được token, nên tách thành khóa riêng và khóa công khai.

### MS-18 — Kiểm quyền trên bản sao, có cache ngắn

Không hỏi Identity ở mỗi request. Đổi quyền tới nơi bằng event; cache 10 giây.

**Giá:** gỡ một quyền có thể còn tác dụng tối đa khoảng 10 giây.

## Vận hành

### MS-19 — Mất broker không làm service ngừng nhận việc

`/health` chỉ báo hỏng khi mất database. Event nằm chờ ở Outbox.

### MS-20 — Khóa Redis cho job chỉ được chạy một nơi

Gửi thư và thu hồi phiên dùng khóa tự gia hạn, nhả theo mã của chính người giữ. Lệnh lấy khóa bị quá giờ thì vẫn nhả, vì Redis có thể đã nhận lệnh.

### MS-21 — SignalR vào thẳng WebSocket

Bỏ bước thương lượng thì không cần gắn một người dùng với một bản cố định khi chạy nhiều bản.

### MS-22 — Schema tự dựng lúc khởi động

Mỗi service mang theo script của mình; khóa ở database để nhiều bản khởi động cùng lúc không giẫm nhau.

**Giá:** bản mới và bản cũ chạy song song trong lúc cập nhật, nên thay đổi schema phải tương thích ngược.

## Khác bản monolith

| Chỗ | Bản cũ | Bản này |
|---|---|---|
| Ngân sách sau khi xuất kho | Đổi ngay | Trễ khoảng một giây |
| Hủy phiếu đã duyệt, PO đã gửi | Xong ngay | Chờ kho trả lời |
| Báo cáo đối soát ngân sách | Cộng hai lần `Reserve` và `Consume` | Đúng |
| Duyệt kiểm kê | Chỉ đổi lô | Đổi cả số dư và sổ |
| Xuất trả nhà cung cấp | Không trừ tồn | Trừ tồn, ghi sổ |
| Thao tác sai trạng thái ở IQC, kiểm kê, trả hàng | Lỗi 500 hoặc báo thành công giả | 409, 422 đúng nghĩa |
| Sinh phiếu nhập từ kế hoạch tháng | Bấm lại là sinh trùng | Giữ chỗ trên kế hoạch |
| Nhà cung cấp trong kế hoạch tháng | Luôn điền nhà cung cấp đầu danh sách | Theo danh mục vật tư; sai thì chặn lúc lưu |
| Ghi sai lệch cho phiếu nhập | Đòi một trạng thái không còn tồn tại | Dùng được khi đã gửi nhà cung cấp |

## Còn chờ nghiệp vụ trả lời

| Mã | Câu hỏi | Hiện tại |
|---|---|---|
| Q-01 | Phiếu xuất không chọn WBS thì gán vào đâu? | Tự gán mã đầu tiên của phòng; phòng Sản xuất nhận một mã dự án đầu tư |
| Q-02 | Màn PR và PO có cần trên menu không? | Không có, như bản cũ |
| Q-03 | Có cần nút tạo phiếu kiểm IQC và phiếu trả nhà cung cấp không? | Phải gọi API |
| Q-04 | Có mua một vật tư từ nhiều nhà cung cấp không? | Kế hoạch tháng và phiếu nhập chỉ nhận nhà cung cấp trong danh mục; PR và PO thì không ràng buộc |
| Q-05 | Kiểm kê có cần khóa xuất nhập không? | `FreezeInventory` được lưu nhưng chưa chặn |

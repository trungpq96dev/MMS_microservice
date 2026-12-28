# Kịch bản demo, khoảng 15 phút

Mỗi bước có phần **Làm** và phần **Nói**. Phần Nói trả lời câu hỏi "vì sao làm vậy".

## Chuẩn bị

1. Chạy `.\scripts\start-dev.ps1`, hoặc Docker Compose nếu muốn xem Jaeger và RabbitMQ.
2. Mở ba cửa sổ trình duyệt riêng (ẩn danh hoặc hồ sơ khác nhau) để đăng nhập ba vai cùng lúc.
3. Mở hộp thư thử: http://localhost:5001 (dev) hoặc http://localhost:8025 (Docker).
4. Dùng database thử. Các bước dưới tạo phiếu và trừ tồn thật.

## Phút 1–2 — Toàn cảnh

**Làm:** Đăng nhập `admin`, mở Dashboard. Mở sơ đồ ở [kiến trúc](architecture/SYSTEM_ARCHITECTURE.md).

**Nói:** Bảy service, mỗi service một database. Giao diện giống bản monolith, vì người dùng không cần biết phía sau đã tách. Dashboard là chỗ duy nhất service gọi thẳng nhau; phần còn lại nói chuyện bằng event.

## Phút 3–5 — Xin vật tư và duyệt

**Làm:** `requester` tạo phiếu 20 cái `MAT-001`. `leader_sx2` mở phiếu và bị chặn. `leader` duyệt. Mở **Department Budgets**: *Reserved* tăng 2.000.000. `gps` duyệt.

**Nói:** Giữ tiền và đổi trạng thái phiếu nằm trong một transaction, nên hai việc này ở chung một service. Bấm duyệt nhiều lần cùng lúc cũng chỉ giữ tiền một lần.

## Phút 6–8 — Lấy hàng

**Làm:** `warehouse` mở **Picking (PC)**, phiếu đã có sẵn. Mở cùng phiếu ở cửa sổ khác bằng `warehouse2`: báo đang có người giữ. Nhập 20, xem hệ thống tự chọn kiện của lô cũ nhất. Chốt. Mở lại ngân sách: *Reserved* giảm, *Used* tăng.

**Nói:** Kho trừ tồn và ghi event trong cùng transaction. Ngân sách ở service khác nên đổi sau khoảng một giây. Nếu tin bị gửi hai lần, Inbox chặn lần thứ hai.

## Phút 9–10 — Tắt một service

**Làm:** Dừng Warehouse. Dashboard hiện cảnh báo *Warehouse is not responding*. `gps` vẫn duyệt được phiếu khác. Bật lại Warehouse: phiếu tự hiện trong hàng chờ.

- Docker: `docker compose stop warehouse`, rồi `docker compose start warehouse`.
- Dev: đóng cửa sổ của Warehouse, rồi chạy lại bằng `dotnet run --no-build --no-launch-profile` trong thư mục service.

**Nói:** Đây là lý do dùng event thay vì gọi HTTP. Event nằm trong Outbox và queue tới khi bên nhận sẵn sàng.

## Phút 11–12 — Hủy là một câu hỏi

**Làm:** Hủy một phiếu GPS đã duyệt mà chưa ai lấy: trạng thái chuyển từ *Waiting for Warehouse* sang *Cancelled*. Nhận phiếu khác, nhập 1 cái, rồi hủy: kho từ chối kèm lý do.

**Nói:** Chỉ kho biết hàng đã bị động vào chưa. Kho khóa phiếu trước khi trả lời, nên hủy và lấy hàng cùng lúc thì chỉ một bên thắng.

## Phút 13–14 — Mua hàng

**Làm:** `pm` mở **Monthly Plan**, tạo kế hoạch, duyệt, bấm **Create Inbound Orders**. Bấm lần nữa: bị chặn. Mở hộp thư xem thư gửi nhà cung cấp kèm PDF tem QR (sau khi gửi một đơn).

**Nói:** Trần số đặt nằm trong chính câu `UPDATE`, nên hai người bấm cùng lúc cũng không đặt trùng.

## Phút 15 — Kiểm chứng

**Làm:** Mở **Audit Logs**: việc của nhiều service nằm chung một chỗ, đúng tên người làm. Với Docker, mở Jaeger xem một thao tác đi qua nhiều service.

**Nói:** Có 80 test tích hợp chạy bảy service thật, và thử tải trên Kubernetes trong lúc đang cập nhật phiên bản, xong thì đối chiếu sổ kho và sổ ngân sách.

## Câu hỏi hay gặp

| Hỏi | Trả lời ngắn |
|---|---|
| Sao không dùng transaction phân tán? | Một service chậm hay chết sẽ khóa cả các service kia. Outbox và Inbox cho kết quả đúng mà không phải chờ nhau |
| Dữ liệu trễ thì sao? | Khoảng một giây. Chỗ nào cần chắc chắn ngay, như ngân sách khi duyệt, thì để chung một service |
| Broker chết thì mất dữ liệu không? | Không. Event còn trong Outbox, có lại broker thì gửi tiếp |
| Sao không tách nhỏ hơn? | Tách thêm thì phải biến transaction thành event. Xem MS-02 và MS-03 trong [quyết định kỹ thuật](00_DECISIONS.md) |
| Bản này có luôn tốt hơn monolith không? | Không. Nó thêm vận hành và độ trễ. Đáng khi nhiều nhóm cùng phát triển, hoặc khi các phần cần mở rộng khác nhau |

Trả lời sâu hơn: [ghi chú phỏng vấn](interview/README.md).

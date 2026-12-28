# Kế hoạch dự án

## Nguyên tắc

1. Bản monolith không bị sửa; hai bản chạy độc lập.
2. Mỗi giai đoạn kết thúc bằng một hệ thống chạy được.
3. Giao diện giữ nguyên. Phần chưa chuyển trả 501 rõ ràng, không giả vờ hoạt động.
4. Xong một phần thì so kết quả với bản cũ trên cùng thao tác.
5. Điều kiện xong gồm cả lúc hỏng: tin lặp, tin đến sai thứ tự, service dừng giữa chừng.

## Các giai đoạn

| Giai đoạn | Nội dung | Kiểm bằng | Trạng thái |
|---|---|---|---|
| 0 | Khung chung: transaction, Outbox, Inbox, bảo mật, dựng schema | Test tin lặp, tin cũ, lỗi giữa chừng | Xong |
| 1 | Gateway, Identity, MasterData | Đổi quyền và khóa token có hiệu lực ở service khác | Xong |
| 2 | Requisition, Warehouse: xin, duyệt, giữ tiền, lấy hàng, hủy | Hủy và lấy hàng cùng lúc, chỉ một bên thắng | Xong |
| 3 | Procurement và nhận hàng | Hủy đơn và nhận hàng cùng lúc | Xong |
| 4 | Notification, Reporting, đối chiếu SAP | So 76 kết quả với bản cũ | Xong |
| 5 | IQC, cất hàng, kiểm kê, trả hàng, Excel danh mục | So 119 kết quả với bản cũ | Xong |
| 6 | Thử tải, chạy nhiều bản, Kubernetes | Cập nhật phiên bản trong lúc có tải, sổ khớp | Xong |
| 7 | Kịch bản nghiệp vụ, UAT, sửa lỗi tìm được | [Kịch bản test](KICH_BAN_TEST.md) | Xong; 4 case đạt một phần |

## Việc còn lại

| Ưu tiên | Việc | Chờ ai |
|---|---|---|
| 1 | Trả lời năm câu hỏi nghiệp vụ Q-01 tới Q-05 | Nghiệp vụ |
| 2 | Hạ tầng thật: dự phòng, sao lưu, HTTPS, cảnh báo | Hạ tầng |
| 3 | Công cụ chuyển dữ liệu từ bản cũ, có đối chiếu trước và sau | Phát triển |
| 4 | Diễn tập khôi phục và chuyển đổi | Vận hành |
| 5 | Job dọn `OutboxMessages`, `InboxMessages`, `AuditLogs` | Phát triển |
| 6 | Tài khoản SQL riêng cho từng service | Hạ tầng |
| 7 | Nút tạo phiếu IQC và phiếu trả hàng, nếu Q-03 trả lời là có | Phát triển |

## Rủi ro

| Rủi ro | Cách giảm |
|---|---|
| Message lỗi nằm im trong `.dlq`, số hai bên lệch | Cảnh báo khi `.dlq` có message; đối chiếu sổ mỗi ngày |
| Đổi event làm vỡ bên nhận | Chỉ thêm trường tùy chọn; cập nhật bên nhận trước |
| Đổi schema khi hai phiên bản chạy song song | Chỉ thêm; xóa ở lần phát hành sau |
| Khôi phục một database làm lệch với phần còn lại | Sao lưu cùng thời điểm; quy trình ở [vận hành, mục 4](OPERATIONS_AND_CUTOVER.md) |
| Người dùng tưởng hệ thống lỗi khi số cập nhật trễ | Màn hình tự chờ và báo trạng thái trung gian |

# Vận hành và kiểm thử

## Test microservice thế nào cho đáng tin?

Bộ test chạy **bảy service thật**, database thật, broker thật; chỉ SMTP là giả. Test từng service với phần còn lại giả lập sẽ bỏ lọt đúng thứ hay hỏng nhất: tin lặp, tin trễ, sai thứ tự.

Test chờ kết quả bằng cách hỏi lại tới khi đúng, không ngủ một khoảng cố định.

Cùng bộ test chạy với RabbitMQ và Redis Streams, để đường ít dùng không hỏng âm thầm.

## Biết chắc không làm sai so với bản cũ bằng cách nào?

Chạy cùng thao tác trên hai bản rồi so từng kết quả. Cách này tìm ra vài lỗi *của bản cũ*, ví dụ báo cáo ngân sách cộng hai lần, xuất trả hàng không trừ tồn. Mỗi chỗ khác đều phải giải thích được: cố ý sửa, hay làm sai.

## Test tự động đủ rồi, cần gì UAT?

73 test đều đạt mà UAT vẫn tìm ra 5 lỗi. Lỗi nặng nhất: bấm sinh phiếu nhập từ kế hoạch tháng hai lần thì đặt hàng gấp đôi. Test đã phủ đường sinh PO nhưng không phủ đường sinh phiếu nhập. Ba lỗi khác chỉ thấy trên màn hình.

## `/health` nên kiểm những gì?

Chỉ mất database mới trả 503. Broker hỏng mà cũng trả 503 thì Kubernetes rút hết pod, và một sự cố của broker thành sự cố toàn hệ thống, trong khi service vẫn nhận phiếu được.

`/health/live` tách riêng và không kiểm gì ngoài tiến trình: khởi động lại không cứu được database.

## Cập nhật không gián đoạn cần gì?

- Bản mới sẵn sàng rồi mới bỏ bản cũ.
- Bản cũ chờ vài giây cho mạng ngừng gửi request tới rồi mới tắt.
- Schema và event tương thích ngược, vì hai phiên bản chạy song song.

CI cập nhật hai service trong lúc có tải: 1 lỗi trên 22.515 request, sổ khớp.

## Còn thiếu gì trước khi chạy thật?

Dự phòng và sao lưu cho database, HTTPS, cảnh báo, diễn tập khôi phục, công cụ chuyển dữ liệu. Biết rõ chỗ thiếu tốt hơn là nói đã xong.

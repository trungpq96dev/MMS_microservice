# Nhất quán giữa hai service

## Xuất kho xong mà trừ ngân sách thất bại thì sao?

Thiết kế để nó không thể thất bại vì lý do nghiệp vụ:

- Tiền đã được giữ từ lúc Leader duyệt, nên không có chuyện "không đủ tiền".
- Requisition tự tính tiền từ số lượng và đơn giá trên phiếu gốc, nên số dùng cộng số hoàn luôn bằng số đã giữ.
- Kỳ ngân sách đã đóng vẫn cho quyết toán, vì hàng đã ra khỏi kho.

Còn lại là lỗi kỹ thuật như mất database; loại này thử lại là được.

## Đây có phải saga không?

Có, dạng *choreography*: mỗi service phản ứng với event, không có ai điều phối. Giữ tiền là bước đặt chỗ, xuất kho là bước chính, hoàn tiền là bước bù.

Không dùng bộ điều phối vì mỗi luồng chỉ có hai bên. Khi có từ bốn bên trở lên, hoặc cần xem một luồng đang ở bước nào, bộ điều phối đáng giá hơn.

## Hủy phiếu đã sang kho thì làm thế nào?

Cách sai: Requisition đổi sang `Cancelled` rồi báo kho. Trong lúc tin đang đi, thủ kho chốt xuất, và ta có một phiếu đã hủy mà hàng đã ra.

Cách làm ở đây: hủy là *câu hỏi*.

1. Requisition chuyển `CancelRequested`, tiền vẫn giữ.
2. Kho khóa dòng phiếu, xem đã có ai động vào chưa, rồi trả lời.
3. Requisition làm theo câu trả lời.

Người quyết định là người giữ sự thật. Thủ kho bấm cùng lúc thì phải chờ khóa, nên chỉ một bên thắng. Có test chạy cuộc đua này nhiều lần với độ trễ khác nhau.

## Người dùng thấy gì trong lúc chờ?

Trạng thái trung gian ghi rõ đang chờ ai, và màn hình tự cập nhật. UAT từng phát hiện màn hình tải lại quá sớm nên hiện số cũ: hệ thống đúng mà người dùng tưởng sai. Dữ liệu trễ là bài toán của cả giao diện, không chỉ của backend.

## Làm sao biết số hai bên có khớp?

Mỗi bên có sổ cái và một phép đối chiếu: ngân sách so số dư với bút toán, kho so số dư với lô và sổ. Công cụ thử tải chờ event chạy hết rồi kiểm cả hai; sai một dòng là báo lỗi.

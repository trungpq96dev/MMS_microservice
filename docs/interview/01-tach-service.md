# Khi nào nên tách service, tách ở đâu

## Bản monolith đang chạy tốt, tách làm gì?

Nói thẳng: với quy mô demo thì không cần. Tách có lợi khi nhiều nhóm cùng sửa một hệ thống, khi các phần cần mở rộng khác nhau, hoặc khi một phần hỏng không được kéo phần khác theo.

Cái giá là bảy database phải sao lưu, dữ liệu trễ một nhịp, và phải nghĩ về tin lặp, tin lạc.

## Chọn ranh giới thế nào?

Hỏi "hai việc này có phải xảy ra cùng lúc không?".

- **Giữ ngân sách và đổi trạng thái phiếu:** phải cùng lúc. Nếu tách, tiến trình chết giữa chừng để lại tiền bị giữ cho phiếu chưa duyệt. Nên hai thứ ở chung Requisition.
- **Đóng kỳ và ghi sổ kho:** phải cùng lúc. Nếu tách, một phiếu xuất lọt vào kỳ vừa đóng. Nên ở chung Warehouse.
- **Xuất kho và trừ ngân sách:** lệch một giây không hại gì, vì tiền đã được giữ từ trước. Nên tách được.

Cách sai thường gặp là tách theo màn hình hoặc theo bảng, rồi mỗi thao tác phải gọi ba service.

## Service cần dữ liệu của nhau thì sao?

Giữ bản sao, cập nhật bằng event. Warehouse có `MaterialReplicas` nên MasterData dừng thì kho vẫn lấy hàng được.

Phân biệt hai thứ:

- *Bản sao* chạy theo bản gốc: tên vật tư.
- *Bản chụp* đứng yên: đơn giá trên phiếu. Nếu đơn giá chạy theo danh mục thì phiếu đã duyệt 2 triệu có thể thành 3 triệu.

## Sao dashboard lại gọi HTTP?

Vì nó cần số lúc này và chịu được việc thiếu một phần. Mỗi service có 3 giây; quá thì hiện số cũ kèm cảnh báo. Quy tắc nào cũng có ngoại lệ, miễn là nói rõ vì sao.

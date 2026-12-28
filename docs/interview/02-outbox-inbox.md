# Outbox, Inbox và tin lặp

## Sao không lưu database xong rồi gửi thẳng lên RabbitMQ?

Đoạn này sai:

```csharp
await db.SaveAsync(issue);
await bus.PublishAsync(new GoodsIssued(...));
```

Tiến trình chết giữa hai dòng: hàng đã ra khỏi kho mà ngân sách không bao giờ biết. Đảo thứ tự thì ngân sách trừ tiền cho lần xuất không tồn tại. Database và broker không có transaction chung, nên sắp thế nào cũng hở.

**Outbox:** ghi event vào một bảng trong *cùng database, cùng transaction*. Cả hai cùng có hoặc cùng không. Một job đọc bảng đó và gửi đi.

Code chặn luôn cách dùng sai: `Outbox.EnqueueAsync` ném lỗi nếu không có transaction.

## Job gửi xong rồi chết trước khi đánh dấu thì sao?

Event được gửi lại, tức là bên nhận thấy hai lần. Đây là *giao ít nhất một lần*. Không có cách nào giao đúng một lần qua mạng; chỉ có thể làm cho lần thứ hai không tác dụng.

**Inbox:** bên nhận chèn mã message vào `InboxMessages` trong cùng transaction với việc xử lý. Trùng mã thì dừng. Mã và kết quả cùng commit nên không có khe hở.

## Tin đến sai thứ tự thì sao?

RabbitMQ không giữ thứ tự khi có nhiều bên nhận hoặc khi giao lại. Có bốn cách, chọn theo loại tin:

| Loại tin | Cách |
|---|---|
| Dữ liệu danh mục | Số thứ tự; bỏ qua số nhỏ hơn bản đang giữ |
| Kết quả nhận hàng | Gửi số lũy kế: "tổng đã nhận 12", không phải "thêm 7" |
| Hủy đến trước mở | Ghi nhớ mã đã hủy; chứng từ đến sau không mở |
| Chứng từ có vật tư chưa biết | Ném lỗi để giao lại sau |

## Tin nào cũng lỗi mãi thì sao?

Quá 10 lần thì sang `.dlq` để không chặn tin khác. Phải có người xem, vì mỗi tin trong đó là một chỗ hai service đang lệch nhau.

## Chỗ chỉ ra trong code

`Messaging/Outbox.cs`, `Messaging/Inbox.cs`, `Messaging/ReplicaHandler.cs`. Test: `Message_gui_lap_dong_thoi_chi_duoc_xu_ly_mot_lan`, `Event_cu_den_muon_khong_de_len_du_lieu_moi`.

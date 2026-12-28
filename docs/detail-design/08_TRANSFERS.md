# 08 — Chuyển kho

Bản microservice **không có** chuyển kho. Bản cũ đã gỡ chức năng này trước khi tách service (script `76`), nên không có gì để chuyển sang.

Dấu vết còn lại trong code, không ảnh hưởng hoạt động:

- Các mã lỗi `TRANSFER_*` trong `ErrorCodes.cs`.
- Loại giao dịch `TransferOut`, `TransferIn` và trạng thái kiện `InTransit`.
- Hai loại email `TransferDispatched`, `TransferCompleted`.

Nếu cần làm lại, chuyển kho nằm trọn trong Warehouse vì cả hai kho dùng chung database, không cần event.

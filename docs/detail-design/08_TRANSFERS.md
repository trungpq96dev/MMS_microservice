# 08 — Chuyển kho

Bản microservice **không có** chuyển kho. Bản cũ đã gỡ chức năng này trước khi tách service (script `76`), nên không có gì để chuyển sang.

Code C# không còn phần nào của chuyển kho. Database Warehouse còn vài thứ không ai dùng tới: cột `InTransitQuantity`, `StockTransferId` và thủ tục `usp_Inventory_AddInTransit`.

Nếu cần làm lại, chuyển kho nằm trọn trong Warehouse vì cả hai kho dùng chung database, không cần event.

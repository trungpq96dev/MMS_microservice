# Vận hành và chuyển đổi

Dành cho người trực hệ thống. Dựng lần đầu: [kế hoạch triển khai](DEPLOY_PLAN.md).

> Bản triển khai mẫu chưa đủ để chạy thật: SQL Server, Redis và RabbitMQ chỉ có một bản, chưa có HTTPS và cảnh báo. Xử lý xong [danh sách ở mục 7](#7-trước-khi-chạy-thật) rồi mới mở cho người dùng.

## 1. Kiểm tra nhanh

| Xem gì | Ở đâu | Bình thường |
|---|---|---|
| Từng service | `GET /health` ở cổng của service | `status: ok` |
| Broker hoặc Redis hỏng | Cùng chỗ | `degraded`, vẫn HTTP 200 |
| Mất database | Cùng chỗ | `unhealthy`, HTTP 503 |
| Pod | `kubectl -n mms get pods` | Mọi pod `Ready` |

Gateway trả `ok` kể cả khi service phía sau chết, nên phải kiểm từng service.

## 2. Theo dõi hằng ngày

Chạy trên từng database `MMS_*`.

**Event gửi chưa đi:**

```sql
SELECT COUNT(*) AS Waiting, MIN(OccurredAt) AS Oldest, MAX(AttemptCount) AS Attempts
FROM dbo.OutboxMessages WHERE PublishedAt IS NULL;
```

Nên bằng 0, hoặc chỉ vài dòng vừa tạo. Dòng cũ hơn một phút là có vấn đề; đọc cột `LastError`.

**Queue lỗi:** trong trang quản trị RabbitMQ, các queue `mms.<service>.dlq` phải rỗng.

**Email hỏng** (`MMS_Notification`):

```sql
SELECT Status, COUNT(*) FROM dbo.EmailNotifications GROUP BY Status;
```

`Dead` là thư hết lượt thử; gửi lại ở **System → Email Queue**.

**Sổ sách:**

- Ngân sách: **Department Budgets** hiện *Balances Match Ledger*.
- Tồn kho: `GET /api/inventory/reconciliation`, hoặc chạy trên `MMS_Warehouse`:

```sql
SELECT b.MaterialId, b.WarehouseId, b.OnHandQuantity, l.Lots, g.Ledger
FROM dbo.InventoryBalances b
OUTER APPLY (SELECT ISNULL(SUM(OnHandQuantity), 0) AS Lots FROM dbo.InventoryLots
             WHERE MaterialId = b.MaterialId AND WarehouseId = b.WarehouseId) l
OUTER APPLY (SELECT ISNULL(SUM(QuantityIn - QuantityOut), 0) AS Ledger FROM dbo.InventoryLedger
             WHERE MaterialId = b.MaterialId AND WarehouseId = b.WarehouseId) g
WHERE b.OnHandQuantity <> l.Lots OR b.OnHandQuantity <> g.Ledger;
```

Không có dòng nào là đúng.

## 3. Cập nhật phiên bản

1. Sao lưu cả bảy database.
2. Xem script mới trong `Database/`. Bản cũ và bản mới chạy song song trong lúc cập nhật, nên chỉ được *thêm* bảng, cột cho phép trống, hoặc thủ tục tương thích. Xóa cột thì để lần phát hành sau.
3. Event cũng vậy: chỉ thêm trường tùy chọn. Cập nhật **bên nhận trước, bên gửi sau**.
4. Triển khai:
   - Docker: `docker compose up -d --build`. Có gián đoạn ngắn.
   - Kubernetes: đổi thẻ ảnh trong overlay rồi `kubectl apply -k`. Service có hai bản trở lên thì không gián đoạn; thử tải trong lúc cập nhật ghi nhận 1 lỗi trên 22.515 request.
5. Kiểm theo mục 1 và 2.

**Quay lui:** chạy lại ảnh cũ. Chỉ quay lui được bằng cách này khi script của bản mới tương thích ngược. Không thì phải khôi phục database (mục 4).

## 4. Sao lưu và khôi phục

Hệ thống có bảy database. Phải sao lưu đủ bảy, và nên cùng thời điểm.

| Loại | Đề nghị |
|---|---|
| Toàn bộ | Mỗi ngày, giữ 30 ngày, có bản để nơi khác |
| Nhật ký giao dịch | 15 phút một lần, database ở chế độ `FULL` |

Mục tiêu đề nghị: mất tối đa 15 phút dữ liệu. *Chưa có script sao lưu trong repo và chưa ai diễn tập khôi phục.*

```sql
DECLARE @db SYSNAME, @sql NVARCHAR(MAX);
DECLARE c CURSOR FOR SELECT name FROM sys.databases
    WHERE name IN (N'MMS_Identity', N'MMS_MasterData', N'MMS_Requisition', N'MMS_Warehouse',
                   N'MMS_Procurement', N'MMS_Notification', N'MMS_Reporting');
OPEN c; FETCH NEXT FROM c INTO @db;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'BACKUP DATABASE [' + @db + N'] TO DISK = N''/var/opt/mssql/backup/' + @db + N'_'
             + FORMAT(SYSUTCDATETIME(), 'yyyyMMdd_HHmm') + N'.bak'' WITH CHECKSUM, COMPRESSION;';
    EXEC sp_executesql @sql;
    FETCH NEXT FROM c INTO @db;
END
CLOSE c; DEALLOCATE c;
```

Bản Express không hỗ trợ nén; bỏ `COMPRESSION`. Tạo thư mục sao lưu trước, và chép file ra khỏi máy chủ database.

### Khôi phục

**Cả bảy database về cùng thời điểm:** dừng mọi service, khôi phục, khởi động lại. Queue có thể còn message mới hơn dữ liệu vừa khôi phục, nên xóa sạch queue trước khi bật. Event chưa gửi vẫn nằm trong Outbox và tự đi. Event đã gửi mà bên nhận chưa kịp xử lý thì phát lại như dưới đây.

**Chỉ một service, ví dụ Requisition, về lúc 10:00:** service đó mất mọi event nhận sau 10:00, còn các service khác thì không. Phát lại event từ các bên gửi:

```sql
-- Chạy ở từng database gửi event cho service vừa khôi phục
UPDATE dbo.OutboxMessages SET PublishedAt = NULL, NextAttemptAt = NULL
WHERE OccurredAt >= '2026-12-28T09:55:00' AND PublishedAt IS NOT NULL;
```

Các service khác nhận lại sẽ bỏ qua nhờ Inbox. Event mà chính service vừa khôi phục đã gửi sau 10:00 thì các bên kia đã xử lý rồi; phần này phải đối chiếu tay. Vì vậy khôi phục cả bảy vẫn an toàn hơn.

## 5. Xử lý sự cố

### Một service dừng

Bảng ảnh hưởng: [kiến trúc, mục 10](architecture/SYSTEM_ARCHITECTURE.md). Khởi động lại là đủ; việc dồn lại tự chạy.

### Event không đi

1. `LastError` trong `OutboxMessages` nói gì? Thường là không nối được broker.
2. Broker chạy lại thì event tự đi trong vòng một phút. Không cần làm gì thêm.

### Có message trong `.dlq`

Message đã lỗi 10 lần. Log của service nhận ghi nguyên nhân (`Xử lý ... lỗi; giao lại`).

1. Sửa nguyên nhân trước: dữ liệu thiếu, hoặc lỗi code thì triển khai bản sửa.
2. Đưa message về queue gốc: trong trang quản trị RabbitMQ, mở queue `.dlq`, dùng **Move messages** (cần bật plugin `rabbitmq_shovel` và `rabbitmq_shovel_management`).
3. Xử lý lại message không gây ghi trùng, nhờ Inbox.

Đừng xóa message trong `.dlq` khi chưa biết nó là gì: đó có thể là một lần xuất kho chưa trừ ngân sách.

### Phiếu kẹt ở `CancelRequested`

Kho chưa trả lời. Xem Warehouse có chạy không, rồi xem Outbox của Requisition, `mms.warehouse.dlq`, Outbox của Warehouse, `mms.requisition.dlq` theo đúng thứ tự đó.

### Bản sao bị lệch hoặc thiếu

Phát lại toàn bộ dữ liệu gốc: đặt `MMS_Messaging__RepublishSnapshots=true` cho service gốc (Identity hoặc MasterData), khởi động lại, rồi **bỏ biến này đi**.

### Tồn hoặc ngân sách lệch

Sổ cái là căn cứ. Đừng sửa thẳng số dư: tìm giao dịch gây lệch trong Audit Logs trước. Tồn thì chỉnh bằng kiểm kê; ngân sách thì chỉnh bằng điều chỉnh có lý do.

## 6. Việc định kỳ

- **Dọn bảng phình to:** `OutboxMessages`, `InboxMessages` và `AuditLogs` chưa có job dọn. Lên lịch xóa Outbox đã gửi và Inbox cũ hơn 30 ngày. Giữ Inbox lâu hơn khoảng thời gian bạn có thể phát lại event.
- **Đổi khóa ký token:** thay khóa của Identity rồi khởi động lại mọi service. Mọi người phải đăng nhập lại. Hệ thống chưa hỗ trợ hai khóa cùng lúc.
- **Đổi mật khẩu** SQL, RabbitMQ: cập nhật secret rồi khởi động lại lần lượt.

## 7. Trước khi chạy thật

- [ ] SQL Server có dự phòng và sao lưu tự động; đã diễn tập khôi phục.
- [ ] RabbitMQ ba nút (quorum queue cần đa số), Redis có dự phòng.
- [ ] HTTPS ở cửa vào.
- [ ] Mỗi service một tài khoản SQL, chỉ có quyền trên database của mình; không dùng `sa`.
- [ ] `MMS_DemoUsers__Enabled` tắt; đổi mật khẩu Admin.
- [ ] `MAIL_*` trỏ tới máy chủ thư thật, `APP_BASE_URL` là địa chỉ thật.
- [ ] Gom log về một nơi; cảnh báo khi Outbox có dòng cũ hơn 5 phút, khi `.dlq` có message, khi `/health` khác `ok`.
- [ ] Thử tải trên hạ tầng thật.
- [ ] Trả lời các câu hỏi còn mở trong [quyết định kỹ thuật](00_DECISIONS.md#còn-chờ-nghiệp-vụ-trả-lời).

## 8. Chuyển từ bản monolith

*Chưa có công cụ chuyển dữ liệu. Đây là trình tự đề nghị, chưa chạy thử.*

1. **Chọn điểm cắt** cuối kỳ kế toán, khi ít chứng từ dở dang nhất.
2. **Trước ngày cắt:** hoàn tất hoặc hủy phiếu đang lấy hàng, đơn đang nhận dở. Chuyển danh mục và người dùng bằng Excel; mật khẩu phải đặt lại.
3. **Ngày cắt:** khóa bản cũ, sao lưu, kiểm kê. Nạp tồn đầu kỳ (lô, kiện, số dư, một bút toán mở sổ cho mỗi lô) và số dư ngân sách.
4. **Đối chiếu** tổng tồn, giá trị tồn và ngân sách với bản cũ. Kế toán và trưởng kho ký.
5. **Chạy thử một vòng:** phiếu xuất, nhận hàng, kiểm sổ. Đạt thì mở cho người dùng.
6. **Giữ bản cũ ở chế độ chỉ đọc** để tra lịch sử.

**Quay lui:** chỉ quay lại bản cũ được khi chưa có giao dịch thật ở bản mới. Sau đó phải nhập tay phần đã phát sinh. Chốt trước giờ quyết định cuối cùng và ai quyết định.

### Hai tuần đầu

| Thời gian | Việc |
|---|---|
| Tuần 1 | Có người trực tại kho mỗi ca. Kiểm mục 2 hai lần mỗi ngày |
| Tuần 2 | Hỗ trợ từ xa. Kiểm mục 2 mỗi ngày. Kiểm kê mẫu một khu |
| Kết thúc | Tổng kết lỗi, bàn giao cho nhóm vận hành |

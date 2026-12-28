# Đồng thời và deadlock

## Hai người cùng nhận một phiếu thì chặn ở đâu?

Ở database: chỉ mục duy nhất trên `PickingSessions` với điều kiện `ReleasedAt IS NULL`. Kiểm bằng `if` trong C# thì hai người cùng đọc thấy "chưa ai nhận" rồi cùng ghi.

## Trừ tồn thế nào để không âm?

Đưa điều kiện vào chính câu lệnh:

```sql
UPDATE dbo.InventoryLots
SET OnHandQuantity -= @qty
WHERE Id = @id AND OnHandQuantity >= @qty;
```

Không dòng nào đổi nghĩa là người khác vừa lấy mất. Trần kế hoạch tháng cũng làm như vậy, nên hai người bấm sinh đơn cùng lúc chỉ một người được.

## Thử tải tìm ra gì?

**Deadlock khi chốt hai phiếu cùng lúc.** Một transaction khóa lô rồi tới kiện, transaction kia khóa kiện rồi tới lô. Sửa bằng hai lớp:

1. Mọi đường khóa kiện trước, khóa lô sau.
2. Transaction bị chọn làm nạn nhân thì tự chạy lại tối đa 3 lần.

Lớp thứ hai có một bẫy: đoạn code trong transaction có thể chạy hai lần, nên không được cộng vào biến nằm ngoài. Quy tắc này ghi trong README và quyết định MS-15.

**Tìm phiếu xuất chậm.** Câu truy vấn nối mọi bảng rồi mới phân trang. Đổi thành lấy trang trước, nối sau.

**Bản nhớ quyền không bao giờ hết hạn** khi chạy nhiều bản: bản khác đổi quyền mà bản này không biết. Đặt hạn 10 giây.

Cả ba đều không lộ khi chỉ một người dùng thử.

## Chạy nhiều bản thì cái gì phải để ý?

| Thứ | Cách xử lý |
|---|---|
| Gửi event | Mỗi bản lấy dòng khác nhau nhờ `READPAST` |
| Gửi email, thu hồi phiên | Khóa Redis, chỉ một bản chạy |
| Dựng schema lúc khởi động | Khóa ở SQL Server |
| Màn hình trực tiếp | Redis chuyển tín hiệu giữa các bản |

## Khóa Redis có gì khó?

Lệnh lấy khóa bị quá giờ không có nghĩa là không lấy được: Redis có thể đã ghi khóa mà câu trả lời lạc mất. Khi đó khóa kẹt tới lúc hết hạn và không ai gửi thư. Sửa bằng cách luôn nhả theo mã của chính mình, kể cả khi tưởng là không lấy được. Lỗi này hiện ra dưới dạng test chập chờn trên CI.

# 10 — Mất mạng và quét lặp

Không có hàng đợi offline. Bản cũ đã gỡ từ script `64`, và bản microservice giữ quyết định đó: quét kho cần máy chủ kiểm thứ tự lô, quyền giữ phiếu và trạng thái kiện ngay lúc quét.

## Điều gì xảy ra khi mạng chập chờn

| Tình huống | Hệ thống làm gì |
|---|---|
| Máy quét mất mạng | Báo lỗi ngay, nhãn trạng thái đổi sang Offline; không âm thầm xếp hàng |
| Gửi lại cùng một lần quét | `ScanId` trùng nên trả lại kết quả cũ, không tính hai lần |
| Mất kênh trực tiếp | Nhãn `Live` thành `Polling`, màn hình tự hỏi lại |
| Service kho dừng | Gateway trả 502, giao diện báo không kết nối được máy chủ |

`ScanId` là GUID sinh một lần lúc quét. Chỉ mục duy nhất trên `PickingScans`, `ReceivingScans` và cột tương ứng của `PutAwayTasks`, `StocktakeLines` giữ cho nó không trùng.

## Mất kết nối giữa các service

Đây là loại "mất mạng" bản cũ không có. Bên gửi ghi event vào Outbox cùng transaction, nên broker hay bên nhận dừng thì event vẫn nằm chờ và tự đi khi có lại. Chi tiết: [kiến trúc, mục 4](../architecture/SYSTEM_ARCHITECTURE.md).

## PWA

Bản production có service worker chỉ lưu vỏ giao diện. Mọi lời gọi API gắn `ngsw-bypass` nên luôn đi thẳng tới máy chủ.

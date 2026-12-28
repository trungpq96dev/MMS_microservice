# NN — Tên module

| Mục | Nội dung |
|---|---|
| Service | `src/Services/<Tên>/MMS.<Tên>.Api`, cổng dev |
| Màn hình | `frontend/mms-web/src/app/features/...` |
| Test | Lớp test và mã case |

## 1. Phạm vi

Một đoạn: module giải quyết việc gì, ai làm chủ dữ liệu.

## 2. Trạng thái

Bảng hoặc sơ đồ Mermaid. Dùng đúng chuỗi lưu trong database.

## 3. Quy tắc nghiệp vụ

Viết tay. Nói quy tắc và lý do, không chép lại code.

## 4. API

Đặt cặp đánh dấu rồi chạy script (thay `<` và `>` bằng ký tự thật của chú thích HTML):

    AUTO:BEGIN api <Service> <Controller> ...
    AUTO:END api <Service> <Controller> ...

## 5. Mô hình dữ liệu

    AUTO:BEGIN tables <Service> <Bảng> ...
    AUTO:END tables <Service> <Bảng> ...

## 6. Phụ thuộc và điểm cần biết

Nghe event nào, phát event nào, chỗ nào còn thiếu.

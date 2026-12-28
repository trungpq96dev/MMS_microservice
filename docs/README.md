# Tài liệu

## Bạn cần gì?

| Bạn là | Đọc |
|---|---|
| Người dùng | [Hướng dẫn sử dụng](HUONG_DAN_SU_DUNG.md) |
| Người mới vào dự án | [Tổng hợp](PROJECT_SUMMARY.md), rồi [kiến trúc](architecture/SYSTEM_ARCHITECTURE.md) |
| Lập trình viên | [Thiết kế chi tiết](detail-design/README.md), [quyết định kỹ thuật](00_DECISIONS.md) |
| Người triển khai | [Kế hoạch triển khai](DEPLOY_PLAN.md) |
| Người trực hệ thống | [Vận hành và chuyển đổi](OPERATIONS_AND_CUTOVER.md) |
| Người kiểm thử | [Kịch bản test](KICH_BAN_TEST.md), [yêu cầu nghiệp vụ](REQUIREMENTS.md) |
| Người trình bày | [Kịch bản demo](DEMO_SCRIPT.md), [ghi chú phỏng vấn](interview/README.md) |
| Người quản lý | [Kế hoạch dự án](PROJECT_PLAN.md) |

## Giữ tài liệu khớp với code

Đổi API, bảng, quyền, event hay màn hình thì chạy từ gốc repo:

```powershell
python -X utf8 scripts/gen-detail-design.py
```

Đổi quy tắc nghiệp vụ thì sửa tay phần *Quy tắc nghiệp vụ* của module và case tương ứng trong kịch bản test.

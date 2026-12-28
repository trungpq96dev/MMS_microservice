# Thiết kế chi tiết

| File | Nội dung | Service |
|---|---|---|
| [00](00_OVERVIEW_AND_CONVENTIONS.md) | Quy ước chung, danh sách event, mã lỗi, quyền, màn hình | Tất cả |
| [01](01_AUTH_RBAC.md) | Đăng nhập, người dùng, vai trò, quyền | Identity |
| [02](02_MASTER_DATA.md) | Danh mục, nhập xuất Excel | MasterData, Identity |
| [03](03_BUDGET.md) | Ngân sách | Requisition |
| [04](04_ISSUE_REQUESTS.md) | Yêu cầu xuất, ma trận duyệt | Requisition |
| [05](05_PICKING.md) | Lấy hàng, xuất kho | Warehouse |
| [06](06_PURCHASING.md) | PR, kế hoạch tháng, PO | Procurement |
| [07](07_INBOUND_RECEIVING.md) | Phiếu nhập, nhận hàng | Procurement, Warehouse |
| [08](08_TRANSFERS.md) | Chuyển kho: không có | — |
| [09](09_INVENTORY.md) | Tồn kho, sổ cái | Warehouse |
| [10](10_OFFLINE_SYNC.md) | Mất mạng, quét lặp | Tất cả |
| [11](11_SAP_FISCAL.md) | Đối chiếu SAP, kỳ kế toán | Warehouse |
| [12](12_EMAIL_OUTBOX.md) | Email | Notification |
| [13](13_AUDIT_DASHBOARD.md) | Audit, dashboard | Reporting |
| [14](14_WMS_IQC_PUTAWAY_RTV_STOCKTAKE.md) | IQC, cất hàng, trả NCC, kiểm kê | Warehouse |

## Phần nào viết tay, phần nào trích từ code

Danh sách API, bảng, mã lỗi, event, quyền và màn hình được trích thẳng từ code. Phần này nằm giữa hai dòng đánh dấu `AUTO`; đừng sửa tay. Đổi code xong thì chạy lại từ gốc repo:

```powershell
python -X utf8 scripts/gen-detail-design.py
```

Muốn biết tài liệu có cũ so với code không, thêm `--check`.

Giới hạn của phần trích: mã lỗi được lần theo lời gọi hàm trong service, nên có thể liệt kê dư vài mã mà đường đi thực tế không chạm tới. Lỗi do thủ tục SQL ném ra được liệt kê riêng ở file 14.

Thêm module thì chép [_TEMPLATE.md](_TEMPLATE.md).

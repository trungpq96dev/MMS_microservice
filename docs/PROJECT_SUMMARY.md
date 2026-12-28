# Tổng hợp dự án

MMS Microservices là bản tách service của MMS GPS Demo, một hệ thống quản lý vật tư nhà máy. Bản monolith vẫn giữ nguyên và chạy độc lập.

## Con số chính

| | |
|---|---|
| Service nghiệp vụ | 7, cộng 1 gateway |
| Database | 7 |
| Màn hình | 6 nhóm menu, chung với bản cũ |
| Test tích hợp | 76 |
| Case UAT | 24 |

Danh sách API, bảng, event và quyền được trích từ code: [00_OVERVIEW](detail-design/00_OVERVIEW_AND_CONVENTIONS.md).

## Công nghệ

| Lớp | Dùng |
|---|---|
| Backend | .NET 10, ASP.NET Core, Dapper, thủ tục SQL, FluentValidation, Serilog |
| Gateway | YARP |
| Dữ liệu | SQL Server, Redis |
| Truyền tin | RabbitMQ; Redis Streams cho máy dev |
| Giao diện | Angular 21, Angular Material, SignalR, PWA |
| Theo dõi | OpenTelemetry, Jaeger |
| Triển khai | Docker Compose, Kubernetes (kustomize) |

## Bảy service

| Service | Làm chủ | Thiết kế chi tiết |
|---|---|---|
| Identity | Người dùng, vai trò, quyền, token | [01](detail-design/01_AUTH_RBAC.md) |
| MasterData | Danh mục | [02](detail-design/02_MASTER_DATA.md) |
| Requisition | Yêu cầu xuất, ngân sách | [03](detail-design/03_BUDGET.md), [04](detail-design/04_ISSUE_REQUESTS.md) |
| Warehouse | Tồn, lấy hàng, nhận hàng, nghiệp vụ kho, SAP | [05](detail-design/05_PICKING.md), [07](detail-design/07_INBOUND_RECEIVING.md), [09](detail-design/09_INVENTORY.md), [11](detail-design/11_SAP_FISCAL.md), [14](detail-design/14_WMS_IQC_PUTAWAY_RTV_STOCKTAKE.md) |
| Procurement | Mua hàng, phiếu nhập | [06](detail-design/06_PURCHASING.md), [07](detail-design/07_INBOUND_RECEIVING.md) |
| Notification | Email | [12](detail-design/12_EMAIL_OUTBOX.md) |
| Reporting | Audit, dashboard | [13](detail-design/13_AUDIT_DASHBOARD.md) |

## Kết quả kiểm chứng

- **So với bản cũ:** cùng thao tác trên hai bản cho cùng kết quả, trừ những chỗ bản mới cố ý sửa ([danh sách](00_DECISIONS.md#khác-bản-monolith)).
- **UAT ngày 28/12/2026:** 24 case, tìm ra 5 lỗi, đã sửa cả 5. Còn 4 case đạt một phần. Chi tiết: [kịch bản test](KICH_BAN_TEST.md).
- **Tải trên Kubernetes trong lúc cập nhật phiên bản** (4 người đọc, 2 luồng xuất kho): 22.515 request, 1 lỗi, sổ khớp.
- **Tắt hẳn một bản Warehouse và một bản Requisition trong lúc có tải:** 0,53% request lỗi, sổ khớp, không thư nào gửi trùng.

Thử tải dùng máy phát triển và máy CI, nên chỉ cho biết hệ thống đúng khi có tranh chấp, không cho biết sức chịu tải thật.

## Trạng thái

Chức năng đã đủ so với bản cũ. **Chưa sẵn sàng chạy thật**: thiếu hạ tầng có dự phòng, sao lưu, HTTPS, cảnh báo và công cụ chuyển dữ liệu. Xem [vận hành, mục 7](OPERATIONS_AND_CUTOVER.md#7-trước-khi-chạy-thật).

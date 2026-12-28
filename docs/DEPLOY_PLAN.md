# Kế hoạch triển khai

Ba cách chạy. Hai cách đầu cho phát triển và demo; cách thứ ba là nền cho môi trường thật.

| Cách | Cần gì | Dùng khi |
|---|---|---|
| Dev | .NET SDK 10, Node 22, SQL Server Express, Redis | Viết code |
| Docker Compose | Docker; ước chừng 6 GB RAM trống | Demo, thử trọn hệ thống trên một máy |
| Kubernetes | Cụm có sẵn, registry ảnh | Chạy nhiều bản, cập nhật không gián đoạn |

## Rào chắn

- Không đưa `.env`, `secrets/` hay khóa `.pem` lên Git. `.gitignore` đã chặn; kiểm lại bằng `git status` trước khi đẩy.
- Chỉ mở cổng web ra ngoài. Database, RabbitMQ, Jaeger và Mailpit chỉ nghe ở `127.0.0.1`.
- **Không chạy `docker compose down -v` khi chưa sao lưu**: lệnh này xóa cả bảy database.

## A. Máy dev

```powershell
.\scripts\start-dev.ps1
```

Script build, mở tám cửa sổ service và một cửa sổ Angular. Database tự tạo ở lần đầu. Có `smtp4dev` thì mở luôn hộp thư thử.

**Kiểm:** http://localhost:4200 đăng nhập được; `http://localhost:5104/health` trả `ok`.

## B. Docker Compose

**1. Kiểm máy**

```powershell
docker info --format "{{.OSType}} CPU={{.NCPU}} RAM={{.MemTotal}}"
```

Cổng 8080 phải trống, hoặc đặt `WEB_PORT` khác trong `.env`.

**2. Tạo cấu hình**

```powershell
Copy-Item .env.example .env
```

| Biến | Yêu cầu |
|---|---|
| `MSSQL_SA_PASSWORD` | Từ 16 ký tự, đủ hoa, thường, số, ký tự đặc biệt; tránh `$` và `;` |
| `RABBITMQ_PASSWORD` | Ngẫu nhiên, từ 16 ký tự |
| `DEMO_PASSWORD` | Mật khẩu của tài khoản mẫu |
| `WEB_PORT` | Mặc định 8080 |
| `MAIL_*`, `APP_BASE_URL` | Chỉ đặt khi gửi thư thật |

**3. Tạo khóa ký token**

```powershell
.\scripts\new-jwt-key.ps1
```

**4. Chạy**

```powershell
docker compose up -d --build
```

Lần đầu mất vài phút để tải ảnh và dựng schema.

**5. Kiểm**

```powershell
docker compose ps
```

Mọi service phải `healthy`. Rồi mở:

| Địa chỉ | Là gì |
|---|---|
| http://localhost:8080 | Giao diện |
| http://localhost:8025 | Hộp thư thử |
| http://localhost:15673 | RabbitMQ |
| http://localhost:16686 | Jaeger |

**Muốn cho người ngoài mạng xem:** đặt một reverse proxy hoặc tunnel có HTTPS trước cổng web, đặt `APP_BASE_URL` theo địa chỉ đó, và đổi `DEMO_PASSWORD` thành mật khẩu mạnh. Tài khoản mẫu có cả `admin`, nên chỉ mở trong thời gian demo.

## C. Kubernetes

`deploy/k8s/base` có chín Deployment (bảy service, gateway, web), không có hạ tầng. `overlays/demo` thêm SQL Server, Redis, RabbitMQ một bản và tài khoản mẫu; **chỉ để thử**.

**Thử trên cụm cục bộ:** các lệnh nằm ở [README, mục Kubernetes](../README.md). CI chạy đúng cách này trên `kind` mỗi lần đẩy code.

**Môi trường thật:** tạo overlay riêng.

1. Đẩy chín ảnh lên registry, gắn thẻ theo mã commit, không dùng `latest`.
2. Trong overlay, ghi đè `mms-config`: `SQL_HOST`, `SQL_USER`, địa chỉ Redis và RabbitMQ trỏ tới dịch vụ có dự phòng.
3. Tạo secret `mms-secrets` từ kho bí mật của bạn: `sql-password`, `rabbitmq-password`, `jwt-key.pem`. Không cần `demo-password`.
4. Thêm Ingress có TLS trỏ tới service `web`.
5. Đặt `OTEL_EXPORTER_OTLP_ENDPOINT` nếu có nơi nhận trace.
6. Xem trước bằng `kubectl diff -k`, rồi `kubectl apply -k`.
7. Kiểm theo [vận hành, mục 1 và 2](OPERATIONS_AND_CUTOVER.md).

| Thứ | Giá trị đang đặt |
|---|---|
| Số bản | Gateway, Identity, Requisition, Warehouse: 2. Còn lại: 1 |
| Cập nhật | Thêm bản mới rồi mới bỏ bản cũ (`maxUnavailable: 0`) |
| Sẵn sàng | `/health`: mất database thì ngừng nhận request, không khởi động lại |
| Còn sống | `/health/live` |
| Dừng | Chờ 8 giây cho Service ngừng gửi request, tối đa 40 giây |
| Bộ nhớ | Yêu cầu 192 MB, trần 640 MB mỗi service |

Service chỉ có một bản vẫn cập nhật được không gián đoạn, nhưng node hỏng thì ngừng tới khi pod lên chỗ khác. Tăng số bản nếu cần.

## Cấu hình hay dùng

Mọi khóa trong `appsettings.json` ghi đè được bằng biến môi trường: thêm tiền tố `MMS_`, thay `:` bằng `__`.

| Biến | Mặc định | Ý nghĩa |
|---|---|---|
| `MMS_Database__ConnectionString` | — | Bắt buộc |
| `MMS_Database__RunMigrationsOnStartup` | `true` | Tự dựng schema |
| `MMS_Messaging__Transport` | `RabbitMq` | Hoặc `RedisStreams` |
| `MMS_Messaging__MaxDeliveries` | `10` | Quá số này thì sang `.dlq` |
| `MMS_Messaging__RepublishSnapshots` | `false` | Phát lại dữ liệu gốc lúc khởi động |
| `MMS_Redis__Enabled` | `false` | Bắt buộc bật khi chạy nhiều bản |
| `MMS_Jwt__PrivateKeyPath` | — | Chỉ Identity; bắt buộc ngoài môi trường dev |
| `MMS_Jwt__MetadataAddress` | — | Các service còn lại: địa chỉ khóa công khai của Identity |
| `MMS_Mail__Enabled` | `false` | Bật gửi thư |
| `MMS_RateLimit__LoginPerMinute` | `20` | Gateway |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | — | Nơi nhận trace |

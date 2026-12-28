# Yêu cầu nghiệp vụ

Tổng hợp yêu cầu mà bản microservice phải đáp ứng, kèm nơi thực hiện và case kiểm chứng. Yêu cầu gốc được viết cho bản monolith; mục nào đổi so với gốc đều ghi rõ.

**Trạng thái:** ✅ có và đã kiểm · 🟡 có nhưng còn thiếu · ⛔ không làm.

## 1. Mục tiêu

Một hệ thống vật tư nhà máy có luồng thật từ xin hàng tới sổ kế toán, chạy được khi một phần đang dừng, và số liệu luôn đối chiếu được.

**Trong phạm vi:** một nhà máy, nhiều kho, khoảng mười vai trò; SAP mô phỏng bằng file; email qua SMTP; giao diện web cho máy tính, tablet và máy quét.

**Ngoài phạm vi:** nối trực tiếp SAP, ứng dụng di động riêng, nhiều công ty, làm việc khi mất mạng.

## 2. Danh mục và phân quyền

| Mã | Yêu cầu | Trạng thái | Kiểm bằng |
|---|---|---|---|
| R-01 | Quản lý vật tư, nhóm, đơn vị, nhà cung cấp, kho, bin, phòng ban, lý do thiếu | ✅ | MD-01, UAT-20 |
| R-02 | Vật tư có cờ: tính ngân sách, bắt buộc đóng kiện, quy cách, FIFO/FEFO, loại định tuyến | ✅ | PICK-03 |
| R-03 | Nhập, xuất Excel tám danh mục | ✅ | MD-02 |
| R-04 | Quyền theo menu và nút, Admin đổi được không cần sửa code | ✅ | AUTH-04, AUTH-05 |
| R-05 | Quyền kiểm ở máy chủ | ✅ | AUTH-05 |
| R-06 | Đăng xuất làm token chết ngay ở mọi service | ✅ | AUTH-03 |

## 3. Ngân sách

| Mã | Yêu cầu | Trạng thái | Kiểm bằng |
|---|---|---|---|
| R-10 | Ngân sách theo phòng và kỳ; tách được cấp, điều chỉnh, giữ, dùng, hoàn, khả dụng | ✅ | UAT-18 |
| R-11 | Leader duyệt thì giữ tiền, đúng một lần | ✅ | ISS-04, ISS-06 |
| R-12 | Thiếu tiền thì chặn và nói thiếu bao nhiêu | ✅ | ISS-05 |
| R-13 | GPS từ chối hoặc hủy phiếu thì hoàn đủ, đúng một lần | ✅ | ISS-04, ISS-08 |
| R-14 | Xuất thiếu thì chỉ trừ phần thực xuất | ✅ | PICK-08 |
| R-15 | Vật tư miễn ngân sách không sinh bút toán | ✅ | Bộ test luồng xuất |
| R-16 | Phiếu gắn Cost Center và WBS | 🟡 | WBS tự gán, chờ xác nhận (Q-01) |

## 4. Yêu cầu xuất và lấy hàng

| Mã | Yêu cầu | Trạng thái | Kiểm bằng |
|---|---|---|---|
| R-20 | Duyệt hai cấp theo ma trận, có người dự phòng | ✅ | ISS-02, ISS-03 |
| R-21 | Lưu mọi quyết định duyệt, không ghi đè | ✅ | UAT-03 |
| R-22 | Hủy được phiếu đã duyệt khi kho chưa lấy hàng | ✅ | ISS-08 tới ISS-10 |
| R-23 | Một phiếu một người lấy; phiên bỏ quên tự nhả | ✅ | PICK-01 |
| R-24 | Ép lô cũ trước ở máy chủ | ✅ | PICK-03 |
| R-25 | Chặn quét trùng, sai vật tư, sai kho, vượt số | ✅ | PICK-04 |
| R-26 | Lấy lẻ phải chỉ rõ kiện | ✅ | Quy tắc trong [05_PICKING](detail-design/05_PICKING.md) |
| R-27 | Chốt thiếu phải có lý do từng dòng | ✅ | PICK-06, UAT-08 |
| R-28 | Ba màn cho PC, tablet, máy quét; tự cập nhật | ✅ | UAT-05 |

## 5. Mua và nhận hàng

| Mã | Yêu cầu | Trạng thái | Kiểm bằng |
|---|---|---|---|
| R-30 | PR, duyệt, chuyển thành PO một lần | ✅ | PUR-01, PUR-02 |
| R-31 | Kế hoạch tháng gợi ý theo tồn và tiêu hao; không đặt quá kế hoạch | ✅ | PUR-03, PUR-08 tới PUR-10 |
| R-32 | Gửi PO kèm tem QR từng kiện | ✅ | RCV-02, UAT-10 |
| R-33 | Nhận nhiều đợt, không vượt số đặt | ✅ | RCV-01, RCV-06 |
| R-34 | Hàng hỏng, bị từ chối không vào tồn | ✅ | RCV-05 |
| R-35 | Phiếu nhập không qua PO | ✅ | UAT-13 |
| R-36 | Màn PR, PO tìm được từ menu | 🟡 | Chưa có trên menu (Q-02) |

## 6. Kho

| Mã | Yêu cầu | Trạng thái | Kiểm bằng |
|---|---|---|---|
| R-40 | Tồn theo lô, bin, kiện; sổ cái không sửa được | ✅ | PICK-07 |
| R-41 | Lô, số dư và sổ luôn khớp | ✅ | Mọi test kho, thử tải |
| R-42 | Kiểm chất lượng và cất hàng | 🟡 | WMS-02; thiếu nút tạo phiếu (Q-03) |
| R-43 | Trả nhà cung cấp, trừ tồn đúng một lần | 🟡 | WMS-03 tới WMS-05; thiếu nút tạo phiếu (Q-03) |
| R-44 | Kiểm kê và điều chỉnh | 🟡 | WMS-01; chưa khóa xuất nhập khi đếm (Q-05) |
| R-45 | Cảnh báo hết hạn, tồn lâu, tồn thấp | ✅ | Màn Expiry & Aging Alerts |
| R-46 | Chuyển kho hai chặng | ⛔ | Bản cũ đã bỏ trước khi tách |

## 7. Kế toán, thông báo, theo dõi

| Mã | Yêu cầu | Trạng thái | Kiểm bằng |
|---|---|---|---|
| R-50 | Nạp file SAP, giữ lại dòng lỗi, đối chiếu theo dung sai | ✅ | UAT-19 |
| R-51 | Đóng kỳ chặn giao dịch; mở lại có lý do | ✅ | FIN-02 tới FIN-04 |
| R-52 | Bổ sung ngân sách từ đối chiếu | ✅ | FIN-05 |
| R-53 | Email theo sự kiện, tự gửi lại, không trùng | ✅ | NOTI-01 |
| R-54 | Audit: ai, việc gì, lúc nào, từ đâu, trước và sau | ✅ | NOTI-02, UAT-23 |
| R-55 | Dashboard | ✅ | NOTI-02 |
| R-56 | Quét khi mất mạng rồi đồng bộ sau | ⛔ | Bản cũ đã bỏ; xem [10_OFFLINE_SYNC](detail-design/10_OFFLINE_SYNC.md) |

## 8. Yêu cầu riêng của bản microservice

| Mã | Yêu cầu | Trạng thái | Kiểm bằng |
|---|---|---|---|
| N-01 | Mỗi service một database, không đọc chéo | ✅ | Cấu trúc code |
| N-02 | Tin lặp, tin cũ, tin sai thứ tự không làm sai số | ✅ | SYS-01 |
| N-03 | Một service dừng, phần còn lại vẫn chạy | ✅ | UAT-24 (Warehouse); service khác chưa thử hết |
| N-04 | Chạy nhiều bản, cập nhật không gián đoạn | ✅ | CI job `kubernetes` |
| N-05 | Giao diện không đổi cách dùng so với bản cũ | ✅ | UAT; trừ bước chờ khi hủy |
| N-06 | Thiết lập sẵn sàng cho môi trường thật | 🟡 | Xem [vận hành, mục 7](OPERATIONS_AND_CUTOVER.md#7-trước-khi-chạy-thật) |
| N-07 | Chuyển dữ liệu từ bản cũ | ⛔ | Chưa làm |

Định nghĩa từng mã case: [kịch bản test](KICH_BAN_TEST.md).

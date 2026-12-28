# Hướng dẫn sử dụng

Dành cho người dùng hệ thống. Giao diện bằng tiếng Anh nên tài liệu gọi tên menu đúng như trên màn hình.

Cần dựng hệ thống thì xem [README](../README.md) hoặc [kế hoạch triển khai](DEPLOY_PLAN.md).

## 1. Đăng nhập

| Cách chạy | Địa chỉ | Mật khẩu tài khoản mẫu |
|---|---|---|
| Máy dev | http://localhost:4200 | `DemoUsers:DefaultPassword` trong `src/Services/Identity/MMS.Identity.Api/appsettings.Development.json` |
| Docker | http://localhost:8080 | `DEMO_PASSWORD` trong file `.env` |

Bấm một tài khoản mẫu trên màn đăng nhập để điền tên. Menu và nút hiện theo quyền của bạn.

- Phiên tự gia hạn khi bạn còn dùng. Bấm **Sign out** là phiên chết ngay.
- Đăng nhập sai quá 20 lần trong một phút từ một địa chỉ thì phải chờ.

## 2. Vai trò và tài khoản mẫu

| Vai trò | Việc chính | Tài khoản |
|---|---|---|
| Admin | Mọi thứ | `admin` |
| Requester | Xin vật tư, lập phiếu nhập | `requester`, `req_line2`, `requester2`, `rnd_req`, `hse_req` |
| Leader | Duyệt bước một | `leader`, `leader_sx2`, `leader2`, `engr_lead`, `qual_lead` |
| GPS | Duyệt bước hai, điều phối kho, mua hàng | `gps` |
| WarehouseStaff | Lấy hàng, nhận hàng, kiểm hàng, cất hàng | `warehouse`, `warehouse2`, `logi_staff` |
| WarehouseManager | Như thủ kho, thêm kiểm kê, trả hàng, danh mục kho | `wh_manager` |
| Buyer | PR, kế hoạch tháng, PO, nhà cung cấp | `buyer` |
| PM | Theo dõi, duyệt mua hàng, sửa ma trận duyệt | `pm`, `buyer_pm` |
| Accounting | Ngân sách, SAP, đóng kỳ, duyệt kiểm kê | `accounting` |
| Viewer | Chỉ xem | `viewer` |

Bảng quyền đầy đủ: [quyền theo vai trò](detail-design/00_OVERVIEW_AND_CONVENTIONS.md#7-quyền-theo-vai-trò).

## 3. Xin vật tư và xuất kho

```
Requester → Leader → GPS → Thủ kho
 tạo, gửi    duyệt    duyệt   lấy hàng, chốt
             giữ tiền          trừ tồn, trừ tiền
```

### Tạo phiếu (Requester)

1. **Outbound → Issue Requests → Create Request**.
2. Chọn Cost Center và ngày cần hàng.
3. Gõ mã hoặc tên vật tư, chọn dòng gợi ý, nhập số lượng. Ô gợi ý hiện tồn và đơn giá.
4. **Save** để lưu nháp, **Submit for Approval** để gửi. Gửi rồi thì không sửa được.

Vật tư sơn phải lập phiếu riêng, không trộn với vật tư thường.

### Duyệt (Leader, rồi GPS)

1. Mở phiếu từ Dashboard hoặc **Issue Requests**.
2. Bấm **Leader Approve** hoặc **GPS Approve**. Muốn từ chối thì bấm **Reject** và nhập lý do.

- Leader duyệt là lúc ngân sách bị giữ. Không đủ tiền thì hệ thống chặn và nói thiếu bao nhiêu.
- Mở được phiếu mà không có nút duyệt, hoặc bị báo không có quyền: phiếu được phân cho người khác theo ma trận duyệt.

### Lấy hàng (Thủ kho)

| Màn | Dùng khi |
|---|---|
| **Picking (PC)** | Ngồi máy tính, gõ số thực lấy |
| **Picking (Tablet)** | Tablet ở kệ, có bàn phím số |
| **Barcode Picking** | Máy quét cầm tay hoặc camera |

1. Bấm **Claim** để nhận phiếu. Người khác sẽ thấy phiếu đang có người giữ.
2. Nhập cột **Actual**, hoặc quét kiện. Hệ thống buộc lấy lô cũ trước.
3. Lấy đủ thì bấm **Complete Issue**. Lấy thiếu thì chọn lý do ở cột **Reason** rồi bấm **Finish Short**.

- Chỉ khi chốt, tồn mới giảm. Ngân sách đổi theo sau khoảng một giây.
- Quét nhầm thì bấm nút hoàn tác ở **Scan History** và nhập lý do.
- Để yên 30 phút thì phiên tự nhả. **Release Session** để nhả ngay.
- Nhãn **Live** nghĩa là màn hình tự cập nhật khi người khác thao tác; **Polling** là đang hỏi lại mỗi 10 giây.

### Hủy phiếu

Bấm **Cancel Request** và nhập lý do.

- Phiếu chưa tới kho: hủy ngay, hoàn tiền.
- Phiếu GPS đã duyệt: hiện **Cancelling · Waiting for Warehouse**. Màn hình tự đổi khi kho trả lời, thường khoảng một giây.
- Kho từ chối khi đã có người lấy hàng. Phiếu trở lại bình thường kèm lý do; lúc đó hãy nhờ thủ kho nhả phiếu hoặc chốt thiếu.

## 4. Ma trận duyệt

**Outbound → Approval Matrix**. Admin và PM sửa được, Leader và GPS xem.

Mỗi quy tắc nói ai duyệt cho ai. Hệ thống chọn theo thứ tự: đích danh người tạo, phòng ban kèm chức vụ, mặc định của phòng, rồi Leader của phòng. Cùng loại thì số ưu tiên nhỏ thắng.

Người duyệt được chọn lúc gửi phiếu. Sửa quy tắc không ảnh hưởng phiếu đã gửi, trừ việc thêm người dự phòng.

## 5. Mua hàng

### Yêu cầu mua (PR)

Mở địa chỉ `/purchase-requests`; màn này chưa có trên menu. **Load Below-Min Stock Items** điền sẵn vật tư dưới mức tối thiểu. Trình, chờ duyệt, rồi **Convert to PO**.

### Kế hoạch tháng

1. **Inbound → Monthly Plan → New Monthly Plan**, chọn tháng và kho.
2. Hệ thống điền số gợi ý và nhà cung cấp của từng vật tư. Sửa cột **Planned Qty**; để 0 thì bỏ dòng.
3. **Save Monthly Plan**, **Submit for Approval**, chờ duyệt.
4. **Create Inbound Orders** sinh phiếu nhập, mỗi nhà cung cấp một phiếu. Đánh dấu vài dòng để chỉ sinh cho các dòng đó.

Tab **Generated Orders** liệt kê đơn đã sinh. Hết số kế hoạch thì không sinh thêm được; hủy đơn thì phần chưa nhận được trả lại.

### Đơn mua (PO)

Mở `/purchase-orders`. Trình rồi bấm **Send to Supplier & Generate QR**. Nhà cung cấp nhận thư kèm file PDF tem QR để dán lên kiện. Đơn đã gửi thì không sửa được.

- **Print PO** in đơn, **Print Detail** in tem từng kiện.
- **Resend Supplier Email** gửi lại thư.

## 6. Nhận hàng

### Theo đơn mua

- **Receiving (Tablet)**: chọn nhà cung cấp, chọn đơn, chạm ô **Actual** để gõ số.
- **Barcode Receiving**: quét mã đơn, rồi quét từng kiện hoặc mã vật tư.

Bấm **Finish** để chốt; lúc đó tồn mới tăng. Thiếu hàng thì mỗi dòng thiếu phải có lý do, và đơn đóng lại ở số thực nhận.

### Phiếu nhập

Dùng cho hàng mẫu, hàng trả từ sản xuất, mua khẩn, hoặc đơn sinh từ kế hoạch tháng.

1. **Inbound → Inbound Orders → New Inbound Request**. Chọn nhà cung cấp trước, vật tư lọc theo nhà cung cấp.
2. **Submit for Approval**, rồi **Send to Supplier & Generate QR**. Phiếu này không có bước duyệt.
3. Hàng về: mở phiếu, tab **Confirm Receiving**, nhập số đạt, bị từ chối, hỏng.
4. **Confirm Receiving** để nhận tiếp đợt sau, hoặc **Receive & Close Short** để đóng luôn.

Hàng hỏng và hàng bị từ chối không vào tồn.

## 7. Trong kho

| Việc | Ở đâu | Cách làm |
|---|---|---|
| Kiểm chất lượng | **Inbound → IQC Queue** | **Pass All** hoặc **Fail**. Kiện đang kiểm không xuất được |
| Cất hàng | **Inbound → Put-away** | **Confirm Put-away** sau khi để vào bin |
| Trả nhà cung cấp | **Inbound → Vendor Returns (RTV)** | **Approve**, **Dispatch** (trừ tồn), **Complete** |
| Kiểm kê | **Warehouse → Cycle Count / Stocktake** | Chọn kho, **New Cycle Count**, nhập số đếm và **Save** từng dòng, **Submit**, **Approve** |

- Giao diện chưa có nút tạo phiếu kiểm và phiếu trả; người quản trị phải tạo qua API.
- Kiểm kê: dòng không nhập thì giữ nguyên. Duyệt xong tồn đổi đúng phần chênh lệch.

## 8. Xem tồn

- **Warehouse → Inventory**: nhập, xuất, tồn theo ngày. **Export Excel** tải bảng.
- **Outbound Stock**, **Inbound Stock**: chi tiết từng chiều.
- **Expiry & Aging Alerts**: lô sắp hết hạn, lô tồn lâu, tách kiện.

Không ai sửa hay xóa được sổ kho. Ghi sai thì kiểm kê để sinh bút toán điều chỉnh.

## 9. Ngân sách

**Budget & WBS → Department Budgets**.

| Cột | Nghĩa |
|---|---|
| Initial Budget | Số được cấp |
| Adjusted | Điều chỉnh cộng, trừ |
| Reserved | Đang giữ cho phiếu đã duyệt chưa xuất xong |
| Used | Đã xuất kho |
| Refunded | Đã trả lại |
| Available | Còn dùng được |

- Bấm một phòng để xem từng bút toán. Dòng **Balances Match Ledger** màu xanh nghĩa là sổ khớp.
- Kế toán bấm **Adjust** để tăng, giảm; phải có lý do.
- **Budget & WBS Check** tra theo tháng, Cost Center và WBS, và gửi yêu cầu xin thêm ngân sách.

## 10. Đối chiếu SAP

**System → SAP Reconciliation**.

1. Chọn kỳ, **Choose File**, **Import File**. Nhận `.xlsx`, `.csv`, `.txt` có cột `MaterialCode`, `QuantityIn`, `QuantityOut`, `Amount`. Dòng sai hiện kèm lý do.
2. Tab **Reconciliation**: chạy đối chiếu, xem dòng khớp và lệch.
3. Bấm **Adjust** ở dòng lệch để ghi điều chỉnh, rồi chạy lại.
4. Tab **Fiscal Periods**: đóng kỳ khi không còn dòng chặn. Mở lại phải có lý do.

Kỳ đã đóng thì không ghi thêm giao dịch kho vào kỳ đó.

## 11. Quản trị

- **System → Users**: tạo, khóa, đặt lại mật khẩu, gán vai trò.
- **System → Roles & Permissions**: tích quyền cho từng vai trò. Có hiệu lực sau tối đa khoảng 10 giây, người dùng không phải đăng nhập lại.
- **Master Data**: danh mục. Mỗi màn có **Export Excel** và **Import Excel**; file xuất ra dùng lại được. Ô để trống giữ giá trị cũ. Dòng sai bị bỏ qua và liệt kê lý do.
- **System → Email Queue**: trạng thái từng thư, gửi lại thư hỏng.
- **System → Audit Logs**: ai làm gì, lúc nào, từ đâu, giá trị trước và sau.

Vật tư mới tạo dùng được ở màn khác sau khoảng một giây.

## 12. Khi gặp trục trặc

| Hiện tượng | Nguyên nhân | Cách xử lý |
|---|---|---|
| Vừa xong ở kho mà ngân sách, PO chưa đổi | Service kia đang xử lý | Chờ vài giây rồi tải lại. Lâu hơn một phút thì báo quản trị |
| Phiếu mãi ở **Waiting for Warehouse** | Service kho đang dừng | Báo quản trị. Phiếu tự xử lý khi kho chạy lại |
| **Unable to connect to the server** | Mất mạng, hoặc một service đang dừng | Thử màn khác. Chỉ một nhóm màn lỗi thì là service đó dừng |
| Dashboard báo **Some figures may be outdated** | Một service không trả lời kịp | Số hiện là số gần nhất; các màn khác vẫn dùng được |
| Báo người khác đang giữ phiếu | Phiếu đã có người nhận | Chờ họ nhả, hoặc nhờ GPS, trưởng kho thu hồi |
| **FIFO violation** | Còn lô cũ hơn | Lấy lô được nhắc trong thông báo |
| **PERIOD_CLOSED** | Kỳ kế toán đã đóng | Nhờ kế toán mở lại |
| Camera không bật | Trình duyệt chỉ cho camera qua HTTPS hoặc `localhost` | Dùng ô nhập tay, hoặc mở bằng HTTPS |
| Bị đẩy về Dashboard | Không có quyền vào màn đó | Nhờ Admin cấp quyền |

## 13. Những chỗ hệ thống cố ý chặn

- Leader và GPS chỉ duyệt phiếu được phân cho mình; Admin là ngoại lệ.
- Phiếu đã gửi thì không sửa. PO đã gửi nhà cung cấp cũng vậy.
- Từ chối, chốt thiếu, bỏ lần quét, thu hồi phiên, mở lại kỳ đều phải có lý do.
- Một phiếu một người lấy; một kiện quét một lần; lô cũ trước lô mới.
- Không nhận quá số đặt, không xuất quá số xin, không đặt quá kế hoạch tháng.

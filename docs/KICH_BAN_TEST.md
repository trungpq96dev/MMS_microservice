# Kịch bản test MMS Microservices

Viết theo quy tắc nghiệp vụ đang có trong hệ thống. Phần A máy chạy, phần B người dùng nghiệm thu trên giao diện.

- **Mức:** P1 = sai là lệch tiền, lệch tồn hoặc sai quyền; P2 = chặn một luồng việc; P3 = bất tiện.
- **Kết quả:** ⬜ chưa chạy · ✅ đạt · ❌ lỗi · ⚠️ đạt một phần, xem ghi chú.

## A. Test tự động

Chạy: `dotnet test tests\MMS.IntegrationTests`. Case **Mới** nằm trong `BusinessRuleTests.cs`; các case còn lại đã có từ trước.

### A1. Đăng nhập, người dùng, phân quyền

| Mã | Mức | Nghiệp vụ cần đúng | Loại | Kết quả |
|---|---|---|---|---|
| AUTH-01 | P1 | Sai mật khẩu hoặc tài khoản không tồn tại: từ chối, cùng một thông báo | Mới | ✅ |
| AUTH-02 | P1 | Khóa tài khoản: không đăng nhập được nữa; mở lại thì được | Mới | ✅ |
| AUTH-03 | P1 | Token bị sửa hoặc đã đăng xuất: service khác cũng từ chối | Có sẵn | ✅ |
| AUTH-04 | P1 | Đổi quyền của vai trò: có hiệu lực ở service khác | Có sẵn | ✅ |
| AUTH-05 | P1 | Mỗi vai trò chỉ làm được việc của mình (16 thao tác bị cấm) | Mới | ✅ |
| AUTH-06 | P1 | Requester không vào được bốn màn kho | Có sẵn | ✅ |
| AUTH-07 | P1 | Chỉ lộ khóa công khai để kiểm token | Có sẵn | ✅ |

### A2. Yêu cầu xuất và duyệt

| Mã | Mức | Nghiệp vụ cần đúng | Loại | Kết quả |
|---|---|---|---|---|
| ISS-01 | P2 | Phiếu không có dòng, trùng vật tư hoặc số lượng ≤ 0: từ chối | Mới | ✅ |
| ISS-02 | P1 | GPS không duyệt được khi Leader chưa duyệt; phiếu đã gửi thì không sửa, không xóa được | Mới | ✅ |
| ISS-03 | P1 | Leader phòng khác, hoặc Leader không được phân trong ma trận: không duyệt được | Mới | ✅ |
| ISS-04 | P1 | Leader duyệt thì giữ ngân sách; GPS từ chối phải có lý do và trả lại đủ tiền | Mới | ✅ |
| ISS-05 | P1 | Vượt ngân sách phòng: chặn duyệt, báo còn thiếu bao nhiêu, không giữ đồng nào | Mới | ✅ |
| ISS-06 | P1 | Hai lần bấm duyệt cùng lúc: chỉ giữ tiền một lần | Mới | ✅ |
| ISS-07 | P1 | Người khác không xóa được phiếu nháp của mình; chủ phiếu xóa được | Mới | ✅ |
| ISS-08 | P1 | Hủy khi kho chưa lấy hàng: kho đồng ý, hoàn tiền | Có sẵn | ✅ |
| ISS-09 | P1 | Hủy khi kho đã quét hàng: kho từ chối, giữ nguyên ngân sách | Có sẵn | ✅ |
| ISS-10 | P1 | Hủy và nhận lấy hàng cùng lúc: chỉ một bên thắng | Có sẵn | ✅ |
| ISS-11 | P2 | Vật tư vừa tạo ở danh mục dùng được ngay khi lập phiếu | Có sẵn | ✅ |

### A3. Lấy hàng và xuất kho

| Mã | Mức | Nghiệp vụ cần đúng | Loại | Kết quả |
|---|---|---|---|---|
| PICK-01 | P1 | Hai thủ kho cùng nhận một phiếu: chỉ một người được; người kia không quét được | Mới | ✅ |
| PICK-02 | P1 | Phiếu GPS chưa duyệt: không lấy hàng được | Mới | ✅ |
| PICK-03 | P1 | Quét kiện của lô mới khi lô cũ còn hàng: chặn theo FIFO | Mới | ✅ |
| PICK-04 | P1 | Quét lại kiện đã quét, kiện sai vật tư, hoặc vượt số yêu cầu: chặn | Mới | ✅ |
| PICK-05 | P2 | Bỏ một lần quét phải có lý do; bỏ xong quét lại được | Mới | ✅ |
| PICK-06 | P1 | Chưa lấy gì thì không chốt được; lấy thiếu phải có lý do mới chốt được | Mới | ✅ |
| PICK-07 | P1 | Xuất đủ theo kiện: tồn, lô, kiện và sổ kho cùng giảm đúng số; chốt lần hai bị chặn | Mới | ✅ |
| PICK-08 | P1 | Xuất thiếu: ngân sách trừ phần thực xuất, hoàn phần còn lại | Có sẵn | ✅ |
| PICK-09 | P1 | Tin "đã xuất" gửi lặp: không trừ ngân sách hai lần | Có sẵn | ✅ |

### A4. Mua hàng

| Mã | Mức | Nghiệp vụ cần đúng | Loại | Kết quả |
|---|---|---|---|---|
| PUR-01 | P1 | PR: chưa duyệt thì không ra PO được; duyệt xong ra PO đúng vật tư và số lượng, chỉ một lần | Mới | ✅ |
| PUR-02 | P2 | Từ chối PR phải có lý do; PR bị từ chối không ra PO được | Mới | ✅ |
| PUR-03 | P1 | Kế hoạch tháng: chỉ kế hoạch đã duyệt mới ra PO; hết số kế hoạch thì không đặt thêm được | Mới | ✅ |
| PUR-04 | P2 | Mỗi kho mỗi tháng chỉ một kế hoạch | Mới | ✅ |
| PUR-05 | P2 | PO trùng vật tư, số lượng 0 hoặc đơn giá âm: từ chối | Mới | ✅ |
| PUR-06 | P1 | PO chưa trình thì không gửi NCC; đã gửi thì không sửa được; hủy phải có lý do | Mới | ✅ |
| PUR-07 | P1 | Hủy PO và nhận hàng cùng lúc: chỉ một bên thắng | Có sẵn | ✅ |
| PUR-08 | P1 | Kế hoạch tháng sinh phiếu nhập: hết số kế hoạch thì không sinh thêm được; sửa bớt hoặc hủy phiếu thì trả lại phần dư | Mới (L1) | ✅ |
| PUR-09 | P1 | Hủy phiếu nhập đã nhận dở: kế hoạch chỉ được trả phần chưa về | Mới (L1) | ✅ |
| PUR-10 | P2 | Gợi ý kế hoạch tháng đúng nhà cung cấp của vật tư; chọn sai thì chặn ngay lúc lưu | Mới (L2) | ✅ |

### A5. Nhận hàng

| Mã | Mức | Nghiệp vụ cần đúng | Loại | Kết quả |
|---|---|---|---|---|
| RCV-01 | P1 | Nhận nhiều lần đến đủ: tồn tăng đúng, PO hoàn tất, nhận vượt bị chặn | Có sẵn | ✅ |
| RCV-02 | P2 | Mã kiện trên tem gửi NCC trùng mã kiện kho chờ nhận | Có sẵn | ✅ |
| RCV-03 | P1 | Quét lại kiện đã nhận, hoặc kiện của PO khác: chặn | Mới | ✅ |
| RCV-04 | P1 | Chốt thiếu phải có lý do cho từng dòng; PO đóng với đúng số đã nhận | Mới | ✅ |
| RCV-05 | P1 | Hàng hỏng, hàng trả lại: không cộng vào tồn | Mới | ✅ |
| RCV-06 | P1 | Nhiều người cùng nhận một phiếu: không vượt số yêu cầu | Có sẵn | ✅ |
| RCV-07 | P1 | Hủy phiếu nhập đã nhận dở: giữ hàng đã nhận | Có sẵn | ✅ |
| RCV-08 | P2 | Tin nhận hàng cũ đến muộn không làm lùi PO | Có sẵn | ✅ |

### A6. Nghiệp vụ kho

| Mã | Mức | Nghiệp vụ cần đúng | Loại | Kết quả |
|---|---|---|---|---|
| WMS-01 | P1 | Duyệt kiểm kê (thừa và thiếu): lô, số dư, sổ kho cùng đổi | Có sẵn | ✅ |
| WMS-02 | P1 | IQC → cất vào bin → trả NCC một phần | Có sẵn | ✅ |
| WMS-03 | P1 | Xuất trả NCC trừ tồn đúng một lần dù bấm cùng lúc | Có sẵn | ✅ |
| WMS-04 | P1 | Trả quá tồn: không đổi gì | Có sẵn | ✅ |
| WMS-05 | P1 | Hàng trong kiện phải chỉ rõ kiện khi trả | Có sẵn | ✅ |

### A7. Ngân sách, kỳ kế toán, SAP

| Mã | Mức | Nghiệp vụ cần đúng | Loại | Kết quả |
|---|---|---|---|---|
| FIN-01 | P1 | Điều chỉnh ngân sách phải có lý do, khác 0, không làm khả dụng bị âm | Mới | ✅ |
| FIN-02 | P1 | Kỳ đã đóng: không nạp SAP được; mở lại phải có lý do | Mới | ✅ |
| FIN-03 | P2 | Không tạo trùng kỳ kế toán | Mới | ✅ |
| FIN-04 | P1 | Còn lệch SAP vượt ngưỡng: không đóng kỳ được | Mới | ✅ |
| FIN-05 | P1 | Bổ sung ngân sách từ SAP: ghi sổ, hoặc báo thất bại kèm lý do | Có sẵn | ✅ |
| FIN-06 | P1 | Phiếu lập trong năm 2027 gắn kỳ FY2027, không dùng tiền 2026, đối soát khớp | Mới | ✅ |
| FIN-07 | P1 | Chưa có kỳ thì không lập được phiếu; mở kỳ xong thì được; bấm mở cùng lúc chỉ tạo một kỳ | Mới | ✅ |
| FIN-08 | P1 | Mở kỳ trùng, thiếu số tiền, sai phòng hoặc thiếu quyền: từ chối, không để lại gì | Mới | ✅ |

### A8. Danh mục, thông báo và độ bền giữa các service

| Mã | Mức | Nghiệp vụ cần đúng | Loại | Kết quả |
|---|---|---|---|---|
| MD-01 | P2 | Trùng mã vật tư: từ chối; người khác vừa sửa thì phải tải lại | Mới | ✅ |
| MD-02 | P2 | Excel danh mục: nạp, xuất, phân quyền (4 test) | Có sẵn | ✅ |
| MD-03 | P2 | Trưởng phòng không tồn tại: từ chối | Có sẵn | ✅ |
| NOTI-01 | P2 | Email: gửi Leader, SMTP hỏng thì gửi lại, không gửi trùng (2 test) | Có sẵn | ✅ |
| NOTI-02 | P2 | Audit gom về một chỗ; dashboard vẫn hiện khi một service chết (2 test) | Có sẵn | ✅ |
| SYS-01 | P1 | Tin lặp, tin cũ, tin hỏng, lỗi giữa chừng, tin đến sai thứ tự (6 test) | Có sẵn | ✅ |
| SYS-02 | P1 | Khóa và deadlock khi nhiều bản cùng chạy (2 test) | Có sẵn | ✅ |
| SYS-03 | P2 | Đổi tên người dùng thì service khác thấy tên mới | Có sẵn | ✅ |

## B. UAT trên giao diện

Mở http://localhost:4200. Tài khoản mẫu theo vai: `requester`, `leader`, `gps`, `warehouse`, `buyer`, `pm`, `accounting`, `wh_manager`, `admin`, `viewer`.
Ghi lại số trước và sau của tồn kho và ngân sách ở các bước có dấu 💰.

### B1. Xuất kho

| Mã | Vai | Bước làm | Mong đợi | Kết quả |
|---|---|---|---|---|
| UAT-01 | Tất cả | Đăng nhập từng vai, nhìn menu | Chỉ thấy màn của vai mình; gõ thẳng địa chỉ màn khác bị chặn | ✅ Thử chặn địa chỉ với requester |
| UAT-02 | requester | Tạo phiếu xuất 20 vòng bi MAT-001 ở WH chính, gửi duyệt | Có số phiếu, trạng thái chờ Leader | ✅ IR-0006 |
| UAT-03 | leader | Mở mục chờ duyệt, duyệt phiếu 💰 | Chuyển sang chờ GPS; ngân sách phòng giữ thêm đúng giá trị phiếu | ✅ Thử lại sau khi sửa L3 |
| UAT-04 | gps | Duyệt phiếu | Phiếu hiện trong hàng chờ lấy hàng của kho | ✅ |
| UAT-05 | warehouse | Nhận phiếu, lấy đủ 20, chốt xuất 💰 | Tồn giảm 20; phiếu hoàn tất; tiền chuyển từ giữ sang đã dùng | ✅ 170 → 150 |
| UAT-06 | requester, leader | Tạo phiếu khác; Leader từ chối, thử để trống lý do trước | Bắt buộc nhập lý do; người tạo thấy lý do | ✅ Đã sửa L5 |
| UAT-07 | requester | Hủy phiếu đã GPS duyệt nhưng kho chưa lấy 💰 | Phiếu hủy sau khi kho đồng ý; tiền trả lại đủ | ✅ Thử lại sau khi sửa L4 |
| UAT-08 | warehouse | Lấy thiếu rồi chốt 💰 | Phải chọn lý do thiếu; chỉ trừ phần thực xuất | ✅ Trừ 85.000, hoàn 170.000 |

### B2. Mua và nhận hàng

| Mã | Vai | Bước làm | Mong đợi | Kết quả |
|---|---|---|---|---|
| UAT-09 | buyer, pm | Tạo PR, trình; pm duyệt; buyer chuyển thành PO | PO nháp đúng vật tư, số lượng | ✅ pm bấm chuyển PO thay buyer |
| UAT-10 | buyer | Trình và gửi PO cho NCC | PO chuyển "đã gửi"; có email kèm tem QR trong hàng đợi | ✅ Email có 2 tệp đính kèm |
| UAT-11 | warehouse | Nhận một phần, rồi nhận nốt 💰 | Tồn tăng đúng từng lần; PO từ nhận một phần sang hoàn tất | ⚠️ Đã thử nhận thiếu 6/10 và quét đủ 20/20; nhận nhiều đợt chỉ có test tự động RCV-01 |
| UAT-12 | buyer, pm | Lập kế hoạch tháng, duyệt, sinh PO | Số còn lại của kế hoạch giảm đúng số đã đặt | ✅ Thử lại sau khi sửa L1, L2: 895/895, bấm lần hai bị chặn |
| UAT-13 | requester, warehouse | Phiếu nhập không qua PO, gửi, nhận | Tồn tăng; phiếu hoàn tất | ✅ Thử lại sau khi sửa L4 |

### B3. Nghiệp vụ kho

| Mã | Vai | Bước làm | Mong đợi | Kết quả |
|---|---|---|---|---|
| UAT-14 | warehouse | Kiểm IQC một kiện, đạt, cất vào bin | Kiện bị giữ khi kiểm, dùng lại được sau khi cất | ⚠️ Đúng, nhưng phải tạo lệnh kiểm qua API vì giao diện không có nút tạo |
| UAT-15 | wh_manager | Mở phiên kiểm kê, đếm lệch một lô, trình, duyệt 💰 | Tồn đổi đúng phần lệch | ✅ 800 → 797 |
| UAT-16 | wh_manager | Duyệt và xuất trả NCC 💰 | Tồn giảm đúng số trả | ⚠️ Đúng (299 → 295), nhưng phiếu trả phải tạo qua API |
| UAT-17 | viewer | Xem tồn kho, sổ nhập, sổ xuất | Thấy các giao dịch vừa làm; không có nút sửa | ✅ |

### B4. Tài chính và quản trị

| Mã | Vai | Bước làm | Mong đợi | Kết quả |
|---|---|---|---|---|
| UAT-18 | accounting | Xem và điều chỉnh ngân sách | Sổ có dòng điều chỉnh kèm lý do | ✅ |
| UAT-19 | accounting | Nạp file SAP, đối chiếu | Thấy dòng khớp và dòng lệch | ⚠️ Dòng lệch và dòng sai mã hiện đúng; file thử không có dòng nào khớp hẳn |
| UAT-20 | admin | Tạo vật tư mới; requester tìm thấy khi lập phiếu | Tìm thấy sau vài giây | ✅ |
| UAT-21 | admin | Tạo người dùng mới, gán vai, đăng nhập thử | Vào được với đúng menu | ✅ `uat_tester` |
| UAT-22 | admin | Xuất Excel danh mục vật tư | Tải được file, đủ dòng | ✅ Đủ 31 vật tư |
| UAT-23 | admin | Xem dashboard, audit, hàng đợi email | Có các việc vừa làm, đúng người làm | ✅ |

### B5. Khi một service dừng

| Mã | Vai | Bước làm | Mong đợi | Kết quả |
|---|---|---|---|---|
| UAT-24 | gps | Tắt Warehouse, GPS duyệt một phiếu, bật lại | Vẫn duyệt được; bật lại thì phiếu tự vào hàng chờ kho | ✅ Phiếu vào kho khoảng 1 giây sau khi kho chạy lại |

## C. Kết quả ngày 28/12/2026

- **Tự động:** 80/80 test đạt sau khi sửa lỗi (38 test mới, 42 test có sẵn).
- **UAT:** 24 case: lần đầu 16 đạt, 7 đạt một phần, 1 lỗi; sau khi sửa 5 lỗi còn 4 đạt một phần, 0 lỗi. Chạy trên bản Release, database dev của máy.
- **Kiểm sổ sau khi chạy:** lô, số dư và sổ kho khớp ở mọi vật tư; sổ ngân sách khớp cả 4 phòng.

Cả 5 lỗi dưới đây **đã sửa** trong bản microservice và thử lại trên giao diện; bản cũ giữ nguyên.

| Mã | Mức | Lỗi | Nguồn |
|---|---|---|---|
| L1 | P1 | Kế hoạch tháng: bấm "Create Inbound Orders" lần nữa lại sinh phiếu nhập trùng, vì không cộng vào số đã đặt | Có từ bản cũ |
| L2 | P2 | Màn kế hoạch tháng gán nhà cung cấp đầu danh sách cho mọi vật tư, nên duyệt xong không sinh được phiếu nhập; thông báo chỉ ghi "The submitted data is invalid" | Có từ bản cũ |
| L3 | P3 | Vừa duyệt, từ chối hoặc hủy xong, Cost Center và WBS trên màn chi tiết hiện "—" cho tới khi tải lại (dữ liệu không mất) | Có từ bản cũ |
| L4 | P2 | Nhận phiếu nhập hoặc hủy phiếu xuất xong, màn hình vẫn hiện trạng thái cũ cho tới khi tải lại | Riêng bản microservice |
| L5 | P3 | Bấm từ chối khi để trống lý do: không gửi, nhưng cũng không báo lỗi | Có từ bản cũ |

**Cần nghiệp vụ xác nhận:**

- Phiếu xuất không chọn WBS thì hệ thống tự gán `CAP-2026-PROD-02` (dự án nâng cấp Line 2), kể cả vật tư tiêu hao.
- Màn PR và PO dùng được nhưng không có trên menu.
- Giao diện không có nút tạo phiếu trả NCC và lệnh kiểm IQC.


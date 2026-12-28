# 07 — Phiếu nhập và nhận hàng

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Procurement/MMS.Procurement.Api` giữ phiếu; `src/Services/Warehouse/MMS.Warehouse.Api` nhận hàng |
| Màn hình | `frontend/mms-web/src/app/features/inbound/`: Inbound Orders, Receiving (Tablet), Barcode Receiving |
| Test | `PurchasingFlowTests`, `BusinessRuleTests` RCV-03 tới RCV-05 |

## 1. Phạm vi

Hàng vào kho theo hai đường: theo PO, hoặc theo phiếu nhập (hàng mẫu, trả từ sản xuất, mua khẩn, kế hoạch tháng). Procurement giữ chứng từ; Warehouse giữ số đã nhận.

## 2. Trạng thái

Phiếu nhập đi như PO: `Draft` → `Submitted` → `Sent` → `PartiallyReceived` → `Completed`, có `CancelRequested` và `Cancelled`. Không có bước duyệt.

| Kiện | Ý nghĩa |
|---|---|
| `Expected` | Đã in tem, chưa về |
| `Available` | Trong kho, quét xuất được |
| `Quarantine` | Đang chờ kiểm chất lượng |
| `Issued`, `Returned` | Đã xuất, đã trả nhà cung cấp |
| `Damaged` | Hỏng, không tính vào hàng xuất được |

## 3. Quy tắc nghiệp vụ

- Quét hoặc nhập số chưa đổi tồn. Chỉ bước chốt mới tạo lô, cộng tồn, ghi sổ và phát event.
- Nhận được nhiều đợt. Tổng nhận, kể cả phần đang chờ chốt, không vượt số đặt.
- Chặn kiện đã quét, kiện của đơn khác, và nhập tay cho vật tư bắt buộc đóng kiện.
- Hàng hỏng và hàng bị từ chối không vào tồn, mà ghi vào `ReceivingDiscrepancies`.
- Đóng khi chưa đủ hàng: mỗi dòng thiếu phải có lý do thuộc phạm vi nhận hàng. Đơn chưa nhận gì thì phải hủy, không đóng thiếu được.
- Lô mới mang ngày nhận nên xếp cuối hàng FIFO.

**Hủy khi đã gửi**

| Chứng từ | Kho trả lời |
|---|---|
| PO | Đồng ý nếu chưa nhận gì; đã nhận thì từ chối |
| Phiếu nhập | Đồng ý nếu chưa nhận xong; giữ hàng đã nhận, bỏ kiện chưa về |

Kho khóa chứng từ trước khi trả lời, nên "hủy" và "chốt nhận" bấm cùng lúc thì chỉ một bên thắng.

**Chứng từ có vật tư kho chưa biết**

Vật tư vừa tạo có thể tới kho sau chứng từ. Kho không mở chứng từ thiếu dòng mà để broker giao lại tới khi đủ dữ liệu.

## 4. API

<!-- AUTO:BEGIN api Procurement InboundRequests -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/inbound-requests` | Tìm phiếu nhập | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inbound-requests/{id}` | Chi tiết phiếu nhập | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/inbound-requests` | Tạo phiếu nhập nháp | `InboundRequest.Create` | `InboundRequests.Create` | Admin, Requester, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `PUT /api/inbound-requests/{id}` | Sửa phiếu nhập nháp | `InboundRequest.Create` | `InboundRequests.Create` | Admin, Requester, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `POST /api/inbound-requests/{id}/submit` | Trình phiếu nhập | `InboundRequest.Create` | `InboundRequests.Create` | Admin, Requester, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `POST /api/inbound-requests/{id}/send` | Gửi phiếu nhập cho NCC (Submitted -> Sent): sinh QR Expected & xếp hàng email. | `InboundRequest.Create` | `InboundRequests.Create` | Admin, Requester, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |
| `POST /api/inbound-requests/{id}/cancel` | Hủy phiếu nhập; đã gửi thì phải chờ kho trả lời | `InboundRequest.Create` | `InboundRequests.Create` | Admin, Requester, GPS, WarehouseStaff, PM, WarehouseManager, Buyer |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/inbound-requests/{id}

Chi tiết phiếu nhập

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department. |
| 403 | `FORBIDDEN` | You do not have permission to view another user's draft.<br>GPS can only view inbound requests that have been sent to the supplier.<br>You do not have permission to view unsubmitted drafts.<br>Warehouse staff can only view requests sent to suppliers. |
| 403 | `NOT_REQUEST_OWNER` | You can only view inbound requests that you created. |
| 404 | `NOT_FOUND` | Inbound request not found. |

#### POST /api/inbound-requests

Tạo phiếu nhập nháp

`SaveInboundRequestInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `inboundType` | `string?` | Không | — |
| `warehouseId` | `int?` | Không | — |
| `binId` | `int?` | Không | — |
| `supplierId` | `int?` | Không | — |
| `referencePoNumber` | `string?` | Không | — |
| `expectedDate` | `DateOnly?` | Không | — |
| `purpose` | `string?` | Không | — |
| `notes` | `string?` | Không | — |
| `lines` | `IReadOnlyList<InboundRequestLineInput>` | Có | — |
| `purchaseOrderId` | `int?` | Không | — |

`InboundRequestLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `requestedQuantity` | `decimal` | Có | — |
| `unitCost` | `decimal?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | User account not found.<br>Warehouse not found. |
| 422 | `REQUEST_EMPTY` | Inbound request must contain at least one material. |
| 422 | `VALIDATION_FAILED` | Selected supplier was not found.<br>No department is configured.<br>No active warehouse is configured in the system.<br>Selected bin does not belong to the chosen warehouse.<br>Invalid inbound request type.<br>Expected delivery date cannot be earlier than today. |

Ghi audit: `Create`.

#### PUT /api/inbound-requests/{id}

Sửa phiếu nhập nháp

`SaveInboundRequestInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `inboundType` | `string?` | Không | — |
| `warehouseId` | `int?` | Không | — |
| `binId` | `int?` | Không | — |
| `supplierId` | `int?` | Không | — |
| `referencePoNumber` | `string?` | Không | — |
| `expectedDate` | `DateOnly?` | Không | — |
| `purpose` | `string?` | Không | — |
| `notes` | `string?` | Không | — |
| `lines` | `IReadOnlyList<InboundRequestLineInput>` | Có | — |
| `purchaseOrderId` | `int?` | Không | — |

`InboundRequestLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `requestedQuantity` | `decimal` | Có | — |
| `unitCost` | `decimal?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_REQUEST_OWNER` | Only the requester can edit this draft. |
| 404 | `NOT_FOUND` | Inbound request not found.<br>Warehouse not found. |
| 409 | `CONCURRENCY_CONFLICT` | The monthly plan line backing this request changed while it was being edited. Please reload the request and try again. |
| 409 | `INVALID_STATUS_TRANSITION` | This request is no longer in Draft status. |
| 422 | `REQUEST_EMPTY` | Inbound request must contain at least one material. |
| 422 | `REQUEST_NOT_EDITABLE` | Only draft inbound requests can be edited. |
| 422 | `VALIDATION_FAILED` | Selected supplier was not found.<br>Selected bin does not belong to the chosen warehouse.<br>Invalid inbound request type.<br>Expected delivery date cannot be earlier than today. |

#### POST /api/inbound-requests/{id}/submit

Trình phiếu nhập

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_REQUEST_OWNER` | Only the requester can submit this request. |
| 404 | `NOT_FOUND` | Inbound request not found. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request is no longer in '{expected}' status. |

#### POST /api/inbound-requests/{id}/send

Gửi phiếu nhập cho NCC (Submitted -> Sent): sinh QR Expected & xếp hàng email.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Inbound request not found. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request was already processed by another user. |
| 422 | `INVALID_STATUS_TRANSITION` | Only Submitted requests can be sent to the supplier. |
| 422 | `REQUEST_EMPTY` | Request has no material lines. |

Phát event: `procurement.inbound-request.sent`.

Ghi audit: `PoSend`.

#### POST /api/inbound-requests/{id}/cancel

Hủy phiếu nhập; đã gửi thì phải chờ kho trả lời

`InboundDecisionInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `comment` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_REQUEST_OWNER` | Only the requester, PM, GPS, or Admin can cancel this request. |
| 404 | `NOT_FOUND` | Inbound request not found. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request is no longer in '{expected}' status. |
| 422 | `INVALID_STATUS_TRANSITION` | Cannot cancel request in its current status. |

Phát event: `procurement.receiving.cancel-requested`.

Ghi audit: `Cancel`.

<!-- AUTO:END api Procurement InboundRequests -->
<!-- AUTO:BEGIN api Warehouse Receiving ReceivingDocuments GoodsReceipts -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/receiving/pending-orders` | Danh sách PO đang chờ nhận hàng (Sent / PartiallyReceived). | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/receiving/by-number/{poNumber}` | Quét PO QR để mở màn hình nhận hàng của đơn. | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/receiving/{purchaseOrderId}` | Bảng nhận hàng của một đơn mua | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/receiving/{purchaseOrderId}/scan-package` | Quét một kiện đã sinh QR từ lúc gửi đơn. | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/receiving/{purchaseOrderId}/scan-part` | Quét mã vật tư: cộng một size (vật tư chia kiện) hoặc một đơn vị. | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/receiving/{purchaseOrderId}/loose-quantity` | Nhận số lượng lẻ cho vật tư không bắt buộc chia kiện. | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/receiving/{purchaseOrderId}/scans/{scanId}/void` | Hủy một lần quét chưa chốt vào phiếu nhận. | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/receiving/{purchaseOrderId}/lines/{detailId}/shortage-reason` | Chọn hoặc bỏ chọn lý do thiếu cho một dòng | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/receiving/{purchaseOrderId}/lines/{detailId}/actual-quantity` | Màn tablet: gõ thẳng số thực nhận cho một dòng. | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/receiving/{purchaseOrderId}/confirm` | Chốt đợt nhận: tạo lô, cộng tồn; có thể đóng thiếu | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/receiving/{purchaseOrderId}/discrepancies` | Danh sách sai lệch / hàng hỏng khi nhận PO. | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/receiving/{purchaseOrderId}/discrepancies` | Ghi nhận hàng hỏng / từ chối chất lượng khi nhận PO (không cộng tồn khả dụng). | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/purchase-orders/{id}/packages` | Kiện của một đơn mua | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inbound-requests/{id}/packages` | Kiện của một phiếu nhập | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/inbound-requests/{id}/receive` | Chốt một đợt nhận của phiếu nhập | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/inbound-requests/{id}/discrepancies` | Sai lệch nhận hàng của phiếu nhập | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/inbound-requests/{id}/discrepancies` | Ghi sai lệch cho phiếu nhập | `Receiving` | `PoReceiving.Operate`, `InboundRequests.Operate` | Admin, Requester, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/purchase-requests/low-stock-suggestions` | Gợi ý mua theo tồn dưới mức tối thiểu | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/po-month/suggestions` | Gợi ý kế hoạch tháng | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/goods-receipts` | Danh sách phiếu nhận hàng (Header) kèm KPI và lọc theo kho / NCC / thời gian. | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/goods-receipts/{id}` | Chi tiết một phiếu nhận hàng (Header + Details theo lô + Kiện QR đã quét). | `PurchaseOrder.Read` | `PurchaseOrders.View`, `PurchaseRequests.View`, `PoMonth.View`, `GoodsReceipts.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/receiving/by-number/{poNumber}

Quét PO QR để mở màn hình nhận hàng của đơn.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order {poNumber} not found. |

#### GET /api/receiving/{purchaseOrderId}

Bảng nhận hàng của một đơn mua

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |

#### POST /api/receiving/{purchaseOrderId}/scan-package

Quét một kiện đã sinh QR từ lúc gửi đơn.

`ScanReceivingPackageRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `scanId` | `Guid` | Có | — |
| `packageNumber` | `string` | Có | — |
| `clientScannedAt` | `DateTime?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found.<br>Package {PackageNumber} not found. |
| 409 | `PACKAGE_ALREADY_RECEIVED` | Package {PackageNumber} has already been scanned. |
| 409 | `PACKAGE_NOT_EXPECTED` | Package {PackageNumber} is currently in '{Status}' status and cannot be received again. |
| 422 | `EXCEEDS_ORDERED` | Receiving {adding} more exceeds ordered quantity for {MaterialCode}: received {ReceivedQuantity}, pending {pendingForLine}, ordered {OrderedQuantity}. |
| 422 | `MATERIAL_NOT_IN_REQUEST` | Material {MaterialCode} is not in purchase order {PONumber}. |
| 422 | `PACKAGE_WRONG_PO` | Package {PackageNumber} does not belong to any purchase order.Package {PackageNumber} belongs to another purchase order. |
| 422 | `PO_NOT_RECEIVABLE` | Purchase order {PONumber} is in '{Status}' status and cannot receive goods yet. Only purchase orders sent to the supplier can be received. |

Ghi audit: `ReceivingScan`.

#### POST /api/receiving/{purchaseOrderId}/scan-part

Quét mã vật tư: cộng một size (vật tư chia kiện) hoặc một đơn vị.

`ScanPartRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `scanId` | `Guid` | Có | — |
| `materialCode` | `string` | Có | — |
| `clientScannedAt` | `DateTime?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |
| 422 | `EXCEEDS_ORDERED` | {MaterialCode} has already been received in full ({OrderedQuantity}). |
| 422 | `MATERIAL_NOT_IN_REQUEST` | Material {code} is not in purchase order {PONumber}. |
| 422 | `PO_NOT_RECEIVABLE` | Purchase order {PONumber} is in '{Status}' status and cannot receive goods yet. Only purchase orders sent to the supplier can be received. |

Ghi audit: `ReceivingScan`.

#### POST /api/receiving/{purchaseOrderId}/loose-quantity

Nhận số lượng lẻ cho vật tư không bắt buộc chia kiện.

`ReceiveLooseRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `scanId` | `Guid` | Có | — |
| `purchaseOrderDetailId` | `int` | Có | — |
| `quantity` | `decimal` | Có | — |
| `clientScannedAt` | `DateTime?` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |
| 422 | `EXCEEDS_ORDERED` | Receiving {adding} more exceeds ordered quantity for {MaterialCode}: received {ReceivedQuantity}, pending {pendingForLine}, ordered {OrderedQuantity}. |
| 422 | `LOOSE_NOT_ALLOWED` | {MaterialCode} requires packing (pack size {MasterMaterialSize}): please scan the package QR code instead of entering loose quantity. |
| 422 | `MATERIAL_NOT_IN_REQUEST` | This line item does not belong to the purchase order being received. |
| 422 | `PO_NOT_RECEIVABLE` | Purchase order {PONumber} is in '{Status}' status and cannot receive goods yet. Only purchase orders sent to the supplier can be received. |
| 422 | `VALIDATION_FAILED` | Received quantity must be greater than 0. |

Ghi audit: `ReceivingScan`.

#### POST /api/receiving/{purchaseOrderId}/scans/{scanId}/void

Hủy một lần quét chưa chốt vào phiếu nhận.

`VoidScanRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found.<br>Scan record not found. |
| 409 | `SCAN_ALREADY_VOIDED` | This scan was just processed by another user. |
| 422 | `ALREADY_ISSUED` | This scan has already been posted to a goods receipt; please use an inventory adjustment instead. |
| 422 | `SCAN_ALREADY_VOIDED` | This scan has already been voided. |
| 422 | `VALIDATION_FAILED` | Reason is required to void a scan. |

Ghi audit: `ReceivingScanVoid`.

#### POST /api/receiving/{purchaseOrderId}/lines/{detailId}/shortage-reason

Chọn hoặc bỏ chọn lý do thiếu cho một dòng

`SetReceivingLineShortageReasonRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `shortageReasonId` | `int?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found.<br>Không tìm thấy bản ghi |
| 422 | `PO_NOT_RECEIVABLE` | Purchase order {PONumber} is in '{Status}' status and cannot receive goods yet. Only purchase orders sent to the supplier can be received. |
| 422 | `VALIDATION_FAILED` | This line does not belong to the purchase order being received.<br>{MaterialCode} has been received in full; no shortage reason is needed.<br>Shortage reason {Code} is no longer in use.<br>Shortage reason {Code} does not apply to receiving. |

Ghi audit: `Update`.

#### POST /api/receiving/{purchaseOrderId}/lines/{detailId}/actual-quantity

Màn tablet: gõ thẳng số thực nhận cho một dòng.

`SetReceivingLineActualQuantityRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `quantity` | `decimal` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |
| 409 | `PACKAGE_NOT_AVAILABLE` | Package {PackageNumber} was just changed by another user. |
| 422 | `EXCEEDS_ORDERED` | {MaterialCode}: actual {target} exceeds the ordered {OrderedQuantity}. |
| 422 | `MATERIAL_NOT_IN_REQUEST` | This line item does not belong to the purchase order being received. |
| 422 | `PACKAGE_NOT_EXPECTED` | {MaterialCode}: only {remaining} of {delta} could be matched to packages still expected on this order. |
| 422 | `PO_NOT_RECEIVABLE` | Purchase order {PONumber} is in '{Status}' status and cannot receive goods yet. Only purchase orders sent to the supplier can be received. |
| 422 | `VALIDATION_FAILED` | Actual quantity cannot be negative.<br>{MaterialCode}: {ReceivedQuantity} has already been confirmed into stock and cannot be lowered here. |

Ghi audit: `ReceivingScan`.

#### POST /api/receiving/{purchaseOrderId}/confirm

Chốt đợt nhận: tạo lô, cộng tồn; có thể đóng thiếu

`ConfirmReceivingRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `receiptDate` | `DateOnly?` | Không | — |
| `notes` | `string?` | Không | — |
| `closeShort` | `bool` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found.<br>Purchase order line item not found. |
| 409 | `CONCURRENCY_CONFLICT` | Scans on this purchase order changed while the receipt was being confirmed. Please reload the board and confirm again. |
| 409 | `PACKAGE_NOT_EXPECTED` | Package {PackageNumber} changed status after scanning. |
| 422 | `EXCEEDS_ORDERED` | Receiving {quantity} {MaterialCode} exceeds ordered quantity: already received {ReceivedQuantity} of {OrderedQuantity}. |
| 422 | `NOTHING_RECEIVED` | —<br>This purchase order has no goods receipt to close against. |
| 422 | `PO_NOT_RECEIVABLE` | Purchase order {PONumber} is in '{Status}' status and cannot receive goods yet. Only purchase orders sent to the supplier can be received. |
| 422 | `REASON_REQUIRED` | Every short line needs a shortage reason before the purchase order can be closed. |

Phát event: `warehouse.purchase-order.received`.

Ghi audit: `ConfirmReceiving`.

#### POST /api/receiving/{purchaseOrderId}/discrepancies

Ghi nhận hàng hỏng / từ chối chất lượng khi nhận PO (không cộng tồn khả dụng).

`RecordReceivingDiscrepancyRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `sourceDetailId` | `int?` | Không | — |
| `materialId` | `int` | Có | — |
| `packageId` | `int?` | Không | — |
| `expectedQuantity` | `decimal` | Có | — |
| `acceptedQuantity` | `decimal` | Có | — |
| `rejectedQuantity` | `decimal` | Có | — |
| `damagedQuantity` | `decimal` | Có | — |
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Purchase order not found. |
| 422 | `PACKAGE_WRONG_MATERIAL` | The material for this discrepancy does not belong to this purchase order. |
| 422 | `PO_NOT_RECEIVABLE` | Purchase order {PONumber} is in '{Status}' status and cannot record receiving discrepancies. |
| 422 | `REASON_REQUIRED` | Reason for discrepancy / damaged goods is required. |
| 422 | `VALIDATION_FAILED` | Quantities cannot be negative.<br>Enter at least one discrepancy value (Damaged, Rejected, or Shortage vs. expected). |

Ghi audit: `ReceivingDiscrepancy`.

#### GET /api/inbound-requests/{id}/packages

Kiện của một phiếu nhập

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department. |
| 403 | `FORBIDDEN` | You do not have permission to view another user's draft.<br>GPS can only view inbound requests that have been sent to the supplier.<br>You do not have permission to view unsubmitted drafts.<br>Warehouse staff can only view requests sent to suppliers. |
| 403 | `NOT_REQUEST_OWNER` | You can only view inbound requests that you created. |

#### POST /api/inbound-requests/{id}/receive

Chốt một đợt nhận của phiếu nhập

`ConfirmInboundReceiveInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `receiptDate` | `DateOnly?` | Không | — |
| `binId` | `int?` | Không | — |
| `notes` | `string?` | Không | — |
| `lines` | `IReadOnlyList<ConfirmInboundReceiveLineInput>?` | Không | — |
| `closeShort` | `bool` | Không | — |

`ConfirmInboundReceiveLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `detailId` | `int` | Có | — |
| `receivedQuantity` | `decimal` | Có | — |
| `rejectedQuantity` | `decimal` | Không | — |
| `damagedQuantity` | `decimal` | Không | — |
| `discrepancyReason` | `string?` | Không | — |
| `shortageReasonId` | `int?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Inbound request not found.<br>Không tìm thấy bản ghi |
| 409 | `ALREADY_ISSUED` | Receiving has already been completed for this inbound request.<br>Receiving was just confirmed by another user. |
| 409 | `CONCURRENCY_CONFLICT` | {MaterialCode}: the quantity received was just updated by another user and this entry would exceed the requested amount. Please reload. |
| 422 | `EXCEEDS_REQUESTED` | {MaterialCode}: cumulative accepted + damaged/rejected quantity ({batchProcessed}) exceeds requested quantity ({RequestedQuantity}). |
| 422 | `INVALID_STATUS_TRANSITION` | Only requests sent to supplier (Sent / PartiallyReceived) can be confirmed for receiving. |
| 422 | `REASON_REQUIRED` | Every line still short needs a shortage reason before the inbound request can be closed. |
| 422 | `VALIDATION_FAILED` | Received, damaged, and rejected quantities cannot be negative.<br>Please enter at least one received, damaged, or rejected quantity greater than 0.<br>Shortage reason {Code} is no longer in use.<br>Shortage reason {Code} does not apply to receiving.<br>Selected bin does not belong to the chosen warehouse. |

Phát event: `warehouse.inbound-request.received`.

Ghi audit: `ConfirmReceiving`.

#### POST /api/inbound-requests/{id}/discrepancies

Ghi sai lệch cho phiếu nhập

`RecordReceivingDiscrepancyRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `sourceDetailId` | `int?` | Không | — |
| `materialId` | `int` | Có | — |
| `packageId` | `int?` | Không | — |
| `expectedQuantity` | `decimal` | Có | — |
| `acceptedQuantity` | `decimal` | Có | — |
| `rejectedQuantity` | `decimal` | Có | — |
| `damagedQuantity` | `decimal` | Có | — |
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Inbound request not found. |
| 422 | `INVALID_STATUS_TRANSITION` | Discrepancies can only be recorded for inbound requests sent to the supplier. |
| 422 | `PACKAGE_WRONG_MATERIAL` | The material for this discrepancy does not belong to this inbound request. |
| 422 | `REASON_REQUIRED` | Reason for discrepancy / damaged goods is required. |
| 422 | `VALIDATION_FAILED` | Quantities cannot be negative.<br>Enter at least one discrepancy value (Damaged, Rejected, or Shortage vs. expected). |

Ghi audit: `ReceivingDiscrepancy`.

#### GET /api/goods-receipts/{id}

Chi tiết một phiếu nhận hàng (Header + Details theo lô + Kiện QR đã quét).

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Goods receipt not found. |

<!-- AUTO:END api Warehouse Receiving ReceivingDocuments GoodsReceipts -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Procurement InboundRequests InboundRequestDetails InboundApprovals -->

Database `MMS_Procurement`.

### `InboundRequests`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `RequestNumber` | `NVARCHAR(32)` | Không | — | — |
| `InboundType` | `NVARCHAR(24)` | Không | — | — |
| `RequesterUserId` | `INT` | Không | — | — |
| `DepartmentId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `SupplierId` | `INT` | Có | — | — |
| `ReferencePoNumber` | `NVARCHAR(32)` | Có | — | — |
| `RequestDate` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `ExpectedDate` | `DATE` | Có | — | — |
| `Purpose` | `NVARCHAR(500)` | Không | — | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `ApprovalStatus` | `NVARCHAR(24)` | Không | `N'Draft'` | — |
| `ReceivingStatus` | `NVARCHAR(24)` | Không | `N'NotStarted'` | — |
| `TotalQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `SubmittedAt` | `DATETIME2(3)` | Có | — | — |
| `CompletedAt` | `DATETIME2(3)` | Có | — | — |
| `ReceivedByUserId` | `INT` | Có | — | — |
| `ClosingReason` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `PurchaseOrderId` | `INT` | Có | — | — |
| `SentAt` | `DATETIME2(3)` | Có | — | — |
| `SentByUserId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_InboundRequests_Number] UNIQUE NONCLUSTERED ([RequestNumber])`
- `CONSTRAINT [CK_InboundRequests_ReceivingStatus] CHECK ([ReceivingStatus]=N'Completed' OR [ReceivingStatus]=N'PartiallyReceived' OR [ReceivingStatus]=N'NotStarted')`
- `CONSTRAINT [CK_InboundRequests_Type] CHECK ([InboundType]=N'Other' OR [InboundType]=N'PurchaseOrder' OR [InboundType]=N'EmergencyPurchase' OR [InboundType]=N'Sample' OR [InboundType]=N'ReturnFromProduction')`
- `CONSTRAINT [CK_InboundRequests_ApprovalStatus] CHECK ([ApprovalStatus]=N'Cancelled' OR [ApprovalStatus]=N'CancelRequested' OR [ApprovalStatus]=N'Completed' OR [ApprovalStatus]=N'PartiallyReceived' OR [ApprovalStatus]=N'Sent' OR [ApprovalStatus]=N'Submitted' OR [ApprovalStatus]=N'Draft')`
- `CONSTRAINT [FK_InboundRequests_PurchaseOrder] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[PurchaseOrders] ([Id])`

### `InboundRequestDetails`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `InboundRequestId` | `INT` | Không | — | — |
| `LineNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `RequestedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `ReceivedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `UnitCost` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `LineAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `PackingRequired` | `BIT` | Không | `(0)` | — |
| `MasterMaterialSize` | `DECIMAL(18,4)` | Không | `(1)` | — |
| `LotId` | `INT` | Có | — | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `RejectedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `DamagedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `WarehouseId` | `INT` | Có | — | — |
| `BinId` | `INT` | Có | — | — |
| `ShortageReasonId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_InboundRequestDetails_Qty] CHECK ([RequestedQuantity]>(0))`
- `CONSTRAINT [FK_InboundRequestDetails_Req] FOREIGN KEY ([InboundRequestId]) REFERENCES dbo.[InboundRequests] ([Id]) ON DELETE CASCADE`
- `CREATE INDEX [IX_InboundRequestDetails_Req] ON dbo.[InboundRequestDetails] ([InboundRequestId])`

### `InboundApprovals`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `InboundRequestId` | `INT` | Không | — | — |
| `ApprovalLevel` | `NVARCHAR(16)` | Không | — | — |
| `ApproverUserId` | `INT` | Không | — | — |
| `ApproverUserName` | `NVARCHAR(64)` | Không | — | — |
| `Decision` | `NVARCHAR(16)` | Không | — | — |
| `Comment` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [FK_InboundApprovals_Req] FOREIGN KEY ([InboundRequestId]) REFERENCES dbo.[InboundRequests] ([Id]) ON DELETE CASCADE`

<!-- AUTO:END tables Procurement InboundRequests InboundRequestDetails InboundApprovals -->
<!-- AUTO:BEGIN tables Warehouse ReceivingOrders ReceivingOrderLines InboundOrders InboundOrderLines ReceivingScans GoodsReceipts GoodsReceiptDetails ReceivingDiscrepancies CancelledReceivings -->

Database `MMS_Warehouse`.

### `ReceivingOrders`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | — |
| `PONumber` | `NVARCHAR(32)` | Không | — | — |
| `SupplierName` | `NVARCHAR(200)` | Không | — | — |
| `SupplierCode` | `NVARCHAR(32)` | Có | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `OrderDate` | `DATE` | Không | — | — |
| `ExpectedDate` | `DATE` | Có | — | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Draft'` | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `CancelReason` | `NVARCHAR(500)` | Có | — | — |
| `CreatedByUserId` | `INT` | Không | — | — |
| `SubmittedAt` | `DATETIME2(3)` | Có | — | — |
| `SentAt` | `DATETIME2(3)` | Có | — | — |
| `CompletedAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `SupplierId` | `INT` | Có | — | — |
| `SupplierEmail` | `NVARCHAR(200)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_PurchaseOrders_Number] UNIQUE NONCLUSTERED ([PONumber])`
- `CONSTRAINT [CK_PurchaseOrders_Status] CHECK ([Status]=N'Cancelled' OR [Status]=N'Completed' OR [Status]=N'PartiallyReceived' OR [Status]=N'Sent' OR [Status]=N'Submitted' OR [Status]=N'Draft')`
- `CONSTRAINT [CK_PurchaseOrders_Total] CHECK ([TotalAmount]>=(0))`
- `CONSTRAINT [CK_PurchaseOrders_Dates] CHECK ([ExpectedDate] IS NULL OR [ExpectedDate]>=[OrderDate])`
- `CREATE INDEX [IX_PurchaseOrders_Status] ON dbo.[ReceivingOrders] ([Status], [OrderDate] DESC)`
- `CREATE INDEX [IX_PurchaseOrders_Warehouse] ON dbo.[ReceivingOrders] ([WarehouseId], [Status])`

### `ReceivingOrderLines`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | — |
| `PurchaseOrderId` | `INT` | Không | — | — |
| `LineNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `OrderedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `ReceivedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `UnitPrice` | `DECIMAL(18,2)` | Không | — | — |
| `LineAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `PackingRequired` | `BIT` | Không | `(0)` | — |
| `MasterMaterialSize` | `DECIMAL(18,4)` | Không | `(1)` | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `ShortageReasonId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_PurchaseOrderDetails_Material] UNIQUE NONCLUSTERED ([PurchaseOrderId], [MaterialId])`
- `CONSTRAINT [UQ_PurchaseOrderDetails_Line] UNIQUE NONCLUSTERED ([PurchaseOrderId], [LineNumber])`
- `CONSTRAINT [CK_PurchaseOrderDetails_Ordered] CHECK ([OrderedQuantity]>(0))`
- `CONSTRAINT [CK_PurchaseOrderDetails_Received] CHECK ([ReceivedQuantity]>=(0))`
- `CONSTRAINT [CK_PurchaseOrderDetails_NotOver] CHECK ([ReceivedQuantity]<=[OrderedQuantity])`
- `CONSTRAINT [CK_PurchaseOrderDetails_UnitPrice] CHECK ([UnitPrice]>=(0))`
- `CONSTRAINT [CK_PurchaseOrderDetails_Size] CHECK ([MasterMaterialSize]>(0))`
- `CONSTRAINT [FK_PurchaseOrderDetails_PO] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[ReceivingOrders] ([Id]) ON DELETE CASCADE`
- `CREATE INDEX [IX_PurchaseOrderDetails_PO] ON dbo.[ReceivingOrderLines] ([PurchaseOrderId])`
- `CREATE INDEX [IX_PurchaseOrderDetails_Material] ON dbo.[ReceivingOrderLines] ([MaterialId])`

### `InboundOrders`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | — |
| `RequestNumber` | `NVARCHAR(32)` | Không | — | — |
| `InboundType` | `NVARCHAR(24)` | Không | — | — |
| `RequesterUserId` | `INT` | Không | — | — |
| `DepartmentId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `SupplierId` | `INT` | Có | — | — |
| `ReferencePoNumber` | `NVARCHAR(32)` | Có | — | — |
| `RequestDate` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `ExpectedDate` | `DATE` | Có | — | — |
| `Purpose` | `NVARCHAR(500)` | Không | — | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `ApprovalStatus` | `NVARCHAR(24)` | Không | `N'Draft'` | — |
| `ReceivingStatus` | `NVARCHAR(24)` | Không | `N'NotStarted'` | — |
| `TotalQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `SubmittedAt` | `DATETIME2(3)` | Có | — | — |
| `CompletedAt` | `DATETIME2(3)` | Có | — | — |
| `ReceivedByUserId` | `INT` | Có | — | — |
| `ClosingReason` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `PurchaseOrderId` | `INT` | Có | — | — |
| `SentAt` | `DATETIME2(3)` | Có | — | — |
| `SentByUserId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_InboundRequests_Number] UNIQUE NONCLUSTERED ([RequestNumber])`
- `CONSTRAINT [CK_InboundRequests_ReceivingStatus] CHECK ([ReceivingStatus]=N'Completed' OR [ReceivingStatus]=N'PartiallyReceived' OR [ReceivingStatus]=N'NotStarted')`
- `CONSTRAINT [CK_InboundRequests_Type] CHECK ([InboundType]=N'Other' OR [InboundType]=N'PurchaseOrder' OR [InboundType]=N'EmergencyPurchase' OR [InboundType]=N'Sample' OR [InboundType]=N'ReturnFromProduction')`
- `CONSTRAINT [CK_InboundRequests_ApprovalStatus] CHECK ([ApprovalStatus]=N'Cancelled' OR [ApprovalStatus]=N'Completed' OR [ApprovalStatus]=N'PartiallyReceived' OR [ApprovalStatus]=N'Sent' OR [ApprovalStatus]=N'Submitted' OR [ApprovalStatus]=N'Draft')`

### `InboundOrderLines`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | — |
| `InboundRequestId` | `INT` | Không | — | — |
| `LineNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `RequestedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `ReceivedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `UnitCost` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `LineAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `PackingRequired` | `BIT` | Không | `(0)` | — |
| `MasterMaterialSize` | `DECIMAL(18,4)` | Không | `(1)` | — |
| `LotId` | `INT` | Có | — | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `RejectedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `DamagedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `WarehouseId` | `INT` | Có | — | — |
| `BinId` | `INT` | Có | — | — |
| `ShortageReasonId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_InboundRequestDetails_Qty] CHECK ([RequestedQuantity]>(0))`
- `CONSTRAINT [FK_InboundRequestDetails_Req] FOREIGN KEY ([InboundRequestId]) REFERENCES dbo.[InboundOrders] ([Id]) ON DELETE CASCADE`
- `CONSTRAINT [FK_InboundRequestDetails_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])`
- `CREATE INDEX [IX_InboundRequestDetails_Req] ON dbo.[InboundOrderLines] ([InboundRequestId])`

### `ReceivingScans`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PurchaseOrderId` | `INT` | Không | — | — |
| `PurchaseOrderDetailId` | `INT` | Không | — | — |
| `ScanId` | `UNIQUEIDENTIFIER` | Không | — | — |
| `ScanType` | `NVARCHAR(16)` | Không | — | — |
| `PackageId` | `INT` | Có | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `Quantity` | `DECIMAL(18,4)` | Không | — | — |
| `GoodsReceiptId` | `INT` | Có | — | — |
| `ScannedByUserId` | `INT` | Không | — | — |
| `DeviceId` | `NVARCHAR(64)` | Có | — | — |
| `ClientScannedAt` | `DATETIME2(3)` | Có | — | — |
| `VoidedAt` | `DATETIME2(3)` | Có | — | — |
| `VoidedByUserId` | `INT` | Có | — | — |
| `VoidReason` | `NVARCHAR(500)` | Có | — | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_ReceivingScans_ScanId] UNIQUE NONCLUSTERED ([ScanId])`
- `CONSTRAINT [CK_ReceivingScans_Quantity] CHECK ([Quantity]>(0))`
- `CONSTRAINT [CK_ReceivingScans_Type] CHECK ([ScanType]=N'Loose' OR [ScanType]=N'Package')`
- `CONSTRAINT [CK_ReceivingScans_PackagePair] CHECK ([ScanType]=N'Package' AND [PackageId] IS NOT NULL OR [ScanType]=N'Loose' AND [PackageId] IS NULL)`
- `CONSTRAINT [CK_ReceivingScans_VoidPair] CHECK ([VoidedAt] IS NULL AND [VoidedByUserId] IS NULL OR [VoidedAt] IS NOT NULL AND [VoidedByUserId] IS NOT NULL)`
- `CONSTRAINT [FK_ReceivingScans_PO] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[ReceivingOrders] ([Id])`
- `CONSTRAINT [FK_ReceivingScans_PODetail] FOREIGN KEY ([PurchaseOrderDetailId]) REFERENCES dbo.[ReceivingOrderLines] ([Id])`
- `CONSTRAINT [FK_ReceivingScans_Package] FOREIGN KEY ([PackageId]) REFERENCES dbo.[Packages] ([Id])`
- `CONSTRAINT [FK_ReceivingScans_Receipt] FOREIGN KEY ([GoodsReceiptId]) REFERENCES dbo.[GoodsReceipts] ([Id])`
- `CREATE INDEX [IX_ReceivingScans_PO] ON dbo.[ReceivingScans] ([PurchaseOrderId], [Id])`
- `CREATE UNIQUE INDEX [UX_ReceivingScans_Package] ON dbo.[ReceivingScans] ([PackageId]) WHERE ([PackageId] IS NOT NULL AND [VoidedAt] IS NULL)`

### `GoodsReceipts`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `ReceiptNumber` | `NVARCHAR(32)` | Không | — | — |
| `PurchaseOrderId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `ReceivedByUserId` | `INT` | Không | — | — |
| `ReceivedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `ReceiptDate` | `DATE` | Không | — | — |
| `TotalQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `DeviceId` | `NVARCHAR(64)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_GoodsReceipts_Number] UNIQUE NONCLUSTERED ([ReceiptNumber])`
- `CONSTRAINT [CK_GoodsReceipts_Totals] CHECK ([TotalQuantity]>=(0) AND [TotalAmount]>=(0))`
- `CONSTRAINT [FK_GoodsReceipts_PO] FOREIGN KEY ([PurchaseOrderId]) REFERENCES dbo.[ReceivingOrders] ([Id])`
- `CREATE INDEX [IX_GoodsReceipts_PO] ON dbo.[GoodsReceipts] ([PurchaseOrderId], [ReceivedAt] DESC)`

### `GoodsReceiptDetails`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `GoodsReceiptId` | `INT` | Không | — | — |
| `PurchaseOrderDetailId` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `LotId` | `INT` | Không | — | — |
| `Quantity` | `DECIMAL(18,4)` | Không | — | — |
| `UnitCost` | `DECIMAL(18,2)` | Không | — | — |
| `LineAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_GoodsReceiptDetails_Line] UNIQUE NONCLUSTERED ([GoodsReceiptId], [PurchaseOrderDetailId])`
- `CONSTRAINT [CK_GoodsReceiptDetails_Quantity] CHECK ([Quantity]>(0))`
- `CONSTRAINT [CK_GoodsReceiptDetails_UnitCost] CHECK ([UnitCost]>=(0))`
- `CONSTRAINT [FK_GoodsReceiptDetails_Receipt] FOREIGN KEY ([GoodsReceiptId]) REFERENCES dbo.[GoodsReceipts] ([Id]) ON DELETE CASCADE`
- `CONSTRAINT [FK_GoodsReceiptDetails_PODetail] FOREIGN KEY ([PurchaseOrderDetailId]) REFERENCES dbo.[ReceivingOrderLines] ([Id])`
- `CONSTRAINT [FK_GoodsReceiptDetails_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])`
- `CREATE INDEX [IX_GoodsReceiptDetails_Receipt] ON dbo.[GoodsReceiptDetails] ([GoodsReceiptId])`

### `ReceivingDiscrepancies`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `SourceType` | `NVARCHAR(24)` | Không | — | — |
| `SourceId` | `INT` | Không | — | — |
| `SourceNumber` | `NVARCHAR(32)` | Không | — | — |
| `SourceDetailId` | `INT` | Có | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `PackageId` | `INT` | Có | — | — |
| `ExpectedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `AcceptedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `RejectedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `DamagedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `Reason` | `NVARCHAR(500)` | Không | — | — |
| `RecordedByUserId` | `INT` | Không | — | — |
| `DeviceId` | `NVARCHAR(64)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_RecvDisc_Source] CHECK ([SourceType]=N'StockTransfer' OR [SourceType]=N'InboundRequest' OR [SourceType]=N'PurchaseOrder')`
- `CONSTRAINT [CK_RecvDisc_Qty] CHECK ([ExpectedQuantity]>=(0) AND [AcceptedQuantity]>=(0) AND [RejectedQuantity]>=(0) AND [DamagedQuantity]>=(0))`
- `CONSTRAINT [FK_RecvDisc_Package] FOREIGN KEY ([PackageId]) REFERENCES dbo.[Packages] ([Id])`
- `CREATE INDEX [IX_ReceivingDiscrepancies_Source] ON dbo.[ReceivingDiscrepancies] ([SourceType], [SourceId], [CreatedAt] DESC)`

### `CancelledReceivings`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `DocumentType` | `NVARCHAR(24)` | Không | — | — |
| `DocumentId` | `INT` | Không | — | — |

<!-- AUTO:END tables Warehouse ReceivingOrders ReceivingOrderLines InboundOrders InboundOrderLines ReceivingScans GoodsReceipts GoodsReceiptDetails ReceivingDiscrepancies CancelledReceivings -->

## 6. Phụ thuộc và điểm cần biết

- `InboundApprovals` có từ bản cũ, thời phiếu nhập còn phải duyệt hai cấp.
- Kho trả lời ngay khi chốt, còn trạng thái bên Procurement trễ khoảng một giây. Màn hình chờ trạng thái cập nhật rồi mới tải lại danh sách.
- Email và tem QR gửi nhà cung cấp: [12_EMAIL_OUTBOX](12_EMAIL_OUTBOX.md).

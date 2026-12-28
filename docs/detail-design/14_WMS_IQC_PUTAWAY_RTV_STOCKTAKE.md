# 14 — IQC, cất hàng, trả nhà cung cấp, kiểm kê

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Warehouse/MMS.Warehouse.Api`, thư mục `Features/Quality/`, `Features/Stocktakes/`, `Features/VendorReturns/` |
| Màn hình | `frontend/mms-web/src/app/features/inbound/iqc-queue`, `inbound/putaway`, `inbound/vendor-returns`, `warehouse/stocktake` |
| Test | `WarehouseOperationsTests` |

## 1. Phạm vi

Bốn nghiệp vụ trong kho, chung transaction với lô, số dư và sổ.

## 2. Trạng thái

| Phiếu | Trạng thái |
|---|---|
| Phiếu kiểm (`IQC-`) | `Pending`, `InProgress` → `Passed`, `PartiallyPassed`, `Failed` |
| Lệnh cất hàng (`PA-`) | `Pending` → `Completed` |
| Phiếu trả (`RTV-`) | `Draft` → `Approved` → `Dispatched` → `Completed`; hoặc `Cancelled` |
| Phiên kiểm kê (`STK-`) | `Counting` → `PendingApproval` → `Approved`; hoặc `Cancelled` |

## 3. Quy tắc nghiệp vụ

**IQC**

- Tạo phiếu kiểm cho một kiện thì kiện sang `Quarantine`, không xuất được.
- Đạt + loại + hủy không vượt số đem kiểm.
- Có phần đạt thì tự sinh lệnh cất hàng. Trượt hết thì kiện sang `Damaged` và vào bin hàng hỏng.

**Cất hàng**

- Bin đích phải thuộc đúng kho và đang dùng. Xong thì kiện về `Available`.
- Quét lặp cùng `ScanId` không cất hai lần.

**Trả nhà cung cấp**

- Duyệt rồi mới xuất. Xuất trừ lô, số dư và ghi sổ `ReturnToVendor`, đúng một lần dù bấm cùng lúc.
- Hàng còn nằm trong kiện thì dòng trả phải chỉ rõ kiện. Trả một phần kiện thì kiện còn lại phần dư.
- Không đủ hàng thì không đổi gì.

**Kiểm kê**

- Mở phiên là chụp số hệ thống của từng lô. Dòng không đếm thì không đổi.
- Duyệt áp *phần chênh lệch*, không ghi đè bằng số đếm, nên hàng xuất nhập trong lúc đếm không bị mất.
- Tồn không giảm xuống dưới phần đang giữ.
- Đếm theo lô nên khi thiếu, hệ thống không biết thùng nào mất; xem `excessPackageLots` để xử lý kiện.

**Lỗi do thủ tục SQL trả về**

<!-- AUTO:BEGIN throws Warehouse Iqc PutAway VendorReturns Stocktakes Packages -->

| Thủ tục | HTTP | Khi nào |
|---|---|---|
| `usp_Packages_Split` | 404 | Package not found. |
| `usp_Packages_Split` | 409 | Only Available packages can be split. |
| `usp_Packages_Split` | 422 | Split quantity must be greater than 0 and less than the package quantity. |
| `usp_Iqc_Create` | 404 | Warehouse not found. |
| `usp_Iqc_Create` | 404 | Material not found. |
| `usp_Iqc_Create` | 409 | The package is not available in this warehouse for this material. |
| `usp_Iqc_Complete` | 404 | IQC inspection not found. |
| `usp_Iqc_Complete` | 409 | IQC inspection has already been completed. |
| `usp_Iqc_Complete` | 422 | Quantities cannot be negative. |
| `usp_Iqc_Complete` | 422 | Sum of Passed + Rejected + Scrap exceeds Inspected quantity. |
| `usp_PutAway_Complete` | 404 | Put-away task not found. |
| `usp_PutAway_Complete` | 409 | Put-away task is already completed or cancelled. |
| `usp_PutAway_Complete` | 422 | Moved quantity must be between 0 and Planned quantity. |
| `usp_PutAway_Complete` | 422 | The target bin does not belong to this warehouse or is inactive. |
| `usp_VendorReturns_Create` | 404 | Warehouse not found. |
| `usp_VendorReturns_Create` | 404 | Supplier not found. |
| `usp_VendorReturns_InsertLine` | 404 | Material not found. |
| `usp_Stocktakes_Create` | 404 | Warehouse not found. |
| `usp_Stocktakes_RecordCount` | 422 | Counted quantity cannot be negative. |
| `usp_VendorReturns_Dispatch` | 404 | Vendor return not found. |
| `usp_VendorReturns_Dispatch` | 409 | Only approved Vendor Returns can be dispatched. |
| `usp_Stocktakes_Approve` | 404 | Stocktake session not found. |
| `usp_Stocktakes_Approve` | 409 | Only sessions in PendingApproval status can be approved. |

<!-- AUTO:END throws Warehouse Iqc PutAway VendorReturns Stocktakes Packages -->

## 4. API

<!-- AUTO:BEGIN api Warehouse Iqc PutAway VendorReturns Stocktakes -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/iqc` | Danh sách phiếu kiểm | `Iqc.View` | `Iqc.View`, `Menu.Iqc`, `Iqc.Inspect` | Admin, GPS, WarehouseStaff, Accounting, PM, WarehouseManager |
| `POST /api/iqc` | Tạo phiếu kiểm; kiện (nếu có) chuyển sang Quarantine | `Iqc.Inspect` | `Iqc.Inspect` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/iqc/{id}/complete` | Ghi kết quả kiểm; phần đạt sinh lệnh cất hàng | `Iqc.Inspect` | `Iqc.Inspect` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/putaway` | Danh sách lệnh cất hàng | `PutAway.View` | `PutAway.View`, `Menu.PutAway`, `PutAway.Operate` | Admin, GPS, WarehouseStaff, Accounting, PM, WarehouseManager |
| `POST /api/putaway/{id}/complete` | Xác nhận đã cất vào bin | `PutAway.Operate` | `PutAway.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/vendor-returns` | Danh sách phiếu trả nhà cung cấp | `VendorReturns.View` | `VendorReturns.View`, `Menu.VendorReturns`, `VendorReturns.Create` | Admin, GPS, WarehouseStaff, Accounting, PM, WarehouseManager |
| `GET /api/vendor-returns/{id}` | Chi tiết phiếu trả | `VendorReturns.View` | `VendorReturns.View`, `Menu.VendorReturns`, `VendorReturns.Create` | Admin, GPS, WarehouseStaff, Accounting, PM, WarehouseManager |
| `POST /api/vendor-returns` | Tạo phiếu trả | `VendorReturns.Create` | `VendorReturns.Create` | Admin, GPS, WarehouseManager |
| `POST /api/vendor-returns/{id}/approve` | Duyệt phiếu trả | `VendorReturns.Approve` | `VendorReturns.Approve` | Admin, GPS, WarehouseManager |
| `POST /api/vendor-returns/{id}/dispatch` | Xuất hàng trả, trừ tồn | `VendorReturns.Dispatch` | `VendorReturns.Dispatch` | Admin, GPS, WarehouseManager |
| `POST /api/vendor-returns/{id}/complete` | Đóng phiếu trả | `VendorReturns.Approve` | `VendorReturns.Approve` | Admin, GPS, WarehouseManager |
| `POST /api/vendor-returns/{id}/cancel` | Hủy phiếu trả | `VendorReturns.Create` | `VendorReturns.Create` | Admin, GPS, WarehouseManager |
| `GET /api/stocktakes` | Danh sách phiên kiểm kê | `Stocktake.View` | `Stocktake.View`, `Menu.Stocktake` | Admin, GPS, Accounting, WarehouseManager |
| `GET /api/stocktakes/{id}` | Chi tiết phiên kèm từng lô | `Stocktake.View` | `Stocktake.View`, `Menu.Stocktake` | Admin, GPS, Accounting, WarehouseManager |
| `POST /api/stocktakes` | Mở phiên, chụp số hệ thống của từng lô | `Stocktake.Count` | `Stocktake.Count` | Admin, GPS, Accounting, WarehouseManager |
| `POST /api/stocktakes/lines/{lineId}/count` | Ghi số đếm của một lô | `Stocktake.Count` | `Stocktake.Count` | Admin, GPS, Accounting, WarehouseManager |
| `POST /api/stocktakes/{id}/submit` | Trình duyệt | `Stocktake.Count` | `Stocktake.Count` | Admin, GPS, Accounting, WarehouseManager |
| `POST /api/stocktakes/{id}/approve` | Duyệt và áp chênh lệch vào tồn | `Stocktake.Approve` | `Stocktake.Approve` | Admin, GPS, Accounting, WarehouseManager |
| `POST /api/stocktakes/{id}/cancel` | Hủy phiên | `Stocktake.Count` | `Stocktake.Count` | Admin, GPS, Accounting, WarehouseManager |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### POST /api/iqc

Tạo phiếu kiểm; kiện (nếu có) chuyển sang Quarantine

`CreateIqcRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `warehouseId` | `int` | Có | `GreaterThan(0)` |
| `materialId` | `int` | Có | `GreaterThan(0)` |
| `inspectedQty` | `decimal` | Có | `GreaterThan(0)` |
| `inboundRequestId` | `int?` | Không | — |
| `purchaseOrderId` | `int?` | Không | — |
| `lotId` | `int?` | Không | — |
| `packageId` | `int?` | Không | — |
| `notes` | `string?` | Không | `MaximumLength(1000)` |

Ghi audit: `Create`.

#### POST /api/iqc/{id}/complete

Ghi kết quả kiểm; phần đạt sinh lệnh cất hàng

`CompleteIqcRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `passedQty` | `decimal` | Có | `GreaterThanOrEqualTo(0)` |
| `rejectedQty` | `decimal` | Có | `GreaterThanOrEqualTo(0)` |
| `scrapQty` | `decimal` | Có | `GreaterThanOrEqualTo(0)` |
| `defectReason` | `string?` | Không | `MaximumLength(500)` |
| `notes` | `string?` | Không | `MaximumLength(1000)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is closed; no additional inventory transactions can be posted to this period. |

Ghi audit: `IqcComplete`.

#### POST /api/putaway/{id}/complete

Xác nhận đã cất vào bin

`CompletePutAwayRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `toBinId` | `int` | Có | `GreaterThan(0)` |
| `movedQty` | `decimal` | Có | `GreaterThan(0)` |
| `scanId` | `Guid?` | Không | — |
| `notes` | `string?` | Không | `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is closed; no additional inventory transactions can be posted to this period. |

Ghi audit: `PutAwayComplete`.

#### GET /api/vendor-returns/{id}

Chi tiết phiếu trả

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Vendor return not found. |

#### POST /api/vendor-returns

Tạo phiếu trả

`CreateVendorReturnInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `supplierId` | `int` | Có | `GreaterThan(0)` |
| `warehouseId` | `int` | Có | `GreaterThan(0)` |
| `reason` | `string` | Có | `NotEmpty()`, `MaximumLength(500)` |
| `sourceInboundRequestId` | `int?` | Không | — |
| `sourceIqcId` | `int?` | Không | — |
| `notes` | `string?` | Không | `MaximumLength(1000)` |
| `lines` | `IReadOnlyList<CreateVendorReturnLineInput>?` | Không | `SetValidator(new CreateVendorReturnLineInputValidator())`, `When(x => x.Lines is { Count: > 0 })` |

`CreateVendorReturnLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | `GreaterThan(0)` |
| `returnQuantity` | `decimal` | Có | `GreaterThan(0)` |
| `unitCost` | `decimal` | Không | `GreaterThanOrEqualTo(0)` |
| `lotId` | `int?` | Không | — |
| `packageId` | `int?` | Không | — |
| `fromBinId` | `int?` | Không | — |
| `reason` | `string?` | Không | `MaximumLength(500)` |

Ghi audit: `Create`.

#### POST /api/vendor-returns/{id}/approve

Duyệt phiếu trả

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Vendor return not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Vendor return {ReturnNumber} is {Status} and cannot be {action}. |

Ghi audit: `Approve`.

#### POST /api/vendor-returns/{id}/dispatch

Xuất hàng trả, trừ tồn

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Package not found. |
| 409 | `CONFLICT` | Package {PackageNumber} ({Status}, {Quantity}) cannot cover this return line. |
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is closed; no additional inventory transactions can be posted to this period. |
| 422 | `VALIDATION_FAILED` | A vendor return without lines cannot be dispatched. |

Ghi audit: `VendorReturnDispatch`.

#### POST /api/vendor-returns/{id}/complete

Đóng phiếu trả

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Vendor return not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Vendor return {ReturnNumber} is {Status} and cannot be {action}. |

Ghi audit: `VendorReturnComplete`.

#### POST /api/vendor-returns/{id}/cancel

Hủy phiếu trả

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Vendor return not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Vendor return {ReturnNumber} is {Status} and cannot be {action}. |

Ghi audit: `Cancel`.

#### GET /api/stocktakes/{id}

Chi tiết phiên kèm từng lô

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Stocktake session not found. |

#### POST /api/stocktakes

Mở phiên, chụp số hệ thống của từng lô

`CreateStocktakeRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `warehouseId` | `int` | Có | `GreaterThan(0)` |
| `zoneCode` | `string?` | Không | `MaximumLength(32)` |
| `countType` | `string` | Không | `NotEmpty()`, `Must(t => AllowedTypes.Contains(t, StringComparer.OrdinalIgnoreCase))` |
| `freezeInventory` | `bool` | Không | — |
| `notes` | `string?` | Không | `MaximumLength(1000)` |

Ghi audit: `Create`.

#### POST /api/stocktakes/lines/{lineId}/count

Ghi số đếm của một lô

`RecordStocktakeCountRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `countedQty` | `decimal` | Có | `GreaterThanOrEqualTo(0)` |
| `adjustmentReason` | `string?` | Không | `MaximumLength(500)` |
| `scanId` | `Guid?` | Không | — |

Ghi audit: `StocktakeCount`.

#### POST /api/stocktakes/{id}/submit

Trình duyệt

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Stocktake session not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Stocktake session {SessionNumber} is {Status} and cannot be {action}. |

Ghi audit: `Submit`.

#### POST /api/stocktakes/{id}/approve

Duyệt và áp chênh lệch vào tồn

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is closed; no additional inventory transactions can be posted to this period. |

Ghi audit: `StocktakeApprove`.

#### POST /api/stocktakes/{id}/cancel

Hủy phiên

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Stocktake session not found. |
| 409 | `INVALID_STATUS_TRANSITION` | Stocktake session {SessionNumber} is {Status} and cannot be {action}. |

Ghi audit: `Cancel`.

<!-- AUTO:END api Warehouse Iqc PutAway VendorReturns Stocktakes -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Warehouse IqcInspections PutAwayTasks VendorReturns VendorReturnDetails StocktakeSessions StocktakeLines -->

Database `MMS_Warehouse`.

### `IqcInspections`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `InspectionNumber` | `NVARCHAR(32)` | Không | — | — |
| `InboundRequestId` | `INT` | Có | — | — |
| `PurchaseOrderId` | `INT` | Có | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `LotId` | `INT` | Có | — | — |
| `PackageId` | `INT` | Có | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `InspectedQty` | `DECIMAL(18,4)` | Không | — | — |
| `PassedQty` | `DECIMAL(18,4)` | Không | `0` | — |
| `RejectedQty` | `DECIMAL(18,4)` | Không | `0` | — |
| `ScrapQty` | `DECIMAL(18,4)` | Không | `0` | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Pending'` | — |
| `DefectReason` | `NVARCHAR(500)` | Có | — | — |
| `InspectorUserId` | `INT` | Có | — | — |
| `InspectedAt` | `DATETIME2(3)` | Có | — | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `CreatedByUserId` | `INT` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `SYSUTCDATETIME()` | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT UQ_IqcInspections_Number UNIQUE (InspectionNumber)`
- `CONSTRAINT FK_Iqc_Lot FOREIGN KEY (LotId) REFERENCES dbo.InventoryLots(Id)`
- `CONSTRAINT FK_Iqc_Package FOREIGN KEY (PackageId) REFERENCES dbo.Packages(Id)`
- `CONSTRAINT CK_Iqc_Status CHECK (Status IN (N'Pending', N'InProgress', N'Passed', N'PartiallyPassed', N'Failed'))`
- `CONSTRAINT CK_Iqc_Qty CHECK (InspectedQty > 0 AND PassedQty >= 0 AND RejectedQty >= 0 AND ScrapQty >= 0)`
- `CREATE INDEX IX_Iqc_Status_Wh ON dbo.IqcInspections (Status, WarehouseId, CreatedAt DESC)`

### `PutAwayTasks`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `TaskNumber` | `NVARCHAR(32)` | Không | — | — |
| `IqcInspectionId` | `INT` | Có | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `LotId` | `INT` | Có | — | — |
| `PackageId` | `INT` | Có | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `FromBinId` | `INT` | Có | — | — |
| `ToBinId` | `INT` | Có | — | — |
| `PlannedQty` | `DECIMAL(18,4)` | Không | — | — |
| `MovedQty` | `DECIMAL(18,4)` | Không | `0` | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Pending'` | — |
| `AssignedUserId` | `INT` | Có | — | — |
| `CompletedById` | `INT` | Có | — | — |
| `ScanId` | `UNIQUEIDENTIFIER` | Có | — | — |
| `Notes` | `NVARCHAR(500)` | Có | — | — |
| `CompletedAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `SYSUTCDATETIME()` | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT UQ_PutAwayTasks_Number UNIQUE (TaskNumber)`
- `CONSTRAINT FK_PutAway_Iqc FOREIGN KEY (IqcInspectionId) REFERENCES dbo.IqcInspections(Id)`
- `CONSTRAINT FK_PutAway_Lot FOREIGN KEY (LotId) REFERENCES dbo.InventoryLots(Id)`
- `CONSTRAINT FK_PutAway_Package FOREIGN KEY (PackageId) REFERENCES dbo.Packages(Id)`
- `CONSTRAINT CK_PutAway_Status CHECK (Status IN (N'Pending', N'Completed', N'Cancelled'))`
- `CONSTRAINT CK_PutAway_Qty CHECK (PlannedQty > 0 AND MovedQty >= 0)`
- `CREATE INDEX IX_PutAway_Status_Wh ON dbo.PutAwayTasks (Status, WarehouseId, CreatedAt DESC)`
- `CREATE UNIQUE INDEX UX_PutAway_ScanId ON dbo.PutAwayTasks (ScanId) WHERE ScanId IS NOT NULL`

### `VendorReturns`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `ReturnNumber` | `NVARCHAR(32)` | Không | — | — |
| `SupplierId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `SourceInboundRequestId` | `INT` | Có | — | — |
| `SourceIqcId` | `INT` | Có | — | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Draft'` | — |
| `Reason` | `NVARCHAR(500)` | Không | — | — |
| `TotalQuantity` | `DECIMAL(18,4)` | Không | `0` | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | `0` | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `CreatedByUserId` | `INT` | Không | — | — |
| `ApprovedByUserId` | `INT` | Có | — | — |
| `ApprovedAt` | `DATETIME2(3)` | Có | — | — |
| `DispatchedByUserId` | `INT` | Có | — | — |
| `DispatchedAt` | `DATETIME2(3)` | Có | — | — |
| `CompletedAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `SYSUTCDATETIME()` | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT UQ_VendorReturns_Number UNIQUE (ReturnNumber)`
- `CONSTRAINT FK_RTV_Iqc FOREIGN KEY (SourceIqcId) REFERENCES dbo.IqcInspections(Id)`
- `CONSTRAINT CK_RTV_Status CHECK (Status IN (N'Draft', N'Approved', N'Dispatched', N'Completed', N'Cancelled'))`
- `CREATE INDEX IX_VendorReturns_Status ON dbo.VendorReturns (Status, CreatedAt DESC)`

### `VendorReturnDetails`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `VendorReturnId` | `INT` | Không | — | — |
| `LineNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `LotId` | `INT` | Có | — | — |
| `PackageId` | `INT` | Có | — | — |
| `FromBinId` | `INT` | Có | — | — |
| `ReturnQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `UnitCost` | `DECIMAL(18,2)` | Không | `0` | — |
| `LineAmount` | `DECIMAL(18,2)` | Không | `0` | — |
| `Reason` | `NVARCHAR(500)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT FK_RTVD_Header FOREIGN KEY (VendorReturnId) REFERENCES dbo.VendorReturns(Id) ON DELETE CASCADE`
- `CONSTRAINT FK_RTVD_Lot FOREIGN KEY (LotId) REFERENCES dbo.InventoryLots(Id)`
- `CONSTRAINT FK_RTVD_Package FOREIGN KEY (PackageId) REFERENCES dbo.Packages(Id)`
- `CONSTRAINT CK_RTVD_Qty CHECK (ReturnQuantity > 0)`
- `CREATE INDEX IX_VendorReturnDetails_Header ON dbo.VendorReturnDetails (VendorReturnId)`

### `StocktakeSessions`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `SessionNumber` | `NVARCHAR(32)` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `ZoneCode` | `NVARCHAR(32)` | Có | — | — |
| `CountType` | `NVARCHAR(24)` | Không | `N'CycleCount'` | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Counting'` | — |
| `FreezeInventory` | `BIT` | Không | `0` | — |
| `SnapshotAt` | `DATETIME2(3)` | Không | `SYSUTCDATETIME()` | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `CreatedByUserId` | `INT` | Không | — | — |
| `ApprovedByUserId` | `INT` | Có | — | — |
| `ApprovedAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `SYSUTCDATETIME()` | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT UQ_StocktakeSessions_Number UNIQUE (SessionNumber)`
- `CONSTRAINT CK_Stocktake_Type CHECK (CountType IN (N'CycleCount', N'FullStocktake'))`
- `CONSTRAINT CK_Stocktake_Status CHECK (Status IN (N'Draft', N'Counting', N'PendingApproval', N'Approved', N'Cancelled'))`
- `CREATE INDEX IX_Stocktake_Status ON dbo.StocktakeSessions (Status, CreatedAt DESC)`

### `StocktakeLines`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `SessionId` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `LotId` | `INT` | Có | — | — |
| `BinId` | `INT` | Có | — | — |
| `SystemQty` | `DECIMAL(18,4)` | Không | — | — |
| `CountedQty` | `DECIMAL(18,4)` | Có | — | — |
| `VarianceQty` | `AS (CASE WHEN CountedQty IS NULL THEN NULL ELSE CountedQty - SystemQty END) PERSISTED` | Không | — | — |
| `AdjustmentReason` | `NVARCHAR(500)` | Có | — | — |
| `CountedByUserId` | `INT` | Có | — | — |
| `CountedAt` | `DATETIME2(3)` | Có | — | — |
| `ScanId` | `UNIQUEIDENTIFIER` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT FK_StocktakeLines_Session FOREIGN KEY (SessionId) REFERENCES dbo.StocktakeSessions(Id) ON DELETE CASCADE`
- `CONSTRAINT FK_StocktakeLines_Lot FOREIGN KEY (LotId) REFERENCES dbo.InventoryLots(Id)`
- `CREATE INDEX IX_StocktakeLines_Session ON dbo.StocktakeLines (SessionId)`

<!-- AUTO:END tables Warehouse IqcInspections PutAwayTasks VendorReturns VendorReturnDetails StocktakeSessions StocktakeLines -->

## 6. Phụ thuộc và điểm cần biết

- Giao diện chưa có nút tạo phiếu kiểm và phiếu trả; hiện phải gọi API. *Cần nghiệp vụ xác nhận.*
- `FreezeInventory` của phiên kiểm kê chỉ được lưu, chưa chặn xuất nhập.
- Bản cũ duyệt kiểm kê không cập nhật số dư và sổ, và xuất trả không trừ tồn; bản microservice đã sửa cả hai.

# 11 — Đối chiếu SAP và kỳ kế toán

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Warehouse/MMS.Warehouse.Api`, thư mục `Features/Sap/` |
| Màn hình | `frontend/mms-web/src/app/features/system/sap` |
| Test | `NotificationAndReportingTests` (bổ sung ngân sách), `BusinessRuleTests` FIN-02 tới FIN-04 |

## 1. Phạm vi

So số nhập, xuất và giá trị của SAP với sổ kho theo từng kỳ, xử lý phần lệch rồi đóng kỳ. Nằm trong Warehouse vì đóng kỳ phải chung transaction với sổ kho.

## 2. Trạng thái

| Đối tượng | Trạng thái |
|---|---|
| Kỳ | `Open`, `Closed` |
| Lần nạp | `Rejected` (không dòng nào hợp lệ), `Validated`, `Reconciled` |
| Kết quả từng vật tư | `Matched`, `QuantityMismatch`, `PriceDifference`, `BudgetDifference`, `MissingInSap`, `MissingInMms` |
| Điều chỉnh | `BudgetTopUp`, `PriceCorrection`, `QuantityNote` |

## 3. Quy tắc nghiệp vụ

**Nạp file**

- Nhận `.xlsx`, `.csv`, `.txt`. Tiêu đề phải có `MaterialCode`, `QuantityIn`, `QuantityOut`, `Amount`.
- Dòng sai được giữ lại kèm số dòng và lý do; các dòng đúng vẫn dùng được.

**Đối chiếu**

- So theo vật tư, không theo từng kho.
- Dung sai đặt theo kỳ. Mặc định: số lượng 0; giá trị là số lớn hơn giữa 0,5% và 10.000 đồng.
- Mỗi lần chạy là một lượt mới, không ghi đè lượt trước.

**Đóng kỳ**

- Còn dòng vượt dung sai chưa xử lý thì không đóng được. Kỳ chưa nạp file nào vẫn đóng được, vì đó là lựa chọn của kế toán.
- Kỳ đã đóng thì mọi giao dịch kho có ngày trong kỳ bị chặn với mã `PERIOD_CLOSED`.
- Mở lại phải có lý do. Mỗi lần đóng, mở đều nằm trong lịch sử.

**Bổ sung ngân sách** đi sang Requisition bằng event, xem [03_BUDGET](03_BUDGET.md).

## 4. API

<!-- AUTO:BEGIN api Warehouse Sap -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/sap/periods` | Các kỳ kế toán | `Sap.Read` | `Sap.View` | Admin, Accounting, PM |
| `POST /api/sap/periods` | Mở kỳ mới | `Sap.Write` | `Sap.Write` | Admin, Accounting |
| `POST /api/sap/periods/{periodId}/close` | Đóng kỳ. Chặn nếu còn dòng lệch vượt ngưỡng chưa xử lý. | `Sap.Close` | `Sap.Close` | Admin, Accounting |
| `POST /api/sap/periods/{periodId}/reopen` | Mở lại kỳ đã đóng kèm lý do bắt buộc và lưu lịch sử. | `Sap.Close` | `Sap.Close` | Admin, Accounting |
| `GET /api/sap/periods/histories` | Lịch sử đóng / mở lại kỳ kế toán. | `Sap.Read` | `Sap.View` | Admin, Accounting, PM |
| `GET /api/sap/batches` | Các lần nạp file | `Sap.Read` | `Sap.View` | Admin, Accounting, PM |
| `GET /api/sap/batches/{batchId}` | Chi tiết một lần nạp | `Sap.Read` | `Sap.View` | Admin, Accounting, PM |
| `GET /api/sap/batches/{batchId}/rows` | Các dòng của file; `onlyInvalid=true` để xem riêng dòng hỏng. | `Sap.Read` | `Sap.View` | Admin, Accounting, PM |
| `POST /api/sap/import` | Nạp file SAP dạng .xlsx, .csv hoặc .txt. | `Sap.Write` | `Sap.Write` | Admin, Accounting |
| `POST /api/sap/batches/{batchId}/reconcile` | Chạy một lượt đối chiếu. Gọi lại sau điều chỉnh thì sinh lượt mới. | `Sap.Write` | `Sap.Write` | Admin, Accounting |
| `GET /api/sap/batches/{batchId}/reconciliation` | Kết quả của một lượt; bỏ trống `runNumber` thì lấy lượt gần nhất. | `Sap.Read` | `Sap.View` | Admin, Accounting, PM |
| `GET /api/sap/batches/{batchId}/adjustments` | Các điều chỉnh của lần nạp | `Sap.Read` | `Sap.View` | Admin, Accounting, PM |
| `POST /api/sap/batches/{batchId}/adjustments` | Ghi điều chỉnh cho một vật tư bị lệch | `Sap.Adjust` | `Sap.Adjust` | Admin, Accounting |
| `GET /api/sap/batches/{batchId}/export` | File số liệu MMS để PM tải lên SAP. | `Sap.Read` | `Sap.View` | Admin, Accounting, PM |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### POST /api/sap/periods

Mở kỳ mới

`CreatePeriodRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `year` | `int` | Có | — |
| `month` | `int` | Có | — |
| `quantityTolerance` | `decimal?` | Không | — |
| `amountTolerancePercent` | `decimal?` | Không | — |
| `amountToleranceAbsolute` | `decimal?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 422 | `DUPLICATE_CODE` | Fiscal period {code} already exists. |
| 422 | `VALIDATION_FAILED` | Month must be between 1 and 12.<br>Invalid year. |

Ghi audit: `PeriodOpen`.

#### POST /api/sap/periods/{periodId}/close

Đóng kỳ. Chặn nếu còn dòng lệch vượt ngưỡng chưa xử lý.

`ClosePeriodRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `PERIOD_NOT_FOUND` | Fiscal period not found. |
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is already closed.<br>Fiscal period {PeriodCode} was just closed by another user. |
| 422 | `PERIOD_NOT_READY_TO_CLOSE` | {Count} material(s) have unresolved variances exceeding tolerance: {Take} |

Ghi audit: `PeriodClose`.

#### POST /api/sap/periods/{periodId}/reopen

Mở lại kỳ đã đóng kèm lý do bắt buộc và lưu lịch sử.

`ReopenPeriodRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `PERIOD_NOT_FOUND` | Fiscal period not found. |
| 409 | `PERIOD_ALREADY_OPEN` | Fiscal period {PeriodCode} was just reopened by another user. |
| 422 | `PERIOD_ALREADY_OPEN` | Fiscal period {PeriodCode} is currently open. |
| 422 | `REASON_REQUIRED` | Reason for reopening the fiscal period is required. |

Ghi audit: `PeriodReopen`.

#### GET /api/sap/batches/{batchId}

Chi tiết một lần nạp

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | SAP import batch not found. |

#### POST /api/sap/import

Nạp file SAP dạng .xlsx, .csv hoặc .txt.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `PERIOD_NOT_FOUND` | Fiscal period {periodCode} not found. |
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is closed; additional files cannot be imported. |
| 422 | `BUSINESS_RULE` | — |
| 422 | `PERIOD_NOT_FOUND` | No fiscal period is open for {today}. Please open a period before importing. |
| 422 | `SAP_UNSUPPORTED_FORMAT` | Unsupported file \"{fileName}\". Only .xlsx, .csv, and .txt files are accepted. |

Ghi audit: `SapImport`.

#### POST /api/sap/batches/{batchId}/reconcile

Chạy một lượt đối chiếu. Gọi lại sau điều chỉnh thì sinh lượt mới.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | SAP import batch not found. |
| 422 | `SAP_BATCH_REJECTED` | Batch {BatchNumber} has no valid rows and cannot be reconciled. |

Ghi audit: `SapReconcile`.

#### GET /api/sap/batches/{batchId}/reconciliation

Kết quả của một lượt; bỏ trống `runNumber` thì lấy lượt gần nhất.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | SAP import batch not found. |
| 422 | `SAP_NOT_RECONCILED` | Batch {BatchNumber} has not been reconciled yet. |

#### POST /api/sap/batches/{batchId}/adjustments

Ghi điều chỉnh cho một vật tư bị lệch

`CreateAdjustmentRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | — |
| `adjustmentType` | `string` | Có | — |
| `departmentId` | `int?` | Không | — |
| `budgetPeriodId` | `int?` | Không | — |
| `amount` | `decimal?` | Không | — |
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | This material was not found in the latest reconciliation run.<br>SAP import batch not found. |
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is closed; no adjustments can be posted. |
| 422 | `REASON_REQUIRED` | Adjustment reason is required. |
| 422 | `SAP_NOT_RECONCILED` | Please run reconciliation first before posting adjustments. |
| 422 | `VALIDATION_FAILED` | Unrecognized adjustment type \"{AdjustmentType}\".<br>Budget top-up requires both department and budget period.<br>Top-up amount must be greater than 0. |

Phát event: `warehouse.budget-top-up.approved`.

Ghi audit: `SapAdjust`.

<!-- AUTO:END api Warehouse Sap -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Warehouse FiscalPeriods FiscalPeriodHistories SAPImportBatches SAPImportDetails ReconciliationResults AccountingAdjustments -->

Database `MMS_Warehouse`.

### `FiscalPeriods`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PeriodCode` | `CHAR(7)` | Không | — | — |
| `Year` | `INT` | Không | — | — |
| `Month` | `INT` | Không | — | — |
| `StartDate` | `DATE` | Không | — | — |
| `EndDate` | `DATE` | Không | — | — |
| `Status` | `NVARCHAR(16)` | Không | `N'Open'` | — |
| `QuantityTolerance` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `AmountTolerancePercent` | `DECIMAL(9,4)` | Không | `(0.5)` | — |
| `AmountToleranceAbsolute` | `DECIMAL(18,2)` | Không | `(10000)` | — |
| `ClosedAt` | `DATETIME2(3)` | Có | — | — |
| `ClosedByUserId` | `INT` | Có | — | — |
| `CloseNote` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `ReopenedAt` | `DATETIME2(3)` | Có | — | — |
| `ReopenedByUserId` | `INT` | Có | — | — |
| `ReopenReason` | `NVARCHAR(500)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_FiscalPeriods_Code] UNIQUE NONCLUSTERED ([PeriodCode])`
- `CONSTRAINT [CK_FiscalPeriods_Status] CHECK ([Status]=N'Closed' OR [Status]=N'Open')`
- `CONSTRAINT [CK_FiscalPeriods_Month] CHECK ([Month]>=(1) AND [Month]<=(12))`
- `CONSTRAINT [CK_FiscalPeriods_Dates] CHECK ([EndDate]>=[StartDate])`
- `CONSTRAINT [CK_FiscalPeriods_ClosedBy] CHECK ([Status]=N'Open' OR [ClosedAt] IS NOT NULL AND [ClosedByUserId] IS NOT NULL)`

### `FiscalPeriodHistories`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `FiscalPeriodId` | `INT` | Không | — | — |
| `Action` | `NVARCHAR(16)` | Không | — | — |
| `Reason` | `NVARCHAR(500)` | Có | — | — |
| `PerformedByUserId` | `INT` | Không | — | — |
| `PerformedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_FiscalHist_Action] CHECK ([Action]=N'Reopened' OR [Action]=N'Closed' OR [Action]=N'Opened')`
- `CONSTRAINT [FK_FiscalHist_Period] FOREIGN KEY ([FiscalPeriodId]) REFERENCES dbo.[FiscalPeriods] ([Id])`
- `CREATE INDEX [IX_FiscalPeriodHistories_Period] ON dbo.[FiscalPeriodHistories] ([FiscalPeriodId], [PerformedAt] DESC)`

### `SAPImportBatches`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `BatchNumber` | `NVARCHAR(32)` | Không | — | — |
| `FiscalPeriodId` | `INT` | Không | — | — |
| `FileName` | `NVARCHAR(260)` | Không | — | — |
| `FileFormat` | `NVARCHAR(8)` | Không | — | — |
| `FileSizeBytes` | `INT` | Không | — | — |
| `Status` | `NVARCHAR(16)` | Không | `N'Validated'` | — |
| `TotalRows` | `INT` | Không | `(0)` | — |
| `ValidRows` | `INT` | Không | `(0)` | — |
| `ErrorRows` | `INT` | Không | `(0)` | — |
| `LastRunNumber` | `INT` | Không | `(0)` | — |
| `ImportedByUserId` | `INT` | Không | — | — |
| `ImportedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `Notes` | `NVARCHAR(500)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_SAPImportBatches_Number] UNIQUE NONCLUSTERED ([BatchNumber])`
- `CONSTRAINT [CK_SAPImportBatches_Status] CHECK ([Status]=N'Reconciled' OR [Status]=N'Validated' OR [Status]=N'Rejected')`
- `CONSTRAINT [CK_SAPImportBatches_Format] CHECK ([FileFormat]=N'Txt' OR [FileFormat]=N'Csv' OR [FileFormat]=N'Xlsx')`
- `CONSTRAINT [CK_SAPImportBatches_Rows] CHECK (([ValidRows]+[ErrorRows])=[TotalRows])`
- `CONSTRAINT [FK_SAPImportBatches_Period] FOREIGN KEY ([FiscalPeriodId]) REFERENCES dbo.[FiscalPeriods] ([Id])`
- `CREATE INDEX [IX_SAPImportBatches_Period] ON dbo.[SAPImportBatches] ([FiscalPeriodId], [ImportedAt] DESC)`

### `SAPImportDetails`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `SAPImportBatchId` | `INT` | Không | — | — |
| `RowNumber` | `INT` | Không | — | — |
| `MaterialCode` | `NVARCHAR(32)` | Có | — | — |
| `MaterialId` | `INT` | Có | — | — |
| `WarehouseCode` | `NVARCHAR(16)` | Có | — | — |
| `WarehouseId` | `INT` | Có | — | — |
| `QuantityIn` | `DECIMAL(18,4)` | Có | — | — |
| `QuantityOut` | `DECIMAL(18,4)` | Có | — | — |
| `Amount` | `DECIMAL(18,2)` | Có | — | — |
| `AveragePrice` | `DECIMAL(18,2)` | Có | — | — |
| `IsValid` | `BIT` | Không | `(1)` | — |
| `ErrorMessage` | `NVARCHAR(500)` | Có | — | — |
| `RawLine` | `NVARCHAR(1000)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_SAPImportDetails_Row] UNIQUE NONCLUSTERED ([SAPImportBatchId], [RowNumber])`
- `CONSTRAINT [CK_SAPImportDetails_Valid] CHECK ([IsValid]=(1) AND [MaterialId] IS NOT NULL OR [IsValid]=(0) AND [ErrorMessage] IS NOT NULL)`
- `CONSTRAINT [FK_SAPImportDetails_Batch] FOREIGN KEY ([SAPImportBatchId]) REFERENCES dbo.[SAPImportBatches] ([Id])`

### `ReconciliationResults`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `SAPImportBatchId` | `INT` | Không | — | — |
| `RunNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `MmsQuantityIn` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `MmsQuantityOut` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `MmsAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `MmsAveragePrice` | `DECIMAL(18,2)` | Có | — | — |
| `SapQuantityIn` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `SapQuantityOut` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `SapAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `SapAveragePrice` | `DECIMAL(18,2)` | Có | — | — |
| `QuantityDifference` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `AmountDifference` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `PriceDifference` | `DECIMAL(18,2)` | Có | — | — |
| `ResultType` | `NVARCHAR(24)` | Không | — | — |
| `WithinTolerance` | `BIT` | Không | `(0)` | — |
| `IsResolved` | `BIT` | Không | `(0)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_ReconciliationResults_Row] UNIQUE NONCLUSTERED ([SAPImportBatchId], [RunNumber], [MaterialId])`
- `CONSTRAINT [CK_RR_Type] CHECK ([ResultType]=N'MissingInMms' OR [ResultType]=N'MissingInSap' OR [ResultType]=N'BudgetDifference' OR [ResultType]=N'PriceDifference' OR [ResultType]=N'QuantityMismatch' OR [ResultType]=N'Matched')`
- `CONSTRAINT [FK_RR_Batch] FOREIGN KEY ([SAPImportBatchId]) REFERENCES dbo.[SAPImportBatches] ([Id])`
- `CREATE INDEX [IX_RR_BatchRun] ON dbo.[ReconciliationResults] ([SAPImportBatchId], [RunNumber], [ResultType])`

### `AccountingAdjustments`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `AdjustmentNumber` | `NVARCHAR(32)` | Không | — | — |
| `SAPImportBatchId` | `INT` | Không | — | — |
| `ReconciliationResultId` | `INT` | Có | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `DepartmentId` | `INT` | Có | — | — |
| `AdjustmentType` | `NVARCHAR(24)` | Không | — | — |
| `Amount` | `DECIMAL(18,2)` | Có | — | — |
| `Reason` | `NVARCHAR(500)` | Không | — | — |
| `BudgetTransactionId` | `BIGINT` | Có | — | — |
| `CreatedByUserId` | `INT` | Không | — | — |
| `CreatedByUserName` | `NVARCHAR(64)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_AccountingAdjustments_Number] UNIQUE NONCLUSTERED ([AdjustmentNumber])`
- `CONSTRAINT [CK_AA_Type] CHECK ([AdjustmentType]=N'QuantityNote' OR [AdjustmentType]=N'PriceCorrection' OR [AdjustmentType]=N'BudgetTopUp')`
- `CONSTRAINT [CK_AA_BudgetTopUp] CHECK ([AdjustmentType]<>N'BudgetTopUp' OR [DepartmentId] IS NOT NULL AND [Amount] IS NOT NULL)`
- `CONSTRAINT [FK_AA_Batch] FOREIGN KEY ([SAPImportBatchId]) REFERENCES dbo.[SAPImportBatches] ([Id])`
- `CONSTRAINT [FK_AA_Result] FOREIGN KEY ([ReconciliationResultId]) REFERENCES dbo.[ReconciliationResults] ([Id])`
- `CREATE INDEX [IX_AA_Batch] ON dbo.[AccountingAdjustments] ([SAPImportBatchId], [CreatedAt] DESC)`
- `CREATE INDEX [IX_AA_Material] ON dbo.[AccountingAdjustments] ([SAPImportBatchId], [MaterialId])`

<!-- AUTO:END tables Warehouse FiscalPeriods FiscalPeriodHistories SAPImportBatches SAPImportDetails ReconciliationResults AccountingAdjustments -->

## 6. Phụ thuộc và điểm cần biết

- **Phát:** `warehouse.budget-top-up.approved`. **Nghe:** `requisition.budget-top-up.posted`.
- SAP được mô phỏng bằng file, không có kết nối trực tiếp.

# 03 — Ngân sách

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Requisition/MMS.Requisition.Api`, cổng dev 5103; lớp `BudgetService` |
| Màn hình | `frontend/mms-web/src/app/features/budget` |
| Test | `IssueFlowTests`, `BusinessRuleTests` ISS-04, 05, 06 và FIN-01 |

## 1. Phạm vi

Quản lý tiền theo phòng ban và kỳ ngân sách. Phiếu xuất giữ tiền lúc Leader duyệt, và chỉ tiêu thật khi kho báo đã xuất hàng.

## 2. Trạng thái

| Loại bút toán | Khi nào | Ảnh hưởng |
|---|---|---|
| `Reserve` | Leader duyệt phiếu | Tăng *đang giữ* |
| `Consume` | Kho báo đã xuất | Chuyển từ *đang giữ* sang *đã dùng* |
| `Refund` | GPS từ chối, hủy phiếu, xuất thiếu | Giảm *đang giữ* |
| `Adjustment` | Kế toán điều chỉnh, hoặc bổ sung từ đối chiếu SAP | Đổi *điều chỉnh*, có thể âm |

`Khả dụng = Được cấp + Điều chỉnh − Đang giữ − Đã dùng`. Database tự tính cột này và không cho nó âm.

## 3. Quy tắc nghiệp vụ

- Mỗi phiếu chỉ giữ tiền một lần và hoàn một lần, kể cả khi bấm duyệt nhiều lần cùng lúc.
- Không đủ tiền thì chặn ngay lúc Leader duyệt, trả đủ ba con số: khả dụng, cần, còn thiếu.
- Vật tư có `BudgetRequired = false` không tạo bút toán nào.
- Điều chỉnh phải khác 0, có lý do, và không làm khả dụng âm.
- **Kỳ ngân sách đã đóng** chặn giữ tiền và điều chỉnh mới, nhưng vẫn cho *quyết toán*: hàng đã rời kho thì sổ phải ghi được.

**Mở kỳ mỗi năm**

Kế toán hoặc Admin bấm *Open Period* ở màn Department Budgets, trước ngày 01/01. Kỳ luôn trọn một năm dương lịch (`FY2027`), không trùng và không chồng ngày kỳ khác. Màn hình điền sẵn mức cấp gốc của kỳ gần nhất; không chuyển số dư còn lại sang. Phòng để trống thì cấp sau bằng *Allocate Department*; phòng đã có ngân sách thì chỉ được điều chỉnh.

Ngân sách gốc không ghi sổ cái, chỉ ghi audit. Phiếu lập năm nào giữ tiền kỳ năm đó, kể cả khi duyệt sang năm sau. Ngày tính theo UTC, nên kỳ mới bắt đầu có hiệu lực lúc 07:00 ngày 01/01 giờ Việt Nam.

**Quyết toán khi xuất kho**

Requisition nhận `GoodsIssued` chỉ có số lượng, rồi tự nhân với đơn giá trên phiếu gốc. Hai khoản *đã dùng* và *hoàn lại* cộng lại đúng bằng số đã giữ. Từ lúc kho chốt tới lúc ngân sách đổi mất khoảng một giây.

**Bổ sung ngân sách từ SAP**

Warehouse phát `BudgetTopUpApproved`; Requisition ghi sổ rồi trả lời `BudgetTopUpPosted`. Không ghi được, ví dụ phòng chưa được cấp ngân sách, thì trả lời kèm lý do và kế toán xử lý lại dòng đó.

**Cost Center và WBS**

Phiếu không chọn WBS thì hệ thống tự gán một mã của phòng. Với dữ liệu mẫu, phòng Sản xuất nhận `CAP-2026-PROD-02`. *Đây là điểm cần nghiệp vụ xác nhận.*

## 4. API

<!-- AUTO:BEGIN api Requisition Budgets -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/budgets/periods` | Danh sách kỳ ngân sách. | `Budget.Read` | `Budgets.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, Viewer |
| `GET /api/budgets/periods/current` | Kỳ ngân sách đang mở cho hôm nay. | `Budget.Read` | `Budgets.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, Viewer |
| `POST /api/budgets/periods` | Mở kỳ ngân sách cho một năm, kèm ngân sách gốc của từng phòng. | `Budget.Adjust` | `Budgets.Adjust` | Admin, Accounting |
| `POST /api/budgets/periods/{periodId}/allocations` | Cấp ngân sách cho phòng còn thiếu trong kỳ đã mở. | `Budget.Adjust` | `Budgets.Adjust` | Admin, Accounting |
| `GET /api/budgets` | Số dư ngân sách các phòng ban, đủ sáu con số của spec 4.2. | `Budget.Read` | `Budgets.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, Viewer |
| `GET /api/budgets/{departmentId}/periods/{periodId}/transactions` | Sổ cái ngân sách của một phòng ban trong một kỳ. | `Budget.Read` | `Budgets.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, Viewer |
| `GET /api/budgets/reconciliation` | Đối soát số dư với sổ cái. Mọi dòng phải có isMatched = true; đây là tiêu chí nghiệm thu của Phase 2. | `Budget.Read` | `Budgets.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, Viewer |
| `POST /api/budgets/adjustments` | Kế toán điều chỉnh ngân sách, bắt buộc có lý do. | `Budget.Adjust` | `Budgets.Adjust` | Admin, Accounting |
| `GET /api/budgets/monthly-check` | Kiểm tra ngân sách theo tháng, phòng ban, Cost Center, WBS và đầu mối liên hệ. | — | — | Mọi người đã đăng nhập |
| `GET /api/budgets/wbs-usage` | Truy vết WBS & Cost Center đã gắn vào Request nào, Part nào, SL và thành tiền. | — | — | Mọi người đã đăng nhập |
| `GET /api/budgets/cost-centers` | Danh mục Cost Center đang hoạt động. | — | — | Mọi người đã đăng nhập |
| `GET /api/budgets/wbs-codes` | Danh mục mã WBS đang hoạt động. | — | — | Mọi người đã đăng nhập |
| `POST /api/budgets/wbs-codes` | Tạo mới mã WBS (Kế toán / Admin). | `Budget.Adjust` | `Budgets.Adjust` | Admin, Accounting |
| `POST /api/budgets/topup-request` | Gửi yêu cầu xin bổ sung ngân sách (Top-up) tới đầu mối phụ trách. | — | — | Mọi người đã đăng nhập |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/budgets/periods/current

Kỳ ngân sách đang mở cho hôm nay.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 422 | `BUDGET_NOT_CONFIGURED` | No open budget period is configured for today. |

#### POST /api/budgets/periods

Mở kỳ ngân sách cho một năm, kèm ngân sách gốc của từng phòng.

`OpenBudgetPeriodRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `year` | `int` | Có | `InclusiveBetween(2000, 2100)` |
| `allocations` | `IReadOnlyList<BudgetAllocationInput>` | Có | `SetValidator(new BudgetAllocationsValidator())` |

`BudgetAllocationInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `departmentId` | `int` | Có | — |
| `amount` | `decimal` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 409 | `CONFLICT` | Department {DepartmentCode} already has a budget in {Code}; use an adjustment instead. |
| 422 | `BUDGET_PERIOD_OVERLAP` | Budget period {Code} overlaps existing period {Code}. |
| 422 | `DUPLICATE_CODE` | Budget period {Code} already exists. |
| 422 | `VALIDATION_FAILED` | Department #{DepartmentId} does not exist or is inactive. |

Ghi audit: `PeriodOpen`, `Create`.

#### POST /api/budgets/periods/{periodId}/allocations

Cấp ngân sách cho phòng còn thiếu trong kỳ đã mở.

`AllocateBudgetRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `allocations` | `IReadOnlyList<BudgetAllocationInput>` | Có | `SetValidator(new BudgetAllocationsValidator())` |

`BudgetAllocationInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `departmentId` | `int` | Có | — |
| `amount` | `decimal` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `BUDGET_NOT_CONFIGURED` | Budget period not found. |
| 409 | `CONFLICT` | Department {DepartmentCode} already has a budget in {Code}; use an adjustment instead. |
| 422 | `BUDGET_PERIOD_CLOSED` | Budget period {Code} is closed; no new transactions are allowed. |
| 422 | `VALIDATION_FAILED` | Department #{DepartmentId} does not exist or is inactive. |

Ghi audit: `Create`.

#### GET /api/budgets/{departmentId}/periods/{periodId}/transactions

Sổ cái ngân sách của một phòng ban trong một kỳ.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `DEPARTMENT_MISMATCH` | You can only view the budget ledger for your own department. |
| 404 | `BUDGET_NOT_CONFIGURED` | No budget has been allocated for this department in the selected period. |

#### POST /api/budgets/adjustments

Kế toán điều chỉnh ngân sách, bắt buộc có lý do.

`AdjustBudgetRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `departmentId` | `int` | Có | `GreaterThan(0)` |
| `budgetPeriodId` | `int` | Có | `GreaterThan(0)` |
| `amount` | `decimal` | Có | `NotEqual(0)` |
| `reason` | `string` | Có | `NotEmpty()`, `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `BUDGET_NOT_CONFIGURED` | Budget period not found. |
| 422 | `BUDGET_INSUFFICIENT` | This adjustment would result in a negative available budget. |
| 422 | `BUDGET_NOT_CONFIGURED` | Department does not have a budget allocated for this period. |
| 422 | `BUDGET_PERIOD_CLOSED` | Budget period {Code} is closed; no new transactions are allowed. |
| 422 | `REASON_REQUIRED` | Budget adjustment reason is required. |
| 422 | `VALIDATION_FAILED` | Adjustment amount must be non-zero. |

Ghi audit: `BudgetAdjust`.

#### POST /api/budgets/wbs-codes

Tạo mới mã WBS (Kế toán / Admin).

`CreateWbsCodeRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `code` | `string` | Có | — |
| `name` | `string` | Có | — |
| `category` | `string` | Có | — |
| `costCenterId` | `int` | Có | — |
| `departmentId` | `int` | Có | — |
| `monthlyBudget` | `decimal` | Có | — |
| `contactName` | `string` | Có | — |
| `contactEmail` | `string` | Có | — |
| `contactPhone` | `string?` | Không | — |
| `validFrom` | `DateOnly?` | Không | — |
| `validTo` | `DateOnly?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 422 | `VALIDATION_FAILED` | WBS code is required.<br>WBS name is required.<br>Monthly budget cannot be negative.<br>Budget contact name and email are required. |

#### POST /api/budgets/topup-request

Gửi yêu cầu xin bổ sung ngân sách (Top-up) tới đầu mối phụ trách.

`BudgetTopUpRequestInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `yearMonth` | `string` | Có | — |
| `departmentId` | `int` | Có | — |
| `costCenterId` | `int?` | Không | — |
| `wbsCodeId` | `int?` | Không | — |
| `requestedAmount` | `decimal` | Có | — |
| `reason` | `string` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `UNAUTHORIZED` | Not authenticated. |
| 422 | `REASON_REQUIRED` | Top-up reason is required. |
| 422 | `VALIDATION_FAILED` | Requested top-up amount must be greater than 0. |

Phát event: `requisition.budget.top-up-requested`.

<!-- AUTO:END api Requisition Budgets -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Requisition BudgetPeriods DepartmentBudgets BudgetTransactions BudgetTopUpRequests CostCenters WbsCodes -->

Database `MMS_Requisition`.

### `BudgetPeriods`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(32)` | Không | — | — |
| `Name` | `NVARCHAR(128)` | Không | — | — |
| `StartDate` | `DATE` | Không | — | — |
| `EndDate` | `DATE` | Không | — | — |
| `Status` | `NVARCHAR(16)` | Không | `N'Open'` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_BudgetPeriods_Code] UNIQUE NONCLUSTERED ([Code])`
- `CONSTRAINT [CK_BudgetPeriods_Status] CHECK ([Status]=N'Closed' OR [Status]=N'Open')`
- `CONSTRAINT [CK_BudgetPeriods_Range] CHECK ([EndDate]>=[StartDate])`

### `DepartmentBudgets`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `DepartmentId` | `INT` | Không | — | — |
| `BudgetPeriodId` | `INT` | Không | — | — |
| `BudgetAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `AdjustedAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `ReservedAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `UsedAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `RefundedAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `AvailableAmount` | `AS ((([BudgetAmount]+[AdjustedAmount])-[ReservedAmount])-[UsedAmount]) PERSISTED` | Không | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_DepartmentBudgets_Department_Period] UNIQUE NONCLUSTERED ([DepartmentId], [BudgetPeriodId])`
- `CONSTRAINT [CK_DepartmentBudgets_Reserved] CHECK ([ReservedAmount]>=(0))`
- `CONSTRAINT [CK_DepartmentBudgets_Used] CHECK ([UsedAmount]>=(0))`
- `CONSTRAINT [CK_DepartmentBudgets_Refunded] CHECK ([RefundedAmount]>=(0))`
- `CONSTRAINT [CK_DepartmentBudgets_NotOverdrawn] CHECK (((([BudgetAmount]+[AdjustedAmount])-[ReservedAmount])-[UsedAmount])>=(0))`
- `CONSTRAINT [FK_DepartmentBudgets_Period] FOREIGN KEY ([BudgetPeriodId]) REFERENCES dbo.[BudgetPeriods] ([Id])`

### `BudgetTransactions`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `BIGINT` | Không | — | IDENTITY |
| `DepartmentBudgetId` | `INT` | Không | — | — |
| `TransactionType` | `NVARCHAR(16)` | Không | — | — |
| `Amount` | `DECIMAL(18,2)` | Không | — | — |
| `IssueRequestId` | `INT` | Có | — | — |
| `ReferenceNo` | `NVARCHAR(64)` | Có | — | — |
| `Reason` | `NVARCHAR(500)` | Có | — | — |
| `BalanceAfter` | `DECIMAL(18,2)` | Không | — | — |
| `CreatedByUserId` | `INT` | Có | — | — |
| `CreatedByUserName` | `NVARCHAR(64)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_BudgetTransactions_Type] CHECK ([TransactionType]=N'Adjustment' OR [TransactionType]=N'Refund' OR [TransactionType]=N'Consume' OR [TransactionType]=N'Reserve')`
- `CONSTRAINT [CK_BudgetTransactions_Amount] CHECK ([TransactionType]=N'Adjustment' OR [Amount]>(0))`
- `CONSTRAINT [FK_BudgetTransactions_Budget] FOREIGN KEY ([DepartmentBudgetId]) REFERENCES dbo.[DepartmentBudgets] ([Id])`
- `CONSTRAINT [FK_BudgetTransactions_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[IssueRequests] ([Id])`
- `CREATE UNIQUE INDEX [UX_BudgetTransactions_Request_Type] ON dbo.[BudgetTransactions] ([IssueRequestId], [TransactionType]) WHERE ([IssueRequestId] IS NOT NULL)`
- `CREATE INDEX [IX_BudgetTransactions_Budget_CreatedAt] ON dbo.[BudgetTransactions] ([DepartmentBudgetId], [CreatedAt] DESC) INCLUDE ([TransactionType], [Amount], [BalanceAfter])`

### `BudgetTopUpRequests`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `YearMonth` | `CHAR(7)` | Không | — | — |
| `DepartmentId` | `INT` | Không | — | — |
| `CostCenterId` | `INT` | Có | — | — |
| `WbsCodeId` | `INT` | Có | — | — |
| `RequestedAmount` | `DECIMAL(18,2)` | Không | — | — |
| `Reason` | `NVARCHAR(500)` | Không | — | — |
| `ContactName` | `NVARCHAR(120)` | Không | — | — |
| `ContactEmail` | `NVARCHAR(160)` | Không | — | — |
| `RequestedByUserId` | `INT` | Không | — | — |
| `Status` | `NVARCHAR(24)` | Không | `N'Sent'` | — |
| `CreatedAt` | `DATETIME2(0)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [FK_BudgetTopUp_CostCenter] FOREIGN KEY ([CostCenterId]) REFERENCES dbo.[CostCenters] ([Id])`
- `CONSTRAINT [FK_BudgetTopUp_WbsCode] FOREIGN KEY ([WbsCodeId]) REFERENCES dbo.[WbsCodes] ([Id])`
- `CREATE INDEX [IX_BudgetTopUp_MonthWbs] ON dbo.[BudgetTopUpRequests] ([YearMonth], [WbsCodeId])`

### `CostCenters`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(32)` | Không | — | — |
| `Name` | `NVARCHAR(160)` | Không | — | — |
| `DepartmentId` | `INT` | Không | — | — |
| `IsDefault` | `BIT` | Không | `(0)` | — |
| `ContactName` | `NVARCHAR(120)` | Không | — | — |
| `ContactEmail` | `NVARCHAR(160)` | Không | — | — |
| `ContactPhone` | `NVARCHAR(40)` | Có | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(0)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_CostCenters_Code] UNIQUE NONCLUSTERED ([Code])`
- `CREATE INDEX [IX_CostCenters_Department] ON dbo.[CostCenters] ([DepartmentId], [IsActive])`

### `WbsCodes`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(40)` | Không | — | — |
| `Name` | `NVARCHAR(200)` | Không | — | — |
| `Category` | `NVARCHAR(16)` | Không | `N'OPX'` | — |
| `CostCenterId` | `INT` | Không | — | — |
| `DepartmentId` | `INT` | Không | — | — |
| `MonthlyBudget` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `ContactName` | `NVARCHAR(120)` | Không | — | — |
| `ContactEmail` | `NVARCHAR(160)` | Không | — | — |
| `ContactPhone` | `NVARCHAR(40)` | Có | — | — |
| `ValidFrom` | `DATE` | Không | `'2026-01-01'` | — |
| `ValidTo` | `DATE` | Không | `'2026-12-31'` | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(0)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_WbsCodes_Code] UNIQUE NONCLUSTERED ([Code])`
- `CONSTRAINT [FK_WbsCodes_CostCenter] FOREIGN KEY ([CostCenterId]) REFERENCES dbo.[CostCenters] ([Id])`
- `CREATE INDEX [IX_WbsCodes_DeptCC] ON dbo.[WbsCodes] ([DepartmentId], [CostCenterId], [IsActive])`

<!-- AUTO:END tables Requisition BudgetPeriods DepartmentBudgets BudgetTransactions BudgetTopUpRequests CostCenters WbsCodes -->

## 6. Phụ thuộc và điểm cần biết

- `GET /api/budgets/reconciliation` so số dư với tổng bút toán; mọi dòng phải có `isMatched = true`.
- Bản cũ cộng `Reserve` và `Consume` hai lần trong báo cáo này; bản microservice đã sửa.
- Kỳ ngân sách khác kỳ kế toán. Kỳ kế toán nằm ở Warehouse, xem [11_SAP_FISCAL](11_SAP_FISCAL.md).

# 09 — Tồn kho

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Warehouse/MMS.Warehouse.Api`, cổng dev 5104 |
| Màn hình | `frontend/mms-web/src/app/features/warehouse/inventory`, `warehouse/alerts`, `inbound/inbound-stock`, `outbound/` |
| Test | Mọi test kho đều kết thúc bằng phép so lô, số dư và sổ |

## 1. Phạm vi

Trả lời "còn bao nhiêu", "nằm ở lô nào, kiện nào" và "vì sao còn bấy nhiêu".

## 2. Trạng thái

| Đối tượng | Trạng thái |
|---|---|
| Lô | `Active`, `Depleted` (hết hàng), `Blocked` |
| Kiện | Xem [07_INBOUND_RECEIVING](07_INBOUND_RECEIVING.md) |
| Loại bút toán | `GoodsReceipt`, `GoodsIssue`, `Adjustment`, `ReturnToVendor` |

## 3. Quy tắc nghiệp vụ

**Ba nguồn số phải luôn bằng nhau**, theo từng vật tư và kho:

1. `InventoryBalances.OnHandQuantity`: số dư, để đọc nhanh.
2. Tổng `InventoryLots.OnHandQuantity`: tồn theo lô.
3. Tổng `QuantityIn − QuantityOut` trong `InventoryLedger`: sổ cái.

Mọi thao tác đổi tồn sửa cả ba trong một transaction. Lệch nhau thì sổ cái là căn cứ. Công cụ thử tải và bộ test đều kiểm điều này.

- Sổ cái chỉ thêm, không sửa, không xóa. Ghi sai thì ghi thêm một bút toán điều chỉnh.
- Tổng kiện có thể ít hơn tồn của lô (hàng lẻ đã bóc), không được nhiều hơn. `reconciliation` báo `excessPackageLots` khi nhiều hơn.
- Tách kiện: chỉ kiện `Available`, số tách phải nhỏ hơn số trong kiện.
- Trừ lô dùng `UPDATE ... WHERE` còn đủ số, nên hai phiếu cùng rút một lô không làm tồn âm.

## 4. API

<!-- AUTO:BEGIN api Warehouse Inventory InventoryAlerts -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/inventory/balances` | Tồn theo vật tư và kho. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory/lots` | Các lô của một vật tư tại một kho, kèm thứ hạng FIFO. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory/ledger` | Sổ cái kho: mọi lần tồn thay đổi đều có một dòng. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory/reconciliation` | Đối chiếu số dư với sổ cái và với tổng các lô. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory/stock-by-bin` | Tồn theo vị trí lưu trong kho. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory/packages` | Danh sách kiện hàng, để in QR và tra khi demo trên laptop. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory/packages/{packageNumber}` | Một kiện theo mã QR. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory/stock-outbound` | Stock xuất kho: KPI, tổng hợp xuất theo vật tư × kho, nhật ký xuất và phiếu xuất kho. | `Inventory.StockMovementRead` | `OutboundStock.View`, `InboundStock.View` | Admin, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Viewer |
| `GET /api/inventory/stock-outbound/daily-matrix` | Ma trận xuất kho theo ngày trong kỳ: cột Out & Stock còn lại mỗi ngày (chỉ các ngày có dữ liệu, không có tiền). | `Inventory.StockMovementRead` | `OutboundStock.View`, `InboundStock.View` | Admin, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Viewer |
| `GET /api/inventory/stock-inbound/daily-matrix` | Ma trận nhập kho theo ngày trong kỳ: cột In & Stock còn lại mỗi ngày (không có tiền). | `Inventory.StockMovementRead` | `OutboundStock.View`, `InboundStock.View` | Admin, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Viewer |
| `GET /api/inventory/daily-reconciliation` | Ma trận đối soát tồn kho: Opening -> (In / Out) theo ngày -> Total In / Total Out / Closing. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory/daily-reconciliation/export` | Xuất file Excel (.xlsx) kẻ khung đẹp cho bảng đối soát tồn kho theo ngày. | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory-alerts/expiry` | Lô sắp hết hạn | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/inventory-alerts/aging` | Lô tồn lâu ngày | `Inventory.Read` | `Inventory.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/inventory-alerts/packages/{packageId}/split` | Tách một kiện thành hai | `Picking` | `Picking.Operate` | Admin, GPS, WarehouseStaff, WarehouseManager |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/inventory/packages/{packageNumber}

Một kiện theo mã QR.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `PACKAGE_NOT_FOUND` | No package found with number {packageNumber}. |

#### POST /api/inventory-alerts/packages/{packageId}/split

Tách một kiện thành hai

`SplitPackageRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `splitQty` | `decimal` | Có | `GreaterThan(0)` |
| `newBinId` | `int?` | Không | `GreaterThan(0)`, `When(x => x.NewBinId.HasValue)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 409 | `PERIOD_CLOSED` | Fiscal period {PeriodCode} is closed; no additional inventory transactions can be posted to this period. |

Ghi audit: `PackageSplit`.

<!-- AUTO:END api Warehouse Inventory InventoryAlerts -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Warehouse InventoryBalances InventoryLots InventoryLedger Packages -->

Database `MMS_Warehouse`.

### `InventoryBalances`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `MaterialId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `OnHandQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `ReservedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `InTransitQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `AvailableQuantity` | `AS ([OnHandQuantity]-[ReservedQuantity]) PERSISTED` | Không | — | — |
| `AverageCost` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `LastMovementAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_InventoryBalances_Material_Warehouse] UNIQUE NONCLUSTERED ([MaterialId], [WarehouseId])`
- `CONSTRAINT [CK_InventoryBalances_AverageCost] CHECK ([AverageCost]>=(0))`
- `CONSTRAINT [CK_InventoryBalances_OnHand] CHECK ([OnHandQuantity]>=(0))`
- `CONSTRAINT [CK_InventoryBalances_Reserved] CHECK ([ReservedQuantity]>=(0))`
- `CONSTRAINT [CK_InventoryBalances_InTransit] CHECK ([InTransitQuantity]>=(0))`
- `CONSTRAINT [CK_InventoryBalances_NotOverReserved] CHECK ([ReservedQuantity]<=[OnHandQuantity])`

### `InventoryLots`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `LotNumber` | `NVARCHAR(32)` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `ReceiptDate` | `DATE` | Không | — | — |
| `UnitCost` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `ReceivedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `OnHandQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `ReservedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `AvailableQuantity` | `AS ([OnHandQuantity]-[ReservedQuantity]) PERSISTED` | Không | — | — |
| `Status` | `NVARCHAR(16)` | Không | `N'Active'` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `ExpiryDate` | `DATE` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_InventoryLots_Number] UNIQUE NONCLUSTERED ([LotNumber], [MaterialId], [WarehouseId])`
- `CONSTRAINT [CK_InventoryLots_Received] CHECK ([ReceivedQuantity]>(0))`
- `CONSTRAINT [CK_InventoryLots_OnHand] CHECK ([OnHandQuantity]>=(0))`
- `CONSTRAINT [CK_InventoryLots_Reserved] CHECK ([ReservedQuantity]>=(0))`
- `CONSTRAINT [CK_InventoryLots_NotOverReserved] CHECK ([ReservedQuantity]<=[OnHandQuantity])`
- `CONSTRAINT [CK_InventoryLots_UnitCost] CHECK ([UnitCost]>=(0))`
- `CONSTRAINT [CK_InventoryLots_Status] CHECK ([Status]=N'Blocked' OR [Status]=N'Depleted' OR [Status]=N'Active')`
- `CREATE INDEX [IX_InventoryLots_Fifo] ON dbo.[InventoryLots] ([MaterialId], [WarehouseId], [ReceiptDate], [Id]) INCLUDE ([OnHandQuantity], [ReservedQuantity], [UnitCost], [LotNumber], [BinId]) WHERE ([OnHandQuantity]>(0))`

### `InventoryLedger`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `BIGINT` | Không | — | IDENTITY |
| `TransactionType` | `NVARCHAR(24)` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `LotId` | `INT` | Có | — | — |
| `QuantityIn` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `QuantityOut` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `BalanceAfter` | `DECIMAL(18,4)` | Không | — | — |
| `UnitCost` | `DECIMAL(18,2)` | Có | — | — |
| `ReferenceType` | `NVARCHAR(32)` | Không | — | — |
| `ReferenceId` | `INT` | Có | — | — |
| `ReferenceNo` | `NVARCHAR(32)` | Có | — | — |
| `UserId` | `INT` | Có | — | — |
| `UserName` | `NVARCHAR(64)` | Có | — | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_InventoryLedger_Quantities] CHECK ([QuantityIn]>=(0) AND [QuantityOut]>=(0))`
- `CONSTRAINT [CK_InventoryLedger_OneSide] CHECK ([QuantityIn]>(0) AND [QuantityOut]=(0) OR [QuantityIn]=(0) AND [QuantityOut]>(0))`
- `CONSTRAINT [CK_InventoryLedger_Type] CHECK ([TransactionType]=N'ReturnToVendor' OR [TransactionType]=N'Reversal' OR [TransactionType]=N'Adjustment' OR [TransactionType]=N'TransferIn' OR [TransactionType]=N'TransferOut' OR [TransactionType]=N'GoodsIssue' OR [TransactionType]=N'GoodsReceipt')`
- `CONSTRAINT [FK_InventoryLedger_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])`
- `CREATE INDEX [IX_InventoryLedger_Material] ON dbo.[InventoryLedger] ([MaterialId], [WarehouseId], [CreatedAt] DESC) INCLUDE ([TransactionType], [QuantityIn], [QuantityOut], [LotId], [ReferenceNo])`
- `CREATE INDEX [IX_InventoryLedger_Reference] ON dbo.[InventoryLedger] ([ReferenceType], [ReferenceId]) INCLUDE ([MaterialId], [LotId], [QuantityOut], [QuantityIn])`

### `Packages`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `PackageNumber` | `NVARCHAR(48)` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BinId` | `INT` | Có | — | — |
| `LotId` | `INT` | Có | — | — |
| `Quantity` | `DECIMAL(18,4)` | Không | — | — |
| `Status` | `NVARCHAR(16)` | Không | `N'Available'` | — |
| `PurchaseOrderId` | `INT` | Có | — | — |
| `ReceivedAt` | `DATETIME2(3)` | Có | — | — |
| `IssuedAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `StockTransferId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_Packages_Number] UNIQUE NONCLUSTERED ([PackageNumber])`
- `CONSTRAINT [CK_Packages_Quantity_NonNegative] CHECK ([Quantity]>=(0) AND ([Status]<>N'Available' OR [Quantity]>(0)))`
- `CONSTRAINT [CK_Packages_Status] CHECK ([Status]=N'Returned' OR [Status]=N'Lost' OR [Status]=N'Damaged' OR [Status]=N'InTransit' OR [Status]=N'Issued' OR [Status]=N'Available' OR [Status]=N'Quarantine' OR [Status]=N'Expected')`
- `CONSTRAINT [FK_Packages_Lot] FOREIGN KEY ([LotId]) REFERENCES dbo.[InventoryLots] ([Id])`
- `CREATE INDEX [IX_Packages_Material] ON dbo.[Packages] ([MaterialId], [WarehouseId], [Status]) INCLUDE ([PackageNumber], [Quantity], [LotId])`
- `CREATE INDEX [IX_Packages_PurchaseOrder] ON dbo.[Packages] ([PurchaseOrderId]) INCLUDE ([Status], [Quantity], [MaterialId]) WHERE ([PurchaseOrderId] IS NOT NULL)`
- `CREATE INDEX [IX_Packages_StockTransfer] ON dbo.[Packages] ([StockTransferId]) WHERE ([StockTransferId] IS NOT NULL)`

<!-- AUTO:END tables Warehouse InventoryBalances InventoryLots InventoryLedger Packages -->

## 6. Phụ thuộc và điểm cần biết

- Đơn giá trên sổ là giá của lô lúc nhập, dùng khi đối chiếu SAP.
- `GET /api/inventory/stock-inbound` của bản cũ chưa chuyển sang; Angular không dùng, gateway trả 501 `NOT_MIGRATED`.
- Dữ liệu mẫu có sẵn một lần nhập đầu kỳ; các báo cáo trong kỳ không tính lần nhập này.

# 02 — Danh mục và Excel

| Mục | Nội dung |
|---|---|
| Service | `src/Services/MasterData/MMS.MasterData.Api`, cổng dev 5102 |
| Màn hình | `frontend/mms-web/src/app/features/master-data/*` |
| Test | `MasterExcelTests`, `BusinessRuleTests` MD-01 |

## 1. Phạm vi

Nơi duy nhất sửa được vật tư, nhóm, đơn vị, nhà cung cấp, kho, bin, phòng ban và lý do thiếu. Service khác giữ bản sao chỉ đọc.

## 2. Trạng thái

| Đối tượng | Giá trị |
|---|---|
| Mọi danh mục | `IsActive`: ngừng dùng chứ không xóa |
| Loại kho | `GPS`, `Paint`, `Special`, `Other` |
| Định tuyến vật tư | `Normal` (kho GPS), `Paint` (kho sơn), `Special` (kho riêng của vật tư) |
| Phạm vi lý do thiếu | `Picking`, `Receiving`, `Both` |
| Cách lấy hàng | `FIFO` (lô nhập trước) hoặc `FEFO` (lô hết hạn trước) |

## 3. Quy tắc nghiệp vụ

- Mã là duy nhất và không đổi được sau khi tạo.
- Vật tư bắt buộc đóng kiện phải có quy cách kiện ít nhất là 1.
- Vật tư, phòng ban, kho và nhà cung cấp dùng `rowVersion`: người sửa sau trên bản cũ nhận 409 và phải tải lại.
- Trưởng phòng phải là một người dùng có thật; kiểm trên bản sao vì người dùng nằm ở Identity.
- Kho và bin mặc định của vật tư phải khớp loại định tuyến.

**Lan truyền thay đổi**

- Mỗi lần ghi phát event trong cùng transaction. Service khác thấy thay đổi sau khoảng một giây.
- Event mang số thứ tự; bản sao chỉ nhận bản mới hơn bản đang giữ, nên event đến sai thứ tự không làm lùi dữ liệu.

**Nhập và xuất Excel**

- Tám danh mục, chia theo service: gateway đưa `users` và `roles` sang Identity, phần còn lại sang MasterData.
- File xuất ra dùng lại làm file nhập được.
- Nhập đi qua bảng tạm (`Stg_Master*`) rồi gộp theo mã. Dòng sai bị bỏ qua và liệt kê kèm số dòng, lý do; các dòng đúng vẫn vào.
- Khi cập nhật, ô để trống giữ nguyên giá trị cũ.
- Quyền xuất và quyền nhập tách riêng theo từng danh mục, ví dụ `Materials.Import`, `Suppliers.Export`.
- Phòng ban và người dùng tham chiếu chéo nhau: nhập phòng ban trước, chờ khoảng một giây rồi mới nhập người dùng.

| API | Việc |
|---|---|
| `GET /api/master-excel/{entity}/export` | Tải file `.xlsx` |
| `POST /api/master-excel/{entity}/import` | Nạp file, trả số dòng thêm, sửa và lỗi |

`entity`: `materials`, `categories`, `uoms`, `suppliers`, `warehouses`, `departments`, `users`, `roles`.

## 4. API

<!-- AUTO:BEGIN api MasterData Materials MaterialCategories UnitsOfMeasure Suppliers Warehouses Departments ShortageReasons Lookups -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/materials` | Danh sách vật tư, có phân trang, lọc và sắp xếp. | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/materials/{id}/routing` | Quy tắc phân luồng của một vật tư (Normal / Paint / Special). | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/materials/{id}` | Chi tiết một vật tư. | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/materials` | Tạo vật tư mới. | `Materials.Create` | `Materials.Create` | Admin, WarehouseManager |
| `PUT /api/materials/{id}` | Cập nhật vật tư; cần rowVersion lấy từ lần đọc gần nhất. | `Materials.Update` | `Materials.Update` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/materials/{id}/activate` | Kích hoạt lại vật tư. | `Materials.Update` | `Materials.Update` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `POST /api/materials/{id}/deactivate` | Ngừng sử dụng vật tư (không xóa cứng, giữ nguyên lịch sử giao dịch). | `Materials.Update` | `Materials.Update` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/materials/{id}/uom-conversions` | Danh sách quy đổi đơn vị tính (UoM Conversions) của vật tư. | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/materials/{id}/uom-conversions` | Thêm hoặc cập nhật quy đổi đơn vị tính (vd: 1 Thùng = 120 Cái). | `Materials.Update` | `Materials.Update` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `DELETE /api/materials/{id}/uom-conversions/{conversionId}` | Xóa một dòng quy đổi đơn vị tính. | `Materials.Update` | `Materials.Update` | Admin, GPS, WarehouseStaff, WarehouseManager |
| `GET /api/material-categories` | Tìm nhóm vật tư | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/material-categories` | Tạo nhóm vật tư | `Categories.Create` | `Categories.Create` | Admin, WarehouseManager |
| `PUT /api/material-categories/{id}` | Sửa nhóm vật tư | `Categories.Create` | `Categories.Create` | Admin, WarehouseManager |
| `GET /api/units-of-measure` | Tìm đơn vị tính | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/units-of-measure` | Tạo đơn vị tính | `Uoms.Create` | `Uoms.Create` | Admin, WarehouseManager |
| `PUT /api/units-of-measure/{id}` | Sửa đơn vị tính | `Uoms.Create` | `Uoms.Create` | Admin, WarehouseManager |
| `GET /api/suppliers` | Tìm nhà cung cấp | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/suppliers/{id}` | Chi tiết nhà cung cấp | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/suppliers` | Tạo nhà cung cấp | `Suppliers.Create` | `Suppliers.Create` | Admin, Buyer |
| `PUT /api/suppliers/{id}` | Sửa nhà cung cấp | `Suppliers.Create` | `Suppliers.Create` | Admin, Buyer |
| `POST /api/suppliers/{id}/activate` | Dùng lại nhà cung cấp | `Suppliers.Create` | `Suppliers.Create` | Admin, Buyer |
| `POST /api/suppliers/{id}/deactivate` | Ngừng dùng nhà cung cấp | `Suppliers.Create` | `Suppliers.Create` | Admin, Buyer |
| `GET /api/warehouses` | Tìm kho | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/warehouses/{id}` | Chi tiết kho kèm bin | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/warehouses` | Tạo kho | `Warehouses.Create` | `Warehouses.Create` | Admin, GPS, WarehouseManager |
| `PUT /api/warehouses/{id}` | Sửa kho | `Warehouses.Create` | `Warehouses.Create` | Admin, GPS, WarehouseManager |
| `GET /api/warehouses/{id}/bins` | Danh sách vị trí (bin) của một kho. | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/warehouses/{id}/bins` | Thêm vị trí mới vào kho. | `Warehouses.Create` | `Warehouses.Create` | Admin, GPS, WarehouseManager |
| `GET /api/departments` | Tìm phòng ban | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/departments/{id}` | Chi tiết phòng ban | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/departments` | Tạo phòng ban | `Departments.Create` | `Departments.Create` | Admin |
| `PUT /api/departments/{id}` | Sửa phòng ban | `Departments.Create` | `Departments.Create` | Admin |
| `GET /api/shortage-reasons` | Toàn bộ danh mục, kể cả dòng đã ngừng dùng (màn Master). | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/shortage-reasons/active` | Chỉ lý do đang bật, lọc theo phạm vi - dùng cho combobox tablet. | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/shortage-reasons` | Tạo lý do thiếu | `ShortageReasons.Create` | `ShortageReasons.Create` | Admin, WarehouseManager |
| `PUT /api/shortage-reasons/{id}` | Sửa lý do thiếu | `ShortageReasons.Update` | `ShortageReasons.Update` | Admin, WarehouseManager |
| `GET /api/lookups/material-categories` | Nhóm vật tư cho ô chọn | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/lookups/units-of-measure` | Đơn vị tính cho ô chọn | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/lookups/suppliers` | Nhà cung cấp cho ô chọn | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/lookups/system-config` | Cấu hình nghiệp vụ (timeout claim, tolerance SAP...) cho Frontend hiển thị đúng. | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/materials/{id}/routing

Quy tắc phân luồng của một vật tư (Normal / Paint / Special).

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### GET /api/materials/{id}

Chi tiết một vật tư.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### POST /api/materials

Tạo vật tư mới.

`CreateMaterialRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialCode` | `string` | Có | `NotEmpty()`, `MaximumLength(32)`, `Matches("^[A-Za-z0-9._-]+$")` |
| `materialName` | `string` | Có | `NotEmpty()`, `MaximumLength(200)` |
| `description` | `string?` | Không | `MaximumLength(500)` |
| `categoryId` | `int` | Có | `GreaterThan(0)` |
| `uomId` | `int` | Có | `GreaterThan(0)` |
| `defaultWarehouseId` | `int?` | Không | — |
| `destinationWarehouseId` | `int?` | Không | — |
| `budgetRequired` | `bool` | Có | — |
| `packingRequired` | `bool` | Có | — |
| `masterMaterialSize` | `decimal` | Có | `GreaterThan(0)`, `GreaterThanOrEqualTo(1)`, `When(x => x.PackingRequired)` |
| `fifoRequired` | `bool` | Có | — |
| `standardPrice` | `decimal` | Có | `GreaterThanOrEqualTo(0)` |
| `minStockLevel` | `decimal?` | Không | `GreaterThanOrEqualTo(0)`, `When(x => x.MinStockLevel.HasValue)` |
| `supplierId` | `int?` | Không | `GreaterThan(0)`, `When(x => x.SupplierId.HasValue)` |
| `allowSizeRounding` | `bool` | Không | — |
| `materialRoutingType` | `string` | Không | — |
| `defaultBinId` | `int?` | Không | — |
| `expiryDate` | `DateOnly?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Material code '{code}' already exists. |
| 422 | `INVALID_PACKING_SIZE` | MasterMaterialSize must be greater than 0.<br>When packing is required, MasterMaterialSize must be at least 1. |
| 422 | `VALIDATION_FAILED` | Invalid MaterialRoutingType '{normalized}'. Allowed values: Normal, Paint, Special.<br>Please select a Default Warehouse (or Destination Warehouse) before assigning a Bin/Location.<br>The selected Bin/Location does not belong to the chosen default/destination warehouse.<br>Supplier #{Value} was not found. |

Ghi audit: `Create`.

#### PUT /api/materials/{id}

Cập nhật vật tư; cần rowVersion lấy từ lần đọc gần nhất.

`UpdateMaterialRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialName` | `string` | Có | `NotEmpty()`, `MaximumLength(200)` |
| `description` | `string?` | Không | `MaximumLength(500)` |
| `categoryId` | `int` | Có | `GreaterThan(0)` |
| `uomId` | `int` | Có | `GreaterThan(0)` |
| `defaultWarehouseId` | `int?` | Không | — |
| `destinationWarehouseId` | `int?` | Không | — |
| `budgetRequired` | `bool` | Có | — |
| `packingRequired` | `bool` | Có | — |
| `masterMaterialSize` | `decimal` | Có | `GreaterThan(0)`, `GreaterThanOrEqualTo(1)`, `When(x => x.PackingRequired)` |
| `fifoRequired` | `bool` | Có | — |
| `standardPrice` | `decimal` | Có | `GreaterThanOrEqualTo(0)` |
| `minStockLevel` | `decimal?` | Không | `GreaterThanOrEqualTo(0)`, `When(x => x.MinStockLevel.HasValue)` |
| `isActive` | `bool` | Có | — |
| `rowVersion` | `string` | Có | `NotEmpty()` |
| `supplierId` | `int?` | Không | `GreaterThan(0)`, `When(x => x.SupplierId.HasValue)` |
| `allowSizeRounding` | `bool` | Không | — |
| `materialRoutingType` | `string` | Không | — |
| `defaultBinId` | `int?` | Không | — |
| `expiryDate` | `DateOnly?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 409 | `CONCURRENCY_CONFLICT` | This material was updated by another user. Please refresh the data and try again. |
| 422 | `INVALID_PACKING_SIZE` | MasterMaterialSize must be greater than 0.<br>When packing is required, MasterMaterialSize must be at least 1. |
| 422 | `VALIDATION_FAILED` | Invalid MaterialRoutingType '{normalized}'. Allowed values: Normal, Paint, Special.<br>Please select a Default Warehouse (or Destination Warehouse) before assigning a Bin/Location.<br>The selected Bin/Location does not belong to the chosen default/destination warehouse.<br>Supplier #{Value} was not found. |

Ghi audit: `Update`.

#### POST /api/materials/{id}/activate

Kích hoạt lại vật tư.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

Ghi audit: `Activate`, `Deactivate`.

#### POST /api/materials/{id}/deactivate

Ngừng sử dụng vật tư (không xóa cứng, giữ nguyên lịch sử giao dịch).

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

Ghi audit: `Activate`, `Deactivate`.

#### GET /api/materials/{id}/uom-conversions

Danh sách quy đổi đơn vị tính (UoM Conversions) của vật tư.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### POST /api/materials/{id}/uom-conversions

Thêm hoặc cập nhật quy đổi đơn vị tính (vd: 1 Thùng = 120 Cái).

`UpsertMaterialUomConversionRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `fromUomId` | `int` | Có | — |
| `toUomId` | `int` | Có | — |
| `conversionFactor` | `decimal` | Có | — |
| `isDefaultPurchaseUom` | `bool` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `VALIDATION_FAILED` | From/To units must differ and conversion factor must be greater than 0. |

#### POST /api/material-categories

Tạo nhóm vật tư

`CreateMaterialCategoryRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `code` | `string` | Có | `NotEmpty()`, `MaximumLength(32)`, `Matches("^[A-Za-z0-9._-]+$")` |
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Material category code '{code}' already exists. |

Ghi audit: `Create`.

#### PUT /api/material-categories/{id}

Sửa nhóm vật tư

`UpdateMaterialCategoryRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `isActive` | `bool` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

Ghi audit: `Update`.

#### POST /api/units-of-measure

Tạo đơn vị tính

`CreateUnitOfMeasureRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `code` | `string` | Có | `NotEmpty()`, `MaximumLength(16)`, `Matches("^[A-Za-z0-9._-]+$")` |
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(64)` |
| `decimalPlaces` | `byte` | Có | `InclusiveBetween((byte)0, (byte)4)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Unit of measure code '{code}' already exists. |

Ghi audit: `Create`.

#### PUT /api/units-of-measure/{id}

Sửa đơn vị tính

`UpdateUnitOfMeasureRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(64)` |
| `decimalPlaces` | `byte` | Có | `InclusiveBetween((byte)0, (byte)4)` |
| `isActive` | `bool` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

Ghi audit: `Update`.

#### GET /api/suppliers/{id}

Chi tiết nhà cung cấp

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### POST /api/suppliers

Tạo nhà cung cấp

`CreateSupplierRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `code` | `string` | Có | `NotEmpty()`, `MaximumLength(32)`, `Matches("^[A-Za-z0-9._-]+$")` |
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(200)` |
| `contactName` | `string?` | Không | `MaximumLength(128)` |
| `email` | `string?` | Không | `MaximumLength(256)`, `EmailAddress()`, `When(x => !string.IsNullOrWhiteSpace(x.Email))` |
| `phone` | `string?` | Không | `MaximumLength(32)` |
| `address` | `string?` | Không | `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Supplier code '{code}' already exists. |

Ghi audit: `Create`.

#### PUT /api/suppliers/{id}

Sửa nhà cung cấp

`UpdateSupplierRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(200)` |
| `contactName` | `string?` | Không | `MaximumLength(128)` |
| `email` | `string?` | Không | `MaximumLength(256)`, `EmailAddress()`, `When(x => !string.IsNullOrWhiteSpace(x.Email))` |
| `phone` | `string?` | Không | `MaximumLength(32)` |
| `address` | `string?` | Không | `MaximumLength(500)` |
| `isActive` | `bool` | Có | — |
| `rowVersion` | `string` | Có | `NotEmpty()` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 409 | `CONCURRENCY_CONFLICT` | This supplier was updated by another user. Please refresh the data and try again. |

Ghi audit: `Update`.

#### POST /api/suppliers/{id}/activate

Dùng lại nhà cung cấp

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

Ghi audit: `Activate`, `Deactivate`.

#### POST /api/suppliers/{id}/deactivate

Ngừng dùng nhà cung cấp

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

Ghi audit: `Activate`, `Deactivate`.

#### GET /api/warehouses/{id}

Chi tiết kho kèm bin

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### POST /api/warehouses

Tạo kho

`CreateWarehouseRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `code` | `string` | Có | `NotEmpty()`, `MaximumLength(32)`, `Matches("^[A-Za-z0-9._-]+$")` |
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `warehouseType` | `string` | Có | `Must(t => WarehouseTypes.All.Contains(t))` |
| `description` | `string?` | Không | `MaximumLength(256)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Warehouse code '{code}' already exists. |
| 422 | `VALIDATION_FAILED` | Invalid warehouse type '{warehouseType}'. Allowed values: {All}. |

Ghi audit: `Create`.

#### PUT /api/warehouses/{id}

Sửa kho

`UpdateWarehouseRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `warehouseType` | `string` | Có | `Must(t => WarehouseTypes.All.Contains(t))` |
| `description` | `string?` | Không | `MaximumLength(256)` |
| `isActive` | `bool` | Có | — |
| `rowVersion` | `string` | Có | `NotEmpty()` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 409 | `CONCURRENCY_CONFLICT` | This warehouse was updated by another user. Please refresh the data and try again. |
| 422 | `VALIDATION_FAILED` | Invalid warehouse type '{warehouseType}'. Allowed values: {All}. |

Ghi audit: `Update`.

#### GET /api/warehouses/{id}/bins

Danh sách vị trí (bin) của một kho.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### POST /api/warehouses/{id}/bins

Thêm vị trí mới vào kho.

`CreateWarehouseBinRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `code` | `string` | Có | `NotEmpty()`, `MaximumLength(32)`, `Matches("^[A-Za-z0-9._-]+$")` |
| `name` | `string?` | Không | `MaximumLength(128)` |
| `zoneCode` | `string?` | Không | — |
| `rackCode` | `string?` | Không | — |
| `shelfLevel` | `string?` | Không | — |
| `binPurpose` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Warehouse {Code} already has bin '{code}'. |
| 422 | `VALIDATION_FAILED` | Invalid bin purpose '{purpose}'. Allowed: {allowedPurposes}. |

Ghi audit: `Create`.

#### GET /api/departments/{id}

Chi tiết phòng ban

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### POST /api/departments

Tạo phòng ban

`CreateDepartmentRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `code` | `string` | Có | `NotEmpty()`, `MaximumLength(32)`, `Matches("^[A-Za-z0-9._-]+$")` |
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `managerUserId` | `int?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Department code '{code}' already exists. |
| 422 | `VALIDATION_FAILED` | Manager user #{id} was not found. |

Ghi audit: `Create`.

#### PUT /api/departments/{id}

Sửa phòng ban

`UpdateDepartmentRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `managerUserId` | `int?` | Không | — |
| `isActive` | `bool` | Có | — |
| `rowVersion` | `string` | Có | `NotEmpty()` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 409 | `CONCURRENCY_CONFLICT` | This department was updated by another user. Please refresh the data and try again. |
| 422 | `VALIDATION_FAILED` | Manager user #{id} was not found. |

Ghi audit: `Update`.

#### GET /api/shortage-reasons/active

Chỉ lý do đang bật, lọc theo phạm vi - dùng cho combobox tablet.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 422 | `VALIDATION_FAILED` | Scope '{scope}' is not valid. Use Picking, Receiving, or Both. |

#### POST /api/shortage-reasons

Tạo lý do thiếu

`CreateShortageReasonRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `nameEn` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `nameVi` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `scope` | `string` | Có | `NotEmpty()`, `Must(ShortageReasonScopes.IsValid)` |
| `sortOrder` | `int?` | Không | `InclusiveBetween(0, 9999)`, `When(x => x.SortOrder.HasValue)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Shortage reason '{nameEn}' already exists for scope {scope}. |
| 422 | `VALIDATION_FAILED` | Scope '{scope}' is not valid. Use Picking, Receiving, or Both. |

Ghi audit: `Create`.

#### PUT /api/shortage-reasons/{id}

Sửa lý do thiếu

`UpdateShortageReasonRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `nameEn` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `nameVi` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `scope` | `string` | Có | `NotEmpty()`, `Must(ShortageReasonScopes.IsValid)` |
| `sortOrder` | `int` | Có | `InclusiveBetween(0, 9999)` |
| `isActive` | `bool` | Có | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `VALIDATION_FAILED` | Scope '{scope}' is not valid. Use Picking, Receiving, or Both. |

Ghi audit: `Update`.

<!-- AUTO:END api MasterData Materials MaterialCategories UnitsOfMeasure Suppliers Warehouses Departments ShortageReasons Lookups -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables MasterData Materials MaterialUomConversions MaterialCategories UnitsOfMeasure Suppliers Warehouses WarehouseBins Departments ShortageReasons SystemConfig MasterImportBatches -->

Database `MMS_MasterData`.

### `Materials`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `MaterialCode` | `NVARCHAR(32)` | Không | — | — |
| `MaterialName` | `NVARCHAR(200)` | Không | — | — |
| `Description` | `NVARCHAR(500)` | Có | — | — |
| `CategoryId` | `INT` | Không | — | — |
| `UomId` | `INT` | Không | — | — |
| `DefaultWarehouseId` | `INT` | Có | — | — |
| `DestinationWarehouseId` | `INT` | Có | — | — |
| `BudgetRequired` | `BIT` | Không | `(1)` | — |
| `PackingRequired` | `BIT` | Không | `(1)` | — |
| `MasterMaterialSize` | `DECIMAL(18,4)` | Không | `(1)` | — |
| `FIFORequired` | `BIT` | Không | `(1)` | — |
| `StandardPrice` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `MinStockLevel` | `DECIMAL(18,4)` | Có | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedBy` | `INT` | Có | — | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `UpdatedBy` | `INT` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `SupplierId` | `INT` | Có | — | — |
| `AllowSizeRounding` | `BIT` | Không | `(0)` | — |
| `MaterialRoutingType` | `NVARCHAR(24)` | Không | `N'Normal'` | — |
| `DefaultBinId` | `INT` | Có | — | — |
| `ExpiryDate` | `DATE` | Có | — | — |
| `RequiresIqc` | `BIT` | Không | `(0)` | — |
| `PickingStrategy` | `NVARCHAR(8)` | Không | `N'FIFO'` | — |
| `MaxStockLevel` | `DECIMAL(18,4)` | Có | — | — |
| `SafetyStockLevel` | `DECIMAL(18,4)` | Có | — | — |
| `ExpiryWarningDays` | `INT` | Không | `(30)` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_Materials_MaterialCode] UNIQUE NONCLUSTERED ([MaterialCode])`
- `CONSTRAINT [CK_Materials_RoutingType] CHECK ([MaterialRoutingType]=N'Special' OR [MaterialRoutingType]=N'Paint' OR [MaterialRoutingType]=N'Normal')`
- `CONSTRAINT [CK_Materials_MasterSize] CHECK ([MasterMaterialSize]>(0))`
- `CONSTRAINT [CK_Materials_StandardPrice] CHECK ([StandardPrice]>=(0))`
- `CONSTRAINT [CK_Materials_MinStock] CHECK ([MinStockLevel] IS NULL OR [MinStockLevel]>=(0))`
- `CONSTRAINT [CK_Materials_PackingSize] CHECK ([PackingRequired]=(0) OR [MasterMaterialSize]>=(1))`
- `CONSTRAINT [CK_Materials_PickingStrategy] CHECK ([PickingStrategy]=N'FEFO' OR [PickingStrategy]=N'FIFO')`
- `CONSTRAINT [FK_Materials_Categories] FOREIGN KEY ([CategoryId]) REFERENCES dbo.[MaterialCategories] ([Id])`
- `CONSTRAINT [FK_Materials_Uom] FOREIGN KEY ([UomId]) REFERENCES dbo.[UnitsOfMeasure] ([Id])`
- `CONSTRAINT [FK_Materials_DefaultWh] FOREIGN KEY ([DefaultWarehouseId]) REFERENCES dbo.[Warehouses] ([Id])`
- `CONSTRAINT [FK_Materials_DestWh] FOREIGN KEY ([DestinationWarehouseId]) REFERENCES dbo.[Warehouses] ([Id])`
- `CONSTRAINT [FK_Materials_DefaultBin] FOREIGN KEY ([DefaultBinId]) REFERENCES dbo.[WarehouseBins] ([Id])`
- `CONSTRAINT [FK_Materials_Suppliers] FOREIGN KEY ([SupplierId]) REFERENCES dbo.[Suppliers] ([Id])`
- `CREATE INDEX [IX_Materials_CategoryId] ON dbo.[Materials] ([CategoryId]) INCLUDE ([MaterialCode], [MaterialName], [IsActive])`
- `CREATE INDEX [IX_Materials_DefaultWarehouseId] ON dbo.[Materials] ([DefaultWarehouseId])`
- `CREATE INDEX [IX_Materials_MaterialName] ON dbo.[Materials] ([MaterialName]) INCLUDE ([MaterialCode], [IsActive])`
- `CREATE INDEX [IX_Materials_SupplierId] ON dbo.[Materials] ([SupplierId]) WHERE ([SupplierId] IS NOT NULL)`

### `MaterialUomConversions`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `MaterialId` | `INT` | Không | — | — |
| `FromUomId` | `INT` | Không | — | — |
| `ToUomId` | `INT` | Không | — | — |
| `ConversionFactor` | `DECIMAL(18,6)` | Không | — | — |
| `IsDefaultPurchaseUom` | `BIT` | Không | `(0)` | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedBy` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_MaterialUomConversions] UNIQUE NONCLUSTERED ([MaterialId], [FromUomId], [ToUomId])`
- `CONSTRAINT [CK_MatUomConv_Factor] CHECK ([ConversionFactor]>(0))`
- `CONSTRAINT [CK_MatUomConv_DiffUom] CHECK ([FromUomId]<>[ToUomId])`
- `CONSTRAINT [FK_MatUomConv_Material] FOREIGN KEY ([MaterialId]) REFERENCES dbo.[Materials] ([Id]) ON DELETE CASCADE`
- `CONSTRAINT [FK_MatUomConv_FromUom] FOREIGN KEY ([FromUomId]) REFERENCES dbo.[UnitsOfMeasure] ([Id])`
- `CONSTRAINT [FK_MatUomConv_ToUom] FOREIGN KEY ([ToUomId]) REFERENCES dbo.[UnitsOfMeasure] ([Id])`
- `CREATE INDEX [IX_MatUomConv_Material] ON dbo.[MaterialUomConversions] ([MaterialId]) WHERE ([IsActive]=(1))`

### `MaterialCategories`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(32)` | Không | — | — |
| `Name` | `NVARCHAR(128)` | Không | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_MaterialCategories_Code] UNIQUE NONCLUSTERED ([Code])`

### `UnitsOfMeasure`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(16)` | Không | — | — |
| `Name` | `NVARCHAR(64)` | Không | — | — |
| `DecimalPlaces` | `TINYINT` | Không | `(0)` | — |
| `IsActive` | `BIT` | Không | `(1)` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_UnitsOfMeasure_Code] UNIQUE NONCLUSTERED ([Code])`
- `CONSTRAINT [CK_UnitsOfMeasure_Decimals] CHECK ([DecimalPlaces]>=(0) AND [DecimalPlaces]<=(4))`

### `Suppliers`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(32)` | Không | — | — |
| `Name` | `NVARCHAR(200)` | Không | — | — |
| `ContactName` | `NVARCHAR(128)` | Có | — | — |
| `Email` | `NVARCHAR(256)` | Có | — | — |
| `Phone` | `NVARCHAR(32)` | Có | — | — |
| `Address` | `NVARCHAR(500)` | Có | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedBy` | `INT` | Có | — | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `UpdatedBy` | `INT` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_Suppliers_Code] UNIQUE NONCLUSTERED ([Code])`

### `Warehouses`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(32)` | Không | — | — |
| `Name` | `NVARCHAR(128)` | Không | — | — |
| `WarehouseType` | `NVARCHAR(32)` | Không | `N'Other'` | — |
| `Description` | `NVARCHAR(256)` | Có | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedBy` | `INT` | Có | — | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `UpdatedBy` | `INT` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_Warehouses_Code] UNIQUE NONCLUSTERED ([Code])`
- `CONSTRAINT [CK_Warehouses_Type] CHECK ([WarehouseType]=N'Other' OR [WarehouseType]=N'Special' OR [WarehouseType]=N'Paint' OR [WarehouseType]=N'GPS')`

### `WarehouseBins`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `WarehouseId` | `INT` | Không | — | — |
| `Code` | `NVARCHAR(32)` | Không | — | — |
| `Name` | `NVARCHAR(128)` | Có | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedBy` | `INT` | Có | — | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `UpdatedBy` | `INT` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `ZoneCode` | `NVARCHAR(32)` | Có | — | — |
| `RackCode` | `NVARCHAR(32)` | Có | — | — |
| `ShelfLevel` | `NVARCHAR(16)` | Có | — | — |
| `BinPurpose` | `NVARCHAR(24)` | Không | `N'Storage'` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_WarehouseBins_Warehouse_Code] UNIQUE NONCLUSTERED ([WarehouseId], [Code])`
- `CONSTRAINT [CK_WarehouseBins_Purpose] CHECK ([BinPurpose]=N'Dispatch' OR [BinPurpose]=N'NG_Scrap' OR [BinPurpose]=N'Quarantine' OR [BinPurpose]=N'Receiving' OR [BinPurpose]=N'Storage')`
- `CONSTRAINT [FK_WarehouseBins_Warehouses] FOREIGN KEY ([WarehouseId]) REFERENCES dbo.[Warehouses] ([Id])`
- `CREATE INDEX [IX_WarehouseBins_WarehouseId] ON dbo.[WarehouseBins] ([WarehouseId]) INCLUDE ([Code], [Name], [IsActive])`

### `Departments`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(32)` | Không | — | — |
| `Name` | `NVARCHAR(128)` | Không | — | — |
| `ManagerUserId` | `INT` | Có | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedBy` | `INT` | Có | — | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `UpdatedBy` | `INT` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_Departments_Code] UNIQUE NONCLUSTERED ([Code])`

### `ShortageReasons`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(16)` | Không | — | — |
| `NameEn` | `NVARCHAR(128)` | Không | — | — |
| `NameVi` | `NVARCHAR(128)` | Không | — | — |
| `Scope` | `NVARCHAR(16)` | Không | `N'Both'` | — |
| `SortOrder` | `INT` | Không | `(0)` | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_ShortageReasons_Code] UNIQUE NONCLUSTERED ([Code])`
- `CONSTRAINT [CK_ShortageReasons_Scope] CHECK ([Scope]=N'Both' OR [Scope]=N'Receiving' OR [Scope]=N'Picking')`
- `CREATE INDEX [IX_ShortageReasons_Scope] ON dbo.[ShortageReasons] ([Scope], [IsActive]) INCLUDE ([SortOrder])`

### `SystemConfig`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `ConfigKey` | `NVARCHAR(128)` | Không | — | — |
| `ConfigValue` | `NVARCHAR(512)` | Không | — | — |
| `ValueType` | `NVARCHAR(16)` | Không | `N'string'` | — |
| `Description` | `NVARCHAR(256)` | Có | — | — |
| `UpdatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedBy` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_SystemConfig_ValueType] CHECK ([ValueType]=N'json' OR [ValueType]=N'bool' OR [ValueType]=N'decimal' OR [ValueType]=N'int' OR [ValueType]=N'string')`

### `MasterImportBatches`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `ImportBatchId` | `UNIQUEIDENTIFIER` | Không | — | — |
| `EntityName` | `NVARCHAR(32)` | Không | — | — |
| `TotalRows` | `INT` | Không | — | — |
| `CreatedCount` | `INT` | Không | — | — |
| `UpdatedCount` | `INT` | Không | — | — |
| `FailedCount` | `INT` | Không | — | — |
| `AffectedRows` | `INT` | Không | — | — |
| `ImportedByUserId` | `INT` | Có | — | — |
| `MergedAt` | `DATETIME2(3)` | Không | `SYSUTCDATETIME()` | — |

<!-- AUTO:END tables MasterData Materials MaterialUomConversions MaterialCategories UnitsOfMeasure Suppliers Warehouses WarehouseBins Departments ShortageReasons SystemConfig MasterImportBatches -->

## 6. Phụ thuộc và điểm cần biết

- **Nghe:** `identity.user.changed`, `identity.role-permissions.changed`.
- **Phát:** bảy event `masterdata.*`; xem [00_OVERVIEW](00_OVERVIEW_AND_CONVENTIONS.md).
- Đổi giá chuẩn của vật tư không làm đổi giá trên phiếu đã lập: phiếu chụp giá lúc tạo.

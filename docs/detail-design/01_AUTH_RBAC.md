# 01 — Đăng nhập, người dùng, vai trò và quyền

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Identity/MMS.Identity.Api`, cổng dev 5101 |
| Màn hình | `frontend/mms-web/src/app/features/login`, `system/users`, `system/roles` |
| Test | `CrossServiceTests` (token, đổi quyền), `BusinessRuleTests` AUTH-01, 02, 05 |

## 1. Phạm vi

Identity là nơi duy nhất giữ mật khẩu, khóa ký token và quyết định ai có quyền gì. Các service khác không hỏi Identity ở mỗi request: chúng tự kiểm chữ ký token bằng khóa công khai và tự kiểm quyền trên bản sao.

## 2. Trạng thái

| Đối tượng | Trạng thái |
|---|---|
| Người dùng, vai trò | `IsActive` = 1 hoặc 0. Khóa chứ không xóa, vì chứng từ cũ còn trỏ tới |
| Refresh token | Còn hạn → `Rotated` khi làm mới, `Logout` khi đăng xuất, hoặc bị thu hồi hàng loạt khi phát hiện dùng lại |

## 3. Quy tắc nghiệp vụ

**Đăng nhập**

- Sai mật khẩu và tài khoản không tồn tại trả cùng một thông báo, để người ngoài không dò được tên tài khoản. Cả hai đều ghi audit.
- Gateway giới hạn 20 lần đăng nhập mỗi phút cho một địa chỉ IP (`RateLimit:LoginPerMinute`); quá thì trả 429.
- Access token ký RS256, sống 60 phút. Refresh token sống 7 ngày, database chỉ lưu hash.

**Làm mới và đăng xuất**

- Mỗi refresh token dùng đúng một lần. Hai tab cùng làm mới thì chỉ một tab được, nhờ `UPDATE` có điều kiện `RevokedAt IS NULL`.
- Token đã thu hồi mà có người đem dùng lại được coi là bị lộ: thu hồi mọi phiên của người đó.
- Đăng xuất đưa mã `jti` của access token vào danh sách chặn trên Redis tới khi token hết hạn. Mọi service đọc chung danh sách này, nên token chết ngay ở khắp nơi.

**Khóa công khai**

- `GET /.well-known/openid-configuration` và `/.well-known/jwks.json` chỉ mở trong mạng nội bộ; gateway không định tuyến hai đường này.
- Đổi khóa ký là mọi người phải đăng nhập lại. Cách làm: [vận hành, mục 6](../OPERATIONS_AND_CUTOVER.md).

**Quyền**

- Controller khai *policy*, mỗi policy tương ứng vài *mã quyền*; người dùng có một trong các mã đó là qua. Mỗi service tự khai bản đồ của mình ở `Common/Policies.cs`.
- Admin luôn đủ quyền. Chỉ Admin gán được vai trò Admin, và không ai tự gỡ quyền Admin của mình qua file Excel.
- Admin đổi quyền của vai trò thì `RolePermissionsChanged` đi tới mọi service. Bản chạy nhiều pod có cache 10 giây, nên chậm nhất khoảng 10 giây là có hiệu lực khắp nơi; người dùng không phải đăng nhập lại.
- Khóa tài khoản chặn lần đăng nhập và lần làm mới kế tiếp. Access token đang có vẫn dùng được tới khi hết hạn, tối đa 60 phút.

## 4. API

<!-- AUTO:BEGIN api Identity Auth Users Roles RoleLookup -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `POST /api/auth/login` | Đăng nhập bằng tên đăng nhập và mật khẩu. | — | — | Không cần đăng nhập |
| `POST /api/auth/refresh` | Đổi refresh token lấy cặp token mới; token cũ bị thu hồi ngay. | — | — | Không cần đăng nhập |
| `POST /api/auth/logout` | Đăng xuất và thu hồi refresh token hiện tại. | — | — | Mọi người đã đăng nhập |
| `GET /api/auth/me` | Thông tin người dùng đang đăng nhập, dùng để dựng menu theo quyền. | — | — | Mọi người đã đăng nhập |
| `GET /api/users` | Tìm người dùng | `User.Read` | `Users.View` | Admin |
| `GET /api/users/{id}` | Chi tiết người dùng | `User.Read` | `Users.View` | Admin |
| `POST /api/users` | Tạo người dùng | `User.Create` | `Users.Create` | Admin |
| `PUT /api/users/{id}` | Sửa người dùng | `User.Update` | `Users.Update` | Admin |
| `POST /api/users/{id}/activate` | Mở khóa tài khoản | `User.Update` | `Users.Update` | Admin |
| `POST /api/users/{id}/deactivate` | Khóa tài khoản | `User.Update` | `Users.Update` | Admin |
| `POST /api/users/{id}/reset-password` | Đặt lại mật khẩu | `User.Update` | `Users.Update` | Admin |
| `GET /api/roles` | Danh sách vai trò kèm quyền | `User.Manage` | `Users.View`, `Users.Create`, `Users.Update`, `Roles.View`, `Roles.Create`, `Roles.Update` | Admin |
| `GET /api/roles/permissions` | Danh sách toàn bộ quyền Menu & Nút bấm trong hệ thống để dựng ma trận phân quyền. | `User.Manage` | `Users.View`, `Users.Create`, `Users.Update`, `Roles.View`, `Roles.Create`, `Roles.Update` | Admin |
| `POST /api/roles` | Tạo vai trò mới kèm ma trận quyền động. | `Roles.Create` | `Roles.Create` | Admin |
| `PUT /api/roles/{id}` | Cập nhật thông tin và/hoặc ma trận phân quyền (Menu + Nút bấm) của vai trò. | `Roles.Update` | `Roles.Update` | Admin |
| `GET /api/lookups/roles` | Vai trò cho ô chọn | `MasterData.Read` | `Materials.View`, `Categories.View`, `Uoms.View`, `Suppliers.View`, `Warehouses.View`, `Departments.View`, `ShortageReasons.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### POST /api/auth/login

Đăng nhập bằng tên đăng nhập và mật khẩu.

`LoginRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `userName` | `string` | Có | `NotEmpty()`, `MaximumLength(64)` |
| `password` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `INVALID_CREDENTIALS` | Invalid username or password. |
| 401 | `USER_INACTIVE` | Account has been locked. |

Ghi audit: `Login`, `LoginFailed`.

#### POST /api/auth/refresh

Đổi refresh token lấy cặp token mới; token cũ bị thu hồi ngay.

`RefreshTokenRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `refreshToken` | `string` | Có | `NotEmpty()`, `MaximumLength(512)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `REFRESH_TOKEN_EXPIRED` | Session has expired. |
| 401 | `REFRESH_TOKEN_INVALID` | Invalid refresh token. |
| 401 | `USER_INACTIVE` | Account has been locked. |

Ghi audit: `TokenRefresh`.

#### POST /api/auth/logout

Đăng xuất và thu hồi refresh token hiện tại.

`LogoutRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `refreshToken` | `string?` | Không | — |

Ghi audit: `Logout`.

#### GET /api/auth/me

Thông tin người dùng đang đăng nhập, dùng để dựng menu theo quyền.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `UNAUTHORIZED` | Not authenticated. |
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### GET /api/users/{id}

Chi tiết người dùng

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

#### POST /api/users

Tạo người dùng

`CreateUserRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `userName` | `string` | Có | `NotEmpty()`, `MaximumLength(64)`, `Matches("^[A-Za-z0-9._-]+$")` |
| `password` | `string` | Có | `NotEmpty()`, `MinimumLength(6)`, `MaximumLength(128)` |
| `fullName` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `email` | `string` | Có | `NotEmpty()`, `MaximumLength(256)`, `EmailAddress()` |
| `departmentId` | `int?` | Không | — |
| `phoneNumber` | `string?` | Không | `MaximumLength(32)` |
| `roleIds` | `IReadOnlyList<int>` | Có | `NotEmpty()` |
| `mustChangePassword` | `bool` | Không | — |
| `jobTitle` | `string?` | Không | `MaximumLength(128)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `FORBIDDEN` | Only an Admin can modify an account that holds the Admin role.<br>Only an Admin can grant the Admin role. |
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Username '{userName}' already exists. |
| 422 | `VALIDATION_FAILED` | User must be assigned at least one role.<br>One or more selected roles do not exist or are inactive. |

Phát event: `identity.user.changed`.

Ghi audit: `Create`.

#### PUT /api/users/{id}

Sửa người dùng

`UpdateUserRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `fullName` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `email` | `string` | Có | `NotEmpty()`, `MaximumLength(256)`, `EmailAddress()` |
| `departmentId` | `int?` | Không | — |
| `phoneNumber` | `string?` | Không | `MaximumLength(32)` |
| `isActive` | `bool` | Có | — |
| `mustChangePassword` | `bool` | Có | — |
| `roleIds` | `IReadOnlyList<int>` | Có | `NotEmpty()` |
| `rowVersion` | `string` | Có | `NotEmpty()` |
| `jobTitle` | `string?` | Không | `MaximumLength(128)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `FORBIDDEN` | Only an Admin can modify an account that holds the Admin role.<br>Only an Admin can grant the Admin role. |
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 409 | `CONCURRENCY_CONFLICT` | This account was updated by another user. Please refresh the data and try again. |
| 422 | `VALIDATION_FAILED` | You cannot deactivate your own currently signed-in account.<br>You cannot remove the Admin role from your own account.<br>User must be assigned at least one role.<br>One or more selected roles do not exist or are inactive. |

Phát event: `identity.user.changed`.

Ghi audit: `Update`.

#### POST /api/users/{id}/activate

Mở khóa tài khoản

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `FORBIDDEN` | Only an Admin can modify an account that holds the Admin role.<br>Only an Admin can grant the Admin role. |
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `VALIDATION_FAILED` | You cannot deactivate your own currently signed-in account. |

Phát event: `identity.user.changed`.

Ghi audit: `Activate`, `Deactivate`.

#### POST /api/users/{id}/deactivate

Khóa tài khoản

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `FORBIDDEN` | Only an Admin can modify an account that holds the Admin role.<br>Only an Admin can grant the Admin role. |
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `VALIDATION_FAILED` | You cannot deactivate your own currently signed-in account. |

Phát event: `identity.user.changed`.

Ghi audit: `Activate`, `Deactivate`.

#### POST /api/users/{id}/reset-password

Đặt lại mật khẩu

`ResetUserPasswordRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `newPassword` | `string` | Có | `NotEmpty()`, `MinimumLength(6)`, `MaximumLength(128)` |
| `mustChangePassword` | `bool` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `FORBIDDEN` | Only an Admin can modify an account that holds the Admin role.<br>Only an Admin can grant the Admin role. |
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |

Ghi audit: `Update`.

#### POST /api/roles

Tạo vai trò mới kèm ma trận quyền động.

`CreateRoleRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `code` | `string` | Có | `NotEmpty()`, `MaximumLength(64)`, `Matches("^[A-Za-z0-9_]+$")` |
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `description` | `string?` | Không | `MaximumLength(256)` |
| `isActive` | `bool` | Không | — |
| `permissionCodes` | `IReadOnlyList<string>?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `DUPLICATE_CODE` | Role code '{code}' already exists. |

Phát event: `identity.role-permissions.changed`.

Ghi audit: `Create`.

#### PUT /api/roles/{id}

Cập nhật thông tin và/hoặc ma trận phân quyền (Menu + Nút bấm) của vai trò.

`UpdateRoleRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `name` | `string` | Có | `NotEmpty()`, `MaximumLength(128)` |
| `description` | `string?` | Không | `MaximumLength(256)` |
| `isActive` | `bool` | Có | — |
| `permissionCodes` | `IReadOnlyList<string>?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `VALIDATION_FAILED` | Cannot deactivate the system Admin role. |

Phát event: `identity.role-permissions.changed`.

Ghi audit: `Update`.

<!-- AUTO:END api Identity Auth Users Roles RoleLookup -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Identity Users Roles UserRoles Permissions RolePermissions RefreshTokens -->

Database `MMS_Identity`.

### `Users`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `UserName` | `NVARCHAR(64)` | Không | — | — |
| `PasswordHash` | `NVARCHAR(256)` | Không | — | — |
| `FullName` | `NVARCHAR(128)` | Không | — | — |
| `Email` | `NVARCHAR(256)` | Không | — | — |
| `DepartmentId` | `INT` | Có | — | — |
| `PhoneNumber` | `NVARCHAR(32)` | Có | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `MustChangePassword` | `BIT` | Không | `(0)` | — |
| `LastLoginAt` | `DATETIME2(3)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedBy` | `INT` | Có | — | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `UpdatedBy` | `INT` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `JobTitle` | `NVARCHAR(100)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_Users_UserName] UNIQUE NONCLUSTERED ([UserName])`
- `CREATE INDEX [IX_Users_DepartmentId] ON dbo.[Users] ([DepartmentId]) INCLUDE ([FullName], [Email], [IsActive])`
- `CREATE INDEX [IX_Users_Email] ON dbo.[Users] ([Email])`

### `Roles`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(32)` | Không | — | — |
| `Name` | `NVARCHAR(128)` | Không | — | — |
| `Description` | `NVARCHAR(256)` | Có | — | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_Roles_Code] UNIQUE NONCLUSTERED ([Code])`

### `UserRoles`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `UserId` | `INT` | Không | — | — |
| `RoleId` | `INT` | Không | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [FK_UserRoles_Users] FOREIGN KEY ([UserId]) REFERENCES dbo.[Users] ([Id]) ON DELETE CASCADE`
- `CONSTRAINT [FK_UserRoles_Roles] FOREIGN KEY ([RoleId]) REFERENCES dbo.[Roles] ([Id])`

### `Permissions`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `Code` | `NVARCHAR(64)` | Không | — | — |
| `ModuleGroup` | `NVARCHAR(32)` | Không | — | — |
| `MenuKey` | `NVARCHAR(48)` | Không | — | — |
| `MenuLabel` | `NVARCHAR(100)` | Không | — | — |
| `ActionType` | `NVARCHAR(24)` | Không | — | — |
| `Name` | `NVARCHAR(128)` | Không | — | — |
| `Description` | `NVARCHAR(256)` | Có | — | — |
| `SortOrder` | `INT` | Không | `(0)` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_Permissions_Code] UNIQUE NONCLUSTERED ([Code])`

### `RolePermissions`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `RoleId` | `INT` | Không | — | — |
| `PermissionId` | `INT` | Không | — | — |
| `GrantedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `GrantedByUserId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [FK_RolePermissions_Role] FOREIGN KEY ([RoleId]) REFERENCES dbo.[Roles] ([Id]) ON DELETE CASCADE`
- `CONSTRAINT [FK_RolePermissions_Perm] FOREIGN KEY ([PermissionId]) REFERENCES dbo.[Permissions] ([Id]) ON DELETE CASCADE`

### `RefreshTokens`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `BIGINT` | Không | — | IDENTITY |
| `UserId` | `INT` | Không | — | — |
| `TokenHash` | `NVARCHAR(128)` | Không | — | — |
| `ExpiresAt` | `DATETIME2(3)` | Không | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedByIp` | `NVARCHAR(64)` | Có | — | — |
| `DeviceId` | `NVARCHAR(128)` | Có | — | — |
| `RevokedAt` | `DATETIME2(3)` | Có | — | — |
| `RevokedReason` | `NVARCHAR(128)` | Có | — | — |
| `ReplacedByTokenHash` | `NVARCHAR(128)` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_RefreshTokens_TokenHash] UNIQUE NONCLUSTERED ([TokenHash])`
- `CONSTRAINT [FK_RefreshTokens_Users] FOREIGN KEY ([UserId]) REFERENCES dbo.[Users] ([Id]) ON DELETE CASCADE`
- `CREATE INDEX [IX_RefreshTokens_UserId_Active] ON dbo.[RefreshTokens] ([UserId], [ExpiresAt]) WHERE ([RevokedAt] IS NULL)`

<!-- AUTO:END tables Identity Users Roles UserRoles Permissions RolePermissions RefreshTokens -->

## 6. Phụ thuộc và điểm cần biết

- **Nghe:** `masterdata.department.changed`, giữ `DepartmentReplicas` để hiện tên phòng.
- **Phát:** `identity.user.changed`, `identity.role-permissions.changed`.
- **Tài khoản mẫu** chỉ sinh khi `DemoUsers:Enabled = true`. Môi trường thật phải tắt.
- Nhập, xuất Excel cho người dùng và vai trò: xem [02_MASTER_DATA](02_MASTER_DATA.md).

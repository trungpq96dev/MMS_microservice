# 04 — Yêu cầu xuất và ma trận duyệt

| Mục | Nội dung |
|---|---|
| Service | `src/Services/Requisition/MMS.Requisition.Api`, cổng dev 5103 |
| Màn hình | `frontend/mms-web/src/app/features/outbound/issue-requests` |
| Test | `IssueFlowTests`, `BusinessRuleTests` ISS-01 tới ISS-07 |

## 1. Phạm vi

Từ lúc người dùng xin vật tư tới lúc GPS duyệt. Sau đó phiếu sang kho dưới dạng lệnh lấy hàng; xem [05_PICKING](05_PICKING.md).

## 2. Trạng thái

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Submitted: người tạo gửi
    Submitted --> LeaderApproved: Leader duyệt, giữ tiền
    Submitted --> LeaderRejected: Leader từ chối
    LeaderApproved --> GPSApproved: GPS duyệt
    LeaderApproved --> GPSRejected: GPS từ chối, hoàn tiền
    Draft --> Cancelled
    Submitted --> Cancelled
    LeaderApproved --> Cancelled: hoàn tiền
    GPSApproved --> CancelRequested: xin hủy
    CancelRequested --> Cancelled: kho đồng ý, hoàn tiền
    CancelRequested --> GPSApproved: kho từ chối
```

Tiến độ lấy hàng là cột riêng (`FulfillmentStatus`): `NotStarted`, `Picking`, `PartiallyIssued`, `Completed`. Kho báo sang bằng event.

## 3. Quy tắc nghiệp vụ

**Lập phiếu**

- Phiếu có ít nhất một dòng, mỗi vật tư một dòng, số lượng lớn hơn 0.
- Vật tư ngừng dùng hoặc hết hạn không đưa vào phiếu được.
- Vật tư sơn đi kho sơn, không trộn chung phiếu với vật tư thường.
- Phiếu chụp đơn giá và các cờ (ngân sách, đóng kiện, FIFO) lúc lập.
- Chỉ sửa và xóa được khi còn `Draft`; chỉ chủ phiếu hoặc Admin làm được.

**Ai duyệt**

Người duyệt được chọn lúc *gửi*, theo thứ tự:

1. Quy tắc đích danh người tạo.
2. Quy tắc theo phòng ban và chức vụ.
3. Quy tắc mặc định của phòng.
4. Không có quy tắc: trưởng phòng nếu người đó là Leader đang hoạt động, không thì Leader đầu tiên của phòng.

Quy tắc có độ ưu tiên; số nhỏ thắng. Sửa quy tắc sau đó không đổi người duyệt của phiếu đã gửi, trừ người dự phòng: người này được tra lại lúc duyệt.

- Chỉ Leader được phân, người dự phòng hoặc Admin duyệt được. Leader cùng phòng nhưng không được phân cũng bị chặn.
- GPS được phân đích danh thì chỉ người đó hoặc Admin duyệt được.
- Từ chối luôn phải có lý do.

**Hủy phiếu đã duyệt**

Kho mới biết đã ai động vào hàng chưa, nên Requisition hỏi kho rồi chờ:

- Kho đồng ý khi chưa có lần quét nào và không ai giữ phiên. Phiếu thành `Cancelled`, hoàn đủ tiền.
- Kho từ chối thì phiếu về `GPSApproved` kèm lý do, tiền vẫn giữ.
- Lệnh hủy đến kho trước lệnh duyệt thì kho ghi nhớ và không mở phiếu nữa.

## 4. API

<!-- AUTO:BEGIN api Requisition IssueRequests IssueApprovalRules -->

### Danh sách

| API | Việc | Policy | Quyền (có một là đủ) | Vai trò mặc định |
|---|---|---|---|---|
| `GET /api/issue-requests` | Danh sách yêu cầu xuất. pendingForLevel = Leader hoặc GPS để lấy đúng hàng chờ duyệt của từng cấp. | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/issue-requests/{id}` | Chi tiết yêu cầu kèm dòng vật tư và lịch sử phê duyệt. | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/issue-requests/{id}/budget-preview` | Xem trước ngân sách cho một yêu cầu: còn bao nhiêu, cần bao nhiêu, thiếu bao nhiêu. Chỉ để hiển thị, quyết định thật chốt lại lúc Leader duyệt. | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/issue-requests` | Tạo yêu cầu mới, luôn ở trạng thái nháp. | `Request.Create` | `IssueRequests.Create` | Admin, Requester |
| `PUT /api/issue-requests/{id}` | Sửa bản nháp; cần rowVersion của lần đọc gần nhất. | `Request.Create` | `IssueRequests.Create` | Admin, Requester |
| `POST /api/issue-requests/{id}/submit` | Submit để chuyển sang hàng chờ Leader duyệt. | `Request.Create` | `IssueRequests.Create` | Admin, Requester |
| `POST /api/issue-requests/{id}/leader-approve` | Leader duyệt: kiểm tra và giữ chỗ ngân sách. | `Approval.Leader` | `Approvals.Leader` | Admin, Leader |
| `POST /api/issue-requests/{id}/leader-reject` | Leader từ chối: không trừ ngân sách, bắt buộc có lý do. | `Approval.Leader` | `Approvals.Leader` | Admin, Leader |
| `POST /api/issue-requests/{id}/gps-approve` | GPS duyệt: không trừ ngân sách lần hai. | `Approval.GPS` | `Approvals.GPS` | Admin, GPS |
| `POST /api/issue-requests/{id}/gps-reject` | GPS từ chối: hoàn toàn bộ khoản đã giữ chỗ, đúng một lần. | `Approval.GPS` | `Approvals.GPS` | Admin, GPS |
| `POST /api/issue-requests/{id}/cancel` | Hủy phiếu, hoàn tiền nếu đã giữ. Phiếu GPS đã duyệt thì phải chờ kho trả lời | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `DELETE /api/issue-requests/{id}` | Xóa hẳn phiếu yêu cầu xuất kho khi còn ở trạng thái Draft. | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `GET /api/issue-approval-rules` | Danh sách quy tắc, lọc theo từng cột của bảng (không có ô tìm kiếm gộp). | `ApprovalMatrix.View` | `ApprovalMatrix.View` | Admin, Leader, GPS, PM |
| `GET /api/issue-approval-rules/export` | Xuất Excel đúng những dòng đang lọc. | `ApprovalMatrix.View` | `ApprovalMatrix.View` | Admin, Leader, GPS, PM |
| `GET /api/issue-approval-rules/resolve` | Tra cứu Sếp duyệt & GPS phụ trách của user hiện tại (hoặc userId chỉ định). | `Request.Read` | `IssueRequests.View`, `InboundRequests.View` | Admin, Requester, Leader, GPS, WarehouseStaff, Accounting, PM, WarehouseManager, Buyer, Viewer |
| `POST /api/issue-approval-rules` | Tạo quy tắc duyệt | `ApprovalMatrix.Create` | `ApprovalMatrix.Create` | Admin, PM |
| `PUT /api/issue-approval-rules/{id}` | Sửa quy tắc duyệt | `ApprovalMatrix.Update` | `ApprovalMatrix.Create`, `ApprovalMatrix.Update`, `ApprovalMatrix.Delete` | Admin, PM |
| `DELETE /api/issue-approval-rules/{id}` | Xóa quy tắc duyệt | `ApprovalMatrix.Delete` | `ApprovalMatrix.Delete` | Admin, PM |

Danh sách vai trò lấy từ dữ liệu mẫu; Admin đổi được trên giao diện.

### Chi tiết

#### GET /api/issue-requests/{id}

Chi tiết yêu cầu kèm dòng vật tư và lịch sử phê duyệt.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department and you do not have permission to view it. |
| 403 | `FORBIDDEN` | You do not have permission to view draft issue requests.<br>GPS can only view issue requests that have been approved by a Leader.<br>You do not have permission to view unsubmitted drafts.<br>This request falls under another approver's scope.<br>Warehouse staff can only view GPS-approved issue requests.<br>You do not have permission to view this issue request. |
| 403 | `NOT_REQUEST_OWNER` | You can only view issue requests that you created. |
| 404 | `NOT_FOUND` | Issue request not found. |

#### GET /api/issue-requests/{id}/budget-preview

Xem trước ngân sách cho một yêu cầu: còn bao nhiêu, cần bao nhiêu, thiếu bao nhiêu. Chỉ để hiển thị, quyết định thật chốt lại lúc Leader duyệt.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department and you do not have permission to view it. |
| 403 | `FORBIDDEN` | You do not have permission to view draft issue requests.<br>GPS can only view issue requests that have been approved by a Leader.<br>You do not have permission to view unsubmitted drafts.<br>This request falls under another approver's scope.<br>Warehouse staff can only view GPS-approved issue requests.<br>You do not have permission to view this issue request. |
| 403 | `NOT_REQUEST_OWNER` | You can only view issue requests that you created. |
| 404 | `NOT_FOUND` | Issue request not found. |

#### POST /api/issue-requests

Tạo yêu cầu mới, luôn ở trạng thái nháp.

`CreateIssueRequestRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `warehouseId` | `int` | Có | `GreaterThan(0)` |
| `requiredDate` | `DateOnly?` | Không | — |
| `purpose` | `string` | Có | `NotEmpty()`, `MaximumLength(500)` |
| `notes` | `string?` | Không | `MaximumLength(1000)` |
| `lines` | `IReadOnlyList<IssueRequestLineInput>` | Có | `NotEmpty()`, `SetValidator(new IssueRequestLineInputValidator())` |
| `costCenterId` | `int?` | Không | — |
| `wbsCodeId` | `int?` | Không | — |

`IssueRequestLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | `GreaterThan(0)` |
| `requestedQuantity` | `decimal` | Có | `GreaterThan(0)`, `LessThanOrEqualTo(1_000_000)` |
| `requiredDate` | `DateOnly?` | Không | — |
| `note` | `string?` | Không | `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `UNAUTHORIZED` | Not authenticated. |
| 404 | `NOT_FOUND` | User not found.<br>Material #{MaterialId} was not found.<br>Warehouse #{warehouseId} was not found. |
| 422 | `BUDGET_NOT_CONFIGURED` | No open budget period is configured for today. |
| 422 | `DEPARTMENT_MISMATCH` | Your account is not assigned to any department and cannot create issue requests. |
| 422 | `MATERIAL_INACTIVE` | Material {MaterialCode} is inactive.<br>Material {MaterialCode} has expired ({Value}). |
| 422 | `MATERIAL_ROUTING_MISMATCH` | Cannot mix Paint materials (Paint Warehouse) with standard materials (GPS) in the same request. Please split into separate requests.<br>Paint material {MaterialCode} must use the Paint Warehouse ({DestinationWarehouseCode}). |
| 422 | `REQUEST_EMPTY` | Issue request must contain at least one material line. |
| 422 | `VALIDATION_FAILED` | Each material can appear only once in an issue request.<br>Warehouse {Code} is inactive. |

Phát event: `requisition.issue-request.notice`.

Ghi audit: `Create`.

#### PUT /api/issue-requests/{id}

Sửa bản nháp; cần rowVersion của lần đọc gần nhất.

`UpdateIssueRequestRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `warehouseId` | `int` | Có | `GreaterThan(0)` |
| `requiredDate` | `DateOnly?` | Không | — |
| `purpose` | `string` | Có | `NotEmpty()`, `MaximumLength(500)` |
| `notes` | `string?` | Không | `MaximumLength(1000)` |
| `lines` | `IReadOnlyList<IssueRequestLineInput>` | Có | `NotEmpty()`, `SetValidator(new IssueRequestLineInputValidator())` |
| `rowVersion` | `string` | Có | `NotEmpty()` |
| `costCenterId` | `int?` | Không | — |
| `wbsCodeId` | `int?` | Không | — |

`IssueRequestLineInput`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `materialId` | `int` | Có | `GreaterThan(0)` |
| `requestedQuantity` | `decimal` | Có | `GreaterThan(0)`, `LessThanOrEqualTo(1_000_000)` |
| `requiredDate` | `DateOnly?` | Không | — |
| `note` | `string?` | Không | `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_REQUEST_OWNER` | Only the requester can perform this action on the request. |
| 404 | `NOT_FOUND` | Material #{MaterialId} was not found.<br>Warehouse #{warehouseId} was not found.<br>Issue request not found. |
| 409 | `CONCURRENCY_CONFLICT` | This request was updated by another user. Please refresh and try again. |
| 422 | `MATERIAL_INACTIVE` | Material {MaterialCode} is inactive.<br>Material {MaterialCode} has expired ({Value}). |
| 422 | `MATERIAL_ROUTING_MISMATCH` | Cannot mix Paint materials (Paint Warehouse) with standard materials (GPS) in the same request. Please split into separate requests.<br>Paint material {MaterialCode} must use the Paint Warehouse ({DestinationWarehouseCode}). |
| 422 | `REQUEST_EMPTY` | Issue request must contain at least one material line. |
| 422 | `REQUEST_NOT_EDITABLE` | Only draft requests can be edited. |
| 422 | `VALIDATION_FAILED` | Each material can appear only once in an issue request.<br>Warehouse {Code} is inactive. |

Ghi audit: `Update`.

#### POST /api/issue-requests/{id}/submit

Submit để chuyển sang hàng chờ Leader duyệt.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_REQUEST_OWNER` | Only the requester can perform this action on the request. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request was just processed by another user. Please refresh to see the latest status. |
| 422 | `INVALID_STATUS_TRANSITION` | Request is currently in '{ApprovalStatus}' status and cannot perform this action. |
| 422 | `REQUEST_EMPTY` | Issue request has no material lines. |

Phát event: `requisition.issue-request.notice`.

Ghi audit: `Submit`.

#### POST /api/issue-requests/{id}/leader-approve

Leader duyệt: kiểm tra và giữ chỗ ngân sách.

`ApprovalDecisionRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `comment` | `string?` | Không | `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `UNAUTHORIZED` | Not authenticated. |
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department; only the assigned Leader can approve it.<br>This request belongs to another department; only that department's Leader can approve it. |
| 403 | `FORBIDDEN` | This request is assigned to another approver under the Issue Approval Matrix. |
| 404 | `BUDGET_NOT_CONFIGURED` | Budget period not found. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `BUDGET_ALREADY_RESERVED` | Budget has already been reserved for this request. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request was just processed by another user. Please refresh to see the latest status. |
| 422 | `BUDGET_INSUFFICIENT` | Insufficient department budget. Available {AvailableAmount}, required {amount}, shortfall {AvailableAmount}. |
| 422 | `BUDGET_NOT_CONFIGURED` | Department does not have a budget allocated for this period. |
| 422 | `BUDGET_PERIOD_CLOSED` | Budget period {Code} is closed; no new transactions are allowed. |
| 422 | `INVALID_STATUS_TRANSITION` | Request is currently in '{ApprovalStatus}' status and cannot perform this action. |

Phát event: `requisition.issue-request.notice`.

Ghi audit: `Approve`, `BudgetReserve`.

#### POST /api/issue-requests/{id}/leader-reject

Leader từ chối: không trừ ngân sách, bắt buộc có lý do.

`ApprovalDecisionRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `comment` | `string?` | Không | `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `UNAUTHORIZED` | Not authenticated. |
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department; only the assigned Leader can approve it.<br>This request belongs to another department; only that department's Leader can approve it. |
| 403 | `FORBIDDEN` | This request is assigned to another GPS approver under the Issue Approval Matrix.<br>This request is assigned to another approver under the Issue Approval Matrix. |
| 404 | `BUDGET_NOT_CONFIGURED` | Budget period not found. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `BUDGET_ALREADY_REFUNDED` | Budget has already been refunded for this request. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request was just processed by another user. Please refresh to see the latest status. |
| 422 | `BUDGET_NOT_CONFIGURED` | Department does not have a budget allocated for this period. |
| 422 | `BUDGET_PERIOD_CLOSED` | Budget period {Code} is closed; no new transactions are allowed. |
| 422 | `INVALID_STATUS_TRANSITION` | Request is currently in '{ApprovalStatus}' status and cannot perform this action. |
| 422 | `REASON_REQUIRED` | Rejection reason is required. |

Phát event: `requisition.issue-request.notice`.

Ghi audit: `Reject`, `BudgetRefund`.

#### POST /api/issue-requests/{id}/gps-approve

GPS duyệt: không trừ ngân sách lần hai.

`ApprovalDecisionRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `comment` | `string?` | Không | `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `UNAUTHORIZED` | Not authenticated. |
| 403 | `FORBIDDEN` | This request is assigned to another GPS approver under the Issue Approval Matrix. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request was just processed by another user. Please refresh to see the latest status. |
| 422 | `INVALID_STATUS_TRANSITION` | Request is currently in '{ApprovalStatus}' status and cannot perform this action. |
| 422 | `MATERIAL_INACTIVE` | Material {MaterialCode} is inactive and cannot be approved for issue. The requester must create a new request. |

Phát event: `requisition.issue-request.notice`, `requisition.issue-request.approved`.

Ghi audit: `Approve`.

#### POST /api/issue-requests/{id}/gps-reject

GPS từ chối: hoàn toàn bộ khoản đã giữ chỗ, đúng một lần.

`ApprovalDecisionRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `comment` | `string?` | Không | `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 401 | `UNAUTHORIZED` | Not authenticated. |
| 403 | `DEPARTMENT_MISMATCH` | This request belongs to another department; only the assigned Leader can approve it.<br>This request belongs to another department; only that department's Leader can approve it. |
| 403 | `FORBIDDEN` | This request is assigned to another GPS approver under the Issue Approval Matrix.<br>This request is assigned to another approver under the Issue Approval Matrix. |
| 404 | `BUDGET_NOT_CONFIGURED` | Budget period not found. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `BUDGET_ALREADY_REFUNDED` | Budget has already been refunded for this request. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request was just processed by another user. Please refresh to see the latest status. |
| 422 | `BUDGET_NOT_CONFIGURED` | Department does not have a budget allocated for this period. |
| 422 | `BUDGET_PERIOD_CLOSED` | Budget period {Code} is closed; no new transactions are allowed. |
| 422 | `INVALID_STATUS_TRANSITION` | Request is currently in '{ApprovalStatus}' status and cannot perform this action. |
| 422 | `REASON_REQUIRED` | Rejection reason is required. |

Phát event: `requisition.issue-request.notice`.

Ghi audit: `Reject`, `BudgetRefund`.

#### POST /api/issue-requests/{id}/cancel

Hủy phiếu, hoàn tiền nếu đã giữ. Phiếu GPS đã duyệt thì phải chờ kho trả lời

`CancelIssueRequestRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `reason` | `string` | Có | `NotEmpty()`, `MaximumLength(500)` |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `NOT_REQUEST_OWNER` | Only the requester can perform this action on the request. |
| 404 | `BUDGET_NOT_CONFIGURED` | Budget period not found. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `BUDGET_ALREADY_REFUNDED` | Budget has already been refunded for this request. |
| 409 | `REQUEST_ALREADY_DECIDED` | This request was just processed by another user. Please refresh to see the latest status. |
| 422 | `BUDGET_NOT_CONFIGURED` | Department does not have a budget allocated for this period. |
| 422 | `BUDGET_PERIOD_CLOSED` | Budget period {Code} is closed; no new transactions are allowed. |
| 422 | `INVALID_STATUS_TRANSITION` | A request in '{ApprovalStatus}' status can no longer be cancelled.<br>Stock has already been issued for this request and it can no longer be cancelled. |
| 422 | `REASON_REQUIRED` | Cancellation reason is required. |

Phát event: `requisition.issue-request.cancel-requested`.

Ghi audit: `Cancel`, `BudgetRefund`.

#### DELETE /api/issue-requests/{id}

Xóa hẳn phiếu yêu cầu xuất kho khi còn ở trạng thái Draft.

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 403 | `FORBIDDEN` | Only the requester or an administrator can delete this draft request. |
| 404 | `NOT_FOUND` | Issue request not found. |
| 409 | `CONCURRENCY_CONFLICT` | This draft request could not be deleted. Please refresh and try again. |
| 422 | `INVALID_STATUS_TRANSITION` | Only draft requests can be deleted. |

Ghi audit: `Delete`.

#### POST /api/issue-approval-rules

Tạo quy tắc duyệt

`SaveIssueApprovalRuleRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `ruleName` | `string` | Có | — |
| `departmentId` | `int?` | Không | — |
| `requesterUserId` | `int?` | Không | — |
| `requesterJobTitle` | `string?` | Không | — |
| `leaderApproverUserId` | `int` | Có | — |
| `leaderEmail` | `string?` | Không | — |
| `leaderPhone` | `string?` | Không | — |
| `backupLeaderUserId` | `int?` | Không | — |
| `backupLeaderEmail` | `string?` | Không | — |
| `backupLeaderPhone` | `string?` | Không | — |
| `gpsApproverUserId` | `int?` | Không | — |
| `gpsEmail` | `string?` | Không | — |
| `gpsPhone` | `string?` | Không | — |
| `ccEmails` | `string?` | Không | — |
| `priority` | `int` | Không | — |
| `isActive` | `bool` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | Không tìm thấy bản ghi |
| 422 | `VALIDATION_FAILED` | Rule name cannot be empty.<br>At least a Department or a specific Requester must be selected for the approval rule.<br>Level 1 Approver ({FullName}) must have an email address to receive system notifications.<br>Level 1 Approver ({FullName}) must have a contact phone number.<br>Backup approver cannot be the same as the primary Level 1 approver. |

Ghi audit: `Create`.

#### PUT /api/issue-approval-rules/{id}

Sửa quy tắc duyệt

`SaveIssueApprovalRuleRequest`

| Trường | Kiểu | Bắt buộc | Kiểm tra ở cửa |
|---|---|---|---|
| `ruleName` | `string` | Có | — |
| `departmentId` | `int?` | Không | — |
| `requesterUserId` | `int?` | Không | — |
| `requesterJobTitle` | `string?` | Không | — |
| `leaderApproverUserId` | `int` | Có | — |
| `leaderEmail` | `string?` | Không | — |
| `leaderPhone` | `string?` | Không | — |
| `backupLeaderUserId` | `int?` | Không | — |
| `backupLeaderEmail` | `string?` | Không | — |
| `backupLeaderPhone` | `string?` | Không | — |
| `gpsApproverUserId` | `int?` | Không | — |
| `gpsEmail` | `string?` | Không | — |
| `gpsPhone` | `string?` | Không | — |
| `ccEmails` | `string?` | Không | — |
| `priority` | `int` | Không | — |
| `isActive` | `bool` | Không | — |
| `note` | `string?` | Không | — |

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | approval rule<br>Không tìm thấy bản ghi |
| 422 | `VALIDATION_FAILED` | Rule name cannot be empty.<br>At least a Department or a specific Requester must be selected for the approval rule.<br>Level 1 Approver ({FullName}) must have an email address to receive system notifications.<br>Level 1 Approver ({FullName}) must have a contact phone number.<br>Backup approver cannot be the same as the primary Level 1 approver. |

Ghi audit: `Update`.

#### DELETE /api/issue-approval-rules/{id}

Xóa quy tắc duyệt

| HTTP | Mã lỗi | Khi nào |
|---|---|---|
| 404 | `NOT_FOUND` | approval rule |

Ghi audit: `Delete`.

<!-- AUTO:END api Requisition IssueRequests IssueApprovalRules -->

## 5. Mô hình dữ liệu

<!-- AUTO:BEGIN tables Requisition IssueRequests IssueRequestDetails IssueApprovals IssueApprovalRules DocumentCounters -->

Database `MMS_Requisition`.

### `IssueRequests`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `RequestNumber` | `NVARCHAR(32)` | Không | — | — |
| `RequesterUserId` | `INT` | Không | — | — |
| `DepartmentId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `BudgetPeriodId` | `INT` | Không | — | — |
| `RequestDate` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `RequiredDate` | `DATE` | Có | — | — |
| `Purpose` | `NVARCHAR(500)` | Không | — | — |
| `Notes` | `NVARCHAR(1000)` | Có | — | — |
| `ApprovalStatus` | `NVARCHAR(24)` | Không | `N'Draft'` | — |
| `FulfillmentStatus` | `NVARCHAR(24)` | Không | `N'NotStarted'` | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `BudgetAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `IssuedAmount` | `DECIMAL(18,2)` | Không | `(0)` | — |
| `SubmittedAt` | `DATETIME2(3)` | Có | — | — |
| `CompletedAt` | `DATETIME2(3)` | Có | — | — |
| `ClosingReason` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `AssignedLeaderUserId` | `INT` | Có | — | — |
| `AssignedGpsUserId` | `INT` | Có | — | — |
| `CostCenterId` | `INT` | Có | — | — |
| `WbsCodeId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_IssueRequests_Number] UNIQUE NONCLUSTERED ([RequestNumber])`
- `CONSTRAINT [CK_IssueRequests_ApprovalStatus] CHECK ([ApprovalStatus]=N'Cancelled' OR [ApprovalStatus]=N'CancelRequested' OR [ApprovalStatus]=N'GPSRejected' OR [ApprovalStatus]=N'GPSApproved' OR [ApprovalStatus]=N'LeaderRejected' OR [ApprovalStatus]=N'LeaderApproved' OR [ApprovalStatus]=N'Submitted' OR [ApprovalStatus]=N'Draft')`
- `CONSTRAINT [CK_IssueRequests_FulfillmentStatus] CHECK ([FulfillmentStatus]=N'Completed' OR [FulfillmentStatus]=N'PartiallyIssued' OR [FulfillmentStatus]=N'Picking' OR [FulfillmentStatus]=N'NotStarted')`
- `CONSTRAINT [CK_IssueRequests_Amounts] CHECK ([TotalAmount]>=(0) AND [BudgetAmount]>=(0) AND [IssuedAmount]>=(0))`
- `CONSTRAINT [FK_IssueRequests_CostCenter] FOREIGN KEY ([CostCenterId]) REFERENCES dbo.[CostCenters] ([Id])`
- `CONSTRAINT [FK_IssueRequests_WbsCode] FOREIGN KEY ([WbsCodeId]) REFERENCES dbo.[WbsCodes] ([Id])`
- `CONSTRAINT [FK_IssueRequests_Period] FOREIGN KEY ([BudgetPeriodId]) REFERENCES dbo.[BudgetPeriods] ([Id])`
- `CREATE INDEX [IX_IssueRequests_Approval_Created] ON dbo.[IssueRequests] ([ApprovalStatus], [CreatedAt] DESC) INCLUDE ([RequestNumber], [DepartmentId], [RequesterUserId], [TotalAmount])`
- `CREATE INDEX [IX_IssueRequests_Department_Period] ON dbo.[IssueRequests] ([DepartmentId], [BudgetPeriodId]) INCLUDE ([ApprovalStatus], [BudgetAmount])`
- `CREATE INDEX [IX_IssueRequests_Requester] ON dbo.[IssueRequests] ([RequesterUserId], [CreatedAt] DESC)`

### `IssueRequestDetails`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `IssueRequestId` | `INT` | Không | — | — |
| `LineNumber` | `INT` | Không | — | — |
| `MaterialId` | `INT` | Không | — | — |
| `WarehouseId` | `INT` | Không | — | — |
| `RequestedQuantity` | `DECIMAL(18,4)` | Không | — | — |
| `IssuedQuantity` | `DECIMAL(18,4)` | Không | `(0)` | — |
| `UnitPrice` | `DECIMAL(18,2)` | Không | — | — |
| `TotalAmount` | `DECIMAL(18,2)` | Không | — | — |
| `RequiredDate` | `DATE` | Có | — | — |
| `BudgetRequired` | `BIT` | Không | — | — |
| `PackingRequired` | `BIT` | Không | — | — |
| `FifoRequired` | `BIT` | Không | — | — |
| `MasterMaterialSize` | `DECIMAL(18,4)` | Không | — | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `RowVersion` | `ROWVERSION` | Không | — | — |
| `ShortageReasonId` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [UQ_IssueRequestDetails_Line] UNIQUE NONCLUSTERED ([IssueRequestId], [LineNumber])`
- `CONSTRAINT [CK_IssueRequestDetails_Requested] CHECK ([RequestedQuantity]>(0))`
- `CONSTRAINT [CK_IssueRequestDetails_Issued] CHECK ([IssuedQuantity]>=(0))`
- `CONSTRAINT [CK_IssueRequestDetails_NotOverIssued] CHECK ([IssuedQuantity]<=[RequestedQuantity])`
- `CONSTRAINT [CK_IssueRequestDetails_UnitPrice] CHECK ([UnitPrice]>=(0))`
- `CONSTRAINT [FK_IssueRequestDetails_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[IssueRequests] ([Id]) ON DELETE CASCADE`
- `CREATE INDEX [IX_IssueRequestDetails_Material] ON dbo.[IssueRequestDetails] ([MaterialId], [WarehouseId]) INCLUDE ([IssueRequestId], [RequestedQuantity], [IssuedQuantity])`

### `IssueApprovals`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `IssueRequestId` | `INT` | Không | — | — |
| `ApprovalLevel` | `NVARCHAR(16)` | Không | — | — |
| `ApproverUserId` | `INT` | Không | — | — |
| `ApproverUserName` | `NVARCHAR(64)` | Không | — | — |
| `Decision` | `NVARCHAR(16)` | Không | — | — |
| `Comment` | `NVARCHAR(500)` | Có | — | — |
| `DeviceId` | `NVARCHAR(128)` | Có | — | — |
| `IPAddress` | `NVARCHAR(64)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_IssueApprovals_Level] CHECK ([ApprovalLevel]=N'GPS' OR [ApprovalLevel]=N'Leader')`
- `CONSTRAINT [CK_IssueApprovals_Decision] CHECK ([Decision]=N'Rejected' OR [Decision]=N'Approved')`
- `CONSTRAINT [FK_IssueApprovals_Request] FOREIGN KEY ([IssueRequestId]) REFERENCES dbo.[IssueRequests] ([Id])`
- `CREATE INDEX [IX_IssueApprovals_Request] ON dbo.[IssueApprovals] ([IssueRequestId], [CreatedAt])`

### `IssueApprovalRules`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Id` | `INT` | Không | — | IDENTITY |
| `RuleName` | `NVARCHAR(150)` | Không | — | — |
| `DepartmentId` | `INT` | Có | — | — |
| `RequesterUserId` | `INT` | Có | — | — |
| `RequesterJobTitle` | `NVARCHAR(100)` | Có | — | — |
| `LeaderApproverUserId` | `INT` | Không | — | — |
| `LeaderEmail` | `NVARCHAR(256)` | Có | — | — |
| `LeaderPhone` | `NVARCHAR(32)` | Có | — | — |
| `BackupLeaderUserId` | `INT` | Có | — | — |
| `BackupLeaderEmail` | `NVARCHAR(256)` | Có | — | — |
| `BackupLeaderPhone` | `NVARCHAR(32)` | Có | — | — |
| `GpsApproverUserId` | `INT` | Có | — | — |
| `GpsEmail` | `NVARCHAR(256)` | Có | — | — |
| `GpsPhone` | `NVARCHAR(32)` | Có | — | — |
| `CcEmails` | `NVARCHAR(500)` | Có | — | — |
| `Priority` | `INT` | Không | `(100)` | — |
| `IsActive` | `BIT` | Không | `(1)` | — |
| `Note` | `NVARCHAR(500)` | Có | — | — |
| `CreatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |
| `CreatedBy` | `INT` | Có | — | — |
| `UpdatedAt` | `DATETIME2(3)` | Có | — | — |
| `UpdatedBy` | `INT` | Có | — | — |

Ràng buộc và chỉ mục:

- `CREATE INDEX [IX_IssueApprovalRules_Lookup] ON dbo.[IssueApprovalRules] ([IsActive], [RequesterUserId], [DepartmentId], [Priority])`

### `DocumentCounters`

| Cột | Kiểu | Cho trống | Mặc định | Ghi chú |
|---|---|---|---|---|
| `Prefix` | `NVARCHAR(16)` | Không | — | — |
| `PeriodKey` | `NVARCHAR(16)` | Không | — | — |
| `NextValue` | `INT` | Không | `(1)` | — |
| `UpdatedAt` | `DATETIME2(3)` | Không | `sysutcdatetime()` | — |

Ràng buộc và chỉ mục:

- `CONSTRAINT [CK_DocumentCounters_NextValue] CHECK ([NextValue]>(0))`

<!-- AUTO:END tables Requisition IssueRequests IssueRequestDetails IssueApprovals IssueApprovalRules DocumentCounters -->

## 6. Phụ thuộc và điểm cần biết

- **Nghe:** `warehouse.picking.progress-changed`, `warehouse.goods.issued`, `warehouse.issue-cancel.decided`, `warehouse.budget-top-up.approved` và các bản sao.
- **Phát:** `requisition.issue-request.approved`, `.cancel-requested`, `.notice`.
- Màn chi tiết tự hỏi lại khi phiếu đang `CancelRequested`, tối đa 20 giây.

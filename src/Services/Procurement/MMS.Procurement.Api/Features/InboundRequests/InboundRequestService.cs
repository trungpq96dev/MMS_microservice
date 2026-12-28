namespace MMS.Procurement.Features.InboundRequests;

/// <summary>
/// Nghiệp vụ Yêu cầu nhập kho (Inbound Requests) đối xứng với Yêu cầu xuất:
///   Draft -> Submitted -> Sent (QR Expected + email) -> PartiallyReceived -> Completed (sơ đồ v2.2 §6)
///   Không có bước duyệt Leader/GPS: phiếu nhập đi đúng vòng đời PO.
///   (tạo lô FIFO, cộng tồn kho &amp; giá bình quân, ghi sổ cái GoodsReceipt, sinh QR kiện Available).
/// </summary>
public sealed class InboundRequestService
{
    private static readonly string[] GpsVisibleStatuses =
    [
        PurchaseOrderStatuses.Sent,
        PurchaseOrderStatuses.PartiallyReceived,
        PurchaseOrderStatuses.Completed,
        PurchaseOrderStatuses.CancelRequested,
    ];

    private static readonly string[] WarehouseVisibleStatuses =
    [
        PurchaseOrderStatuses.Sent,
        PurchaseOrderStatuses.PartiallyReceived,
        PurchaseOrderStatuses.Completed,
        PurchaseOrderStatuses.CancelRequested,
    ];

    private static readonly string[] NonDraftStatuses =
    [
        InboundRequestStatuses.Submitted,
        PurchaseOrderStatuses.Sent,
        PurchaseOrderStatuses.PartiallyReceived,
        PurchaseOrderStatuses.Completed,
        InboundRequestStatuses.Cancelled,
        PurchaseOrderStatuses.CancelRequested,
    ];

    private readonly IInboundRequestRepository    _repo;
    private readonly IMonthlyPlanRepository   _plans;
    private readonly IMaterialRepository          _materials;
    private readonly ISupplierRepository     _catalog;
    private readonly IWarehouseRepository         _warehouses;
    private readonly IDepartmentRepository        _departments;
    private readonly IUserRepository              _users;
    private readonly IOutbox               _outbox;
    private readonly IUnitOfWork                  _uow;
    private readonly ICurrentUser                 _currentUser;
    private readonly IAuditService                _audit;
    private readonly IDateTimeProvider            _clock;

    public InboundRequestService(
        IInboundRequestRepository repo,
        IMonthlyPlanRepository plans,
        IMaterialRepository materials,
        ISupplierRepository catalog,
        IWarehouseRepository warehouses,
        IDepartmentRepository departments,
        IUserRepository users,
        IOutbox outbox,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock)
    {
        _repo        = repo;
        _plans       = plans;
        _materials   = materials;
        _catalog     = catalog;
        _warehouses  = warehouses;
        _departments = departments;
        _users       = users;
        _outbox      = outbox;
        _uow         = uow;
        _currentUser = currentUser;
        _audit       = audit;
        _clock       = clock;
    }

    // ------------------------------------------------------------------ đọc --

    public async Task<PagedResult<InboundRequestListItemDto>> SearchAsync(
        PagedQuery query, InboundRequestFilter filter, CancellationToken ct = default)
    {
        await ApplyReadScopeAsync(filter, ct);
        return await _repo.SearchAsync(query, filter, ct);
    }

    public async Task<InboundRequestDetailDto> GetByIdAsync(int id, CancellationToken ct = default)
    {
        var req = await _repo.GetByIdAsync(id, ct)
                  ?? throw new NotFoundException("Inbound request not found.");

        await EnsureCanReadAsync(req, ct);
        return req;
    }

    // ------------------------------------------------------------- tạo / sửa --

    public Task<InboundRequestDetailDto> CreateAsync(
        SaveInboundRequestInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var resolvedType = ResolveInboundType(input);
            ValidateInput(input, resolvedType);

            if (input.WarehouseId is > 0)
            {
                await EnsureWarehouseAsync(input.WarehouseId.Value, input.BinId, innerCt);
            }

            string? supplierLabel = null;
            if (input.SupplierId.HasValue)
            {
                var sup = await _catalog.GetSupplierByIdAsync(input.SupplierId.Value, innerCt)
                          ?? throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Selected supplier was not found.");
                supplierLabel = sup.Name;
            }

            var userId = _currentUser.UserId!.Value;
            var user   = await _users.GetByIdAsync(userId, innerCt)
                         ?? throw new NotFoundException("User account not found.");

            var deptId = user.DepartmentId
                         ?? await _departments.FirstIdAsync(innerCt)
                         ?? throw new BusinessRuleException(ErrorCodes.ValidationFailed, "No department is configured.");

            var fallbackWhId = input.WarehouseId is > 0
                ? input.WarehouseId.Value
                : await _warehouses.FirstActiveIdAsync(innerCt)
                  ?? throw new BusinessRuleException(ErrorCodes.ValidationFailed, "No active warehouse is configured in the system.");

            var lines = await PrepareLinesAsync(
                input.Lines, input.SupplierId,
                explicitWarehouseId: input.WarehouseId is > 0 ? input.WarehouseId : null,
                explicitBinId: input.BinId,
                fallbackWarehouseId: fallbackWhId,
                innerCt);

            var headerWhId  = input.WarehouseId is > 0 ? input.WarehouseId.Value : lines[0].WarehouseId;
            var headerBinId = input.BinId ?? lines[0].BinId;
            var purpose     = ResolvePurpose(input.Purpose, input.Notes, supplierLabel, input.ReferencePoNumber);

            var now    = _clock.UtcNow;
            var number = await _repo.NextRequestNumberAsync(now, innerCt);

            var id = await _repo.InsertAsync(
                number, resolvedType, userId, deptId,
                headerWhId, headerBinId, input.SupplierId, input.PurchaseOrderId,
                TrimOrNull(input.ReferencePoNumber), input.ExpectedDate,
                purpose, TrimOrNull(input.Notes),
                lines.Sum(l => l.Qty), lines.Sum(l => l.LineAmount), now, innerCt);

            var lineNo = 0;
            foreach (var l in lines)
            {
                lineNo++;
                await _repo.InsertDetailAsync(
                    id, lineNo, l.MaterialId, l.WarehouseId, l.BinId, l.Qty, l.UnitCost, l.LineAmount,
                    l.PackingRequired, l.PackSize, l.Note, innerCt);
            }

            await _audit.LogAsync(
                AuditActions.Create, "InboundRequest", id,
                newValue: new { number, inboundType = resolvedType, supplierId = input.SupplierId, lineCount = lines.Count },
                description: $"Created inbound request {number}",
                cancellationToken: innerCt);

            return (await _repo.GetByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    public Task<InboundRequestDetailDto> UpdateAsync(
        int id, SaveInboundRequestInput input, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var resolvedType = ResolveInboundType(input);
            ValidateInput(input, resolvedType);

            if (input.WarehouseId is > 0)
            {
                await EnsureWarehouseAsync(input.WarehouseId.Value, input.BinId, innerCt);
            }

            var existing = await _repo.GetByIdAsync(id, innerCt)
                           ?? throw new NotFoundException("Inbound request not found.");

            if (existing.ApprovalStatus != InboundRequestStatuses.Draft)
            {
                throw new BusinessRuleException(
                    ProcurementErrors.RequestNotEditable, "Only draft inbound requests can be edited.");
            }

            if (existing.RequesterUserId != _currentUser.UserId && !_currentUser.IsInRole(RoleCodes.Admin))
            {
                throw new ForbiddenException(ProcurementErrors.NotRequestOwner, "Only the requester can edit this draft.");
            }

            string? supplierLabel = null;
            if (input.SupplierId.HasValue)
            {
                var sup = await _catalog.GetSupplierByIdAsync(input.SupplierId.Value, innerCt)
                          ?? throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Selected supplier was not found.");
                supplierLabel = sup.Name;
            }

            var fallbackWhId = input.WarehouseId is > 0 ? input.WarehouseId.Value : existing.WarehouseId;
            var lines = await PrepareLinesAsync(
                input.Lines, input.SupplierId,
                explicitWarehouseId: input.WarehouseId is > 0 ? input.WarehouseId : null,
                explicitBinId: input.BinId,
                fallbackWarehouseId: fallbackWhId,
                innerCt);

            var headerWhId  = input.WarehouseId is > 0 ? input.WarehouseId.Value : lines[0].WarehouseId;
            var headerBinId = input.BinId ?? lines[0].BinId;
            var purpose     = ResolvePurpose(input.Purpose, input.Notes, supplierLabel, input.ReferencePoNumber);

            var affected = await _repo.UpdateAsync(
                id, resolvedType, headerWhId, headerBinId, input.SupplierId, input.PurchaseOrderId,
                TrimOrNull(input.ReferencePoNumber), input.ExpectedDate,
                purpose, TrimOrNull(input.Notes),
                lines.Sum(l => l.Qty), lines.Sum(l => l.LineAmount), innerCt);

            if (affected == 0)
            {
                throw new ConflictException(ErrorCodes.InvalidStatusTransition, "This request is no longer in Draft status.");
            }

            // Xóa dòng cũ là mất liên kết kế hoạch: đọc ra, trả chỗ, rồi gắn lại theo vật tư.
            var planLinks = await _plans.GetInboundLinksAsync(id, innerCt);
            await _plans.RemoveInboundLinksAsync(id, innerCt);

            await _repo.DeleteDetailsAsync(id, innerCt);
            var lineNo = 0;
            foreach (var l in lines)
            {
                lineNo++;
                await _repo.InsertDetailAsync(
                    id, lineNo, l.MaterialId, l.WarehouseId, l.BinId, l.Qty, l.UnitCost, l.LineAmount,
                    l.PackingRequired, l.PackSize, l.Note, innerCt);
            }

            var saved = (await _repo.GetByIdAsync(id, innerCt))!;

            foreach (var link in planLinks)
            {
                var line = saved.Lines.FirstOrDefault(l => l.MaterialId == link.MaterialId);

                if (line is not null && await _plans.AddInboundLinkAsync(
                        link.PlanItemId, line.Id, Math.Min(link.Quantity, line.RequestedQuantity), innerCt) == 0)
                {
                    throw new ConflictException(
                        ErrorCodes.ConcurrencyConflict,
                        "The monthly plan line backing this request changed while it was being edited. "
                        + "Please reload the request and try again.");
                }
            }

            return saved;
        }, cancellationToken: ct);

    // --------------------------------------------------------------- duyệt --

    public Task<InboundRequestDetailDto> SubmitAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var req = await _repo.GetByIdAsync(id, innerCt)
                      ?? throw new NotFoundException("Inbound request not found.");

            if (req.RequesterUserId != _currentUser.UserId && !_currentUser.IsInRole(RoleCodes.Admin))
            {
                throw new ForbiddenException(ProcurementErrors.NotRequestOwner, "Only the requester can submit this request.");
            }

            await TransitionApprovalAsync(id, InboundRequestStatuses.Draft, InboundRequestStatuses.Submitted, null, innerCt);
            return (await _repo.GetByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    /// <summary>
    /// Gửi phiếu nhập cho Nhà cung cấp (Submitted -> Sent):
    /// khóa dòng hàng, tự sinh tem Package QR trạng thái Expected và xếp hàng Email kèm QR gửi NCC.
    /// </summary>
    public Task<InboundRequestDetailDto> SendAsync(int id, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var req = await _repo.GetByIdAsync(id, innerCt)
                      ?? throw new NotFoundException("Inbound request not found.");

            if (req.ApprovalStatus != InboundRequestStatuses.Submitted)
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition,
                    "Only Submitted requests can be sent to the supplier.");
            }

            if (req.Lines.Count == 0)
            {
                throw new BusinessRuleException(ProcurementErrors.RequestEmpty, "Request has no material lines.");
            }

            var now      = _clock.UtcNow;
            var actorId  = _currentUser.UserId!.Value;
            var affected = await _repo.MarkSentAsync(id, actorId, now, innerCt);
            if (affected == 0)
            {
                throw new ConflictException(ProcurementErrors.RequestAlreadyDecided, "This request was already processed by another user.");
            }

            // Chốt mã kiện để in tem; Warehouse tạo kiện Expected từ event.
            var packages = new List<ExpectedPackage>();

            foreach (var line in req.Lines.Where(l => l.PackingRequired))
            {
                foreach (var quantity in PurchaseOrderService.SplitIntoPackages(line.RequestedQuantity, line.MasterMaterialSize))
                {
                    packages.Add(new ExpectedPackage(
                        $"{req.RequestNumber}-{packages.Count + 1:D2}", line.MaterialId,
                        line.WarehouseId > 0 ? line.WarehouseId : req.WarehouseId, line.BinId ?? req.BinId, quantity));
                }
            }

            await _outbox.EnqueueAsync(new InboundRequestSent(
                req.Id, req.RequestNumber, req.InboundType, req.RequesterUserId, req.DepartmentId,
                req.WarehouseId, req.BinId, req.SupplierId, req.PurchaseOrderId, req.ReferencePoNumber,
                req.RequestDate, req.ExpectedDate, req.Purpose, req.Notes, req.TotalQuantity, req.TotalAmount,
                req.SubmittedAt, now, actorId, req.CreatedAt,
                [.. req.Lines.Select(l => new InboundRequestLineSent(
                    l.Id, l.LineNumber, l.MaterialId, l.WarehouseId, l.BinId, l.RequestedQuantity,
                    l.UnitCost, l.LineAmount, l.PackingRequired, l.MasterMaterialSize, l.Note))],
                packages), innerCt);

            await _audit.LogAsync(
                AuditActions.PoSend, AuditEntityTypes.InboundRequest, req.Id,
                newValue: new { req.RequestNumber, packageCount = packages.Count, req.SupplierEmail },
                description: $"Sent inbound request {req.RequestNumber} to supplier, generated {packages.Count} Expected QR package(s)",
                cancellationToken: innerCt);

            return (await _repo.GetByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    public Task<InboundRequestDetailDto> CancelAsync(int id, string? reason, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var req = await _repo.GetByIdAsync(id, innerCt)
                      ?? throw new NotFoundException("Inbound request not found.");

            if (req.ApprovalStatus is not (
                InboundRequestStatuses.Draft or
                InboundRequestStatuses.Submitted or
                PurchaseOrderStatuses.Sent or
                PurchaseOrderStatuses.PartiallyReceived))
            {
                throw new BusinessRuleException(
                    ErrorCodes.InvalidStatusTransition, "Cannot cancel request in its current status.");
            }

            if (req.RequesterUserId != _currentUser.UserId && !_currentUser.IsInRole(RoleCodes.Admin) && !_currentUser.IsInRole(RoleCodes.Pm) && !_currentUser.IsInRole(RoleCodes.Gps))
            {
                throw new ForbiddenException(ProcurementErrors.NotRequestOwner, "Only the requester, PM, GPS, or Admin can cancel this request.");
            }

            // Đã sang kho thì hỏi kho: hàng có thể đang được nhận đúng lúc này.
            if (req.ApprovalStatus is PurchaseOrderStatuses.Sent or PurchaseOrderStatuses.PartiallyReceived)
            {
                await TransitionApprovalAsync(
                    id, req.ApprovalStatus, PurchaseOrderStatuses.CancelRequested, null, innerCt);
                await _outbox.EnqueueAsync(new ReceivingCancelRequested(
                    ReceivingDocuments.InboundRequest, req.Id, req.RequestNumber, TrimOrNull(reason),
                    new EventActor(_currentUser.UserId, _currentUser.UserName)), innerCt);
                await _audit.LogAsync(
                    AuditActions.Cancel, AuditEntityTypes.InboundRequest, req.Id,
                    newValue: new { req.RequestNumber, reason = TrimOrNull(reason), status = PurchaseOrderStatuses.CancelRequested },
                    description: $"Requested cancellation of inbound request {req.RequestNumber}; waiting for warehouse",
                    cancellationToken: innerCt);

                return (await _repo.GetByIdAsync(id, innerCt))!;
            }

            await TransitionApprovalAsync(id, req.ApprovalStatus, InboundRequestStatuses.Cancelled, TrimOrNull(reason), innerCt);
            await _plans.SyncInboundLinksAsync(id, innerCt);

            await _audit.LogAsync(
                AuditActions.Cancel, AuditEntityTypes.InboundRequest, req.Id,
                newValue: new { req.RequestNumber, reason = TrimOrNull(reason) },
                description: $"Cancelled inbound request {req.RequestNumber}",
                cancellationToken: innerCt);

            return (await _repo.GetByIdAsync(id, innerCt))!;
        }, cancellationToken: ct);

    // --------------------------------------------------- kho xác nhận nhập --

    // ------------------------------------------------------------- phạm vi --

    private async Task ApplyReadScopeAsync(InboundRequestFilter filter, CancellationToken ct)
    {
        filter.AllowedApprovalStatuses = null;
        filter.ViewerUserId            = null;

        if (_currentUser.IsInRole(RoleCodes.Admin))
        {
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Accounting) || _currentUser.IsInRole(RoleCodes.Pm))
        {
            filter.AllowedApprovalStatuses = NonDraftStatuses;
            filter.ViewerUserId            = _currentUser.UserId;
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Gps))
        {
            filter.AllowedApprovalStatuses = GpsVisibleStatuses;
            filter.ViewerUserId            = _currentUser.UserId;
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Leader))
        {
            var approver = await _users.GetByIdAsync(_currentUser.UserId ?? 0, ct);
            filter.DepartmentId            = approver?.DepartmentId ?? -1;
            filter.AllowedApprovalStatuses = NonDraftStatuses;
            filter.ViewerUserId            = _currentUser.UserId;
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.WarehouseStaff))
        {
            filter.AllowedApprovalStatuses = WarehouseVisibleStatuses;
            filter.ViewerUserId            = _currentUser.UserId;
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Requester))
        {
            filter.RequesterUserId = _currentUser.UserId ?? -1;
            return;
        }

        filter.AllowedApprovalStatuses = Array.Empty<string>();
    }

    private async Task EnsureCanReadAsync(InboundRequestDetailDto req, CancellationToken ct)
    {
        if (_currentUser.IsInRole(RoleCodes.Admin))
        {
            return;
        }

        // Người tạo luôn xem được chính phiếu của mình.
        if (req.RequesterUserId == _currentUser.UserId)
        {
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Accounting) || _currentUser.IsInRole(RoleCodes.Pm))
        {
            if (req.ApprovalStatus == InboundRequestStatuses.Draft)
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "You do not have permission to view another user's draft.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Gps))
        {
            if (!GpsVisibleStatuses.Contains(req.ApprovalStatus))
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "GPS can only view inbound requests that have been sent to the supplier.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.Leader))
        {
            var approver = await _users.GetByIdAsync(_currentUser.UserId ?? 0, ct);
            if (approver?.DepartmentId is null || approver.DepartmentId.Value != req.DepartmentId)
            {
                throw new ForbiddenException(ProcurementErrors.DepartmentMismatch, "This request belongs to another department.");
            }
            if (req.ApprovalStatus == InboundRequestStatuses.Draft)
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "You do not have permission to view unsubmitted drafts.");
            }
            return;
        }

        if (_currentUser.IsInRole(RoleCodes.WarehouseStaff))
        {
            if (!WarehouseVisibleStatuses.Contains(req.ApprovalStatus))
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "Warehouse staff can only view requests sent to suppliers.");
            }
            return;
        }

        throw new ForbiddenException(ProcurementErrors.NotRequestOwner, "You can only view inbound requests that you created.");
    }

    private async Task TransitionApprovalAsync(
        int id, string expected, string next, string? closingReason, CancellationToken ct)
    {
        var affected = await _repo.ChangeApprovalStatusAsync(id, expected, next, closingReason, _clock.UtcNow, ct);
        if (affected == 0)
        {
            throw new ConflictException(
                ProcurementErrors.RequestAlreadyDecided,
                $"This request is no longer in '{InboundRequestStatuses.Label(expected)}' status.");
        }
    }

    private static string ResolveInboundType(SaveInboundRequestInput input)
    {
        if (!string.IsNullOrWhiteSpace(input.InboundType))
        {
            return input.InboundType.Trim();
        }
        return input.PurchaseOrderId.HasValue || !string.IsNullOrWhiteSpace(input.ReferencePoNumber)
            ? InboundRequestTypes.PurchaseOrder
            : InboundRequestTypes.Other;
    }

    private static string ResolvePurpose(string? purpose, string? notes, string? supplierName, string? refPo)
    {
        if (!string.IsNullOrWhiteSpace(purpose)) return purpose.Trim();
        if (!string.IsNullOrWhiteSpace(notes)) return notes.Trim();
        if (!string.IsNullOrWhiteSpace(refPo) && !string.IsNullOrWhiteSpace(supplierName))
            return $"Inbound receipt for {refPo.Trim()} - {supplierName}";
        if (!string.IsNullOrWhiteSpace(supplierName))
            return $"Inbound request from {supplierName}";
        return "Material inbound request";
    }

    private static void ValidateInput(SaveInboundRequestInput input, string resolvedType)
    {
        if (!InboundRequestTypes.All.Contains(resolvedType))
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Invalid inbound request type.");
        }
        if (input.ExpectedDate.HasValue && input.ExpectedDate.Value < DateOnly.FromDateTime(DateTime.Today))
        {
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Expected delivery date cannot be earlier than today.");
        }
        if (input.Lines.Count == 0)
        {
            throw new BusinessRuleException(ProcurementErrors.RequestEmpty, "Inbound request must contain at least one material.");
        }
    }

    private async Task EnsureWarehouseAsync(int warehouseId, int? binId, CancellationToken ct)
    {
        _ = await _warehouses.GetByIdAsync(warehouseId, ct)
            ?? throw new NotFoundException("Warehouse not found.");

        if (binId is not null)
        {
            var bins = await _warehouses.GetBinsAsync(warehouseId, ct);
            if (bins.All(b => b.Id != binId))
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Selected bin does not belong to the chosen warehouse.");
            }
        }
    }

    private async Task<List<(int MaterialId, int WarehouseId, int? BinId, decimal Qty, decimal UnitCost, decimal LineAmount, bool PackingRequired, decimal PackSize, string? Note)>>
        PrepareLinesAsync(
            IReadOnlyList<InboundRequestLineInput> inputs,
            int? supplierId,
            int? explicitWarehouseId,
            int? explicitBinId,
            int fallbackWarehouseId,
            CancellationToken ct)
    {
        var dup = inputs.GroupBy(x => x.MaterialId).FirstOrDefault(g => g.Count() > 1);
        if (dup is not null)
        {
            throw new BusinessRuleException(ProcurementErrors.PoDuplicateMaterial, "Each material can appear only once per request.");
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var list = new List<(int, int, int?, decimal, decimal, decimal, bool, decimal, string?)>();
        foreach (var line in inputs)
        {
            if (line.RequestedQuantity <= 0)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Inbound quantity must be greater than 0.");
            }

            var mat = await _materials.GetByIdAsync(line.MaterialId, ct)
                      ?? throw new NotFoundException("Material not found.");

            if (!mat.IsActive)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, $"Material '{mat.MaterialCode}' is inactive.");
            }

            if (mat.ExpiryDate.HasValue && mat.ExpiryDate.Value < today)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, $"Material '{mat.MaterialCode}' has expired ({mat.ExpiryDate.Value:dd/MM/yyyy}).");
            }

            if (supplierId.HasValue && mat.SupplierId != supplierId.Value)
            {
                throw new BusinessRuleException(ErrorCodes.ValidationFailed, $"Material '{mat.MaterialCode}' does not belong to the selected supplier.");
            }

            var lineWhId = explicitWarehouseId ?? mat.DestinationWarehouseId ?? mat.DefaultWarehouseId ?? fallbackWarehouseId;
            var matTargetWhId = mat.DestinationWarehouseId ?? mat.DefaultWarehouseId;
            var lineBinId = explicitBinId ?? (matTargetWhId == lineWhId ? mat.DefaultBinId : null);

            var cost = line.UnitCost is >= 0 ? line.UnitCost.Value : mat.StandardPrice;
            list.Add((
                mat.Id,
                lineWhId,
                lineBinId,
                line.RequestedQuantity,
                cost,
                Math.Round(line.RequestedQuantity * cost, 2),
                mat.PackingRequired,
                mat.MasterMaterialSize > 0 ? mat.MasterMaterialSize : 1m,
                TrimOrNull(line.Note)));
        }

        return list;
    }

    private static string? TrimOrNull(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

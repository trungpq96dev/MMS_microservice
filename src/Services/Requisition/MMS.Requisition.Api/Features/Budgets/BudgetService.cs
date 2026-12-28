using Microsoft.Extensions.Logging;

namespace MMS.Requisition.Features.Budgets;

/// <summary>
/// Nơi duy nhất được phép thay đổi số dư ngân sách (spec 4).
///
/// Ba lớp bảo vệ xếp chồng, cố ý không rút gọn:
///   1. Kiểm tra ở service — trả lỗi nghiệp vụ dễ hiểu cho người dùng.
///   2. Khóa dòng UPDLOCK khi đọc số dư — hai người approve cùng lúc phải xếp hàng.
///   3. Unique index và CHECK ở database — chặn cả khi có đường đi nào quên hai lớp trên.
///
/// Các hàm Reserve/Refund/Consume bắt buộc gọi bên trong transaction đang mở của
/// nghiệp vụ gọi nó, để tiền và trạng thái request cùng commit hoặc cùng rollback
/// (spec 19.1).
/// </summary>
public sealed class BudgetService
{
    private readonly IBudgetRepository       _budgets;
    private readonly IUserRepository         _users;
    private readonly IUnitOfWork             _uow;
    private readonly ICurrentUser            _currentUser;
    private readonly IAuditService           _audit;
    private readonly IOutbox _outbox;
    private readonly IDateTimeProvider       _clock;
    private readonly ILogger<BudgetService>  _logger;

    public BudgetService(
        IBudgetRepository budgets,
        IUserRepository users,
        IUnitOfWork uow,
        ICurrentUser currentUser,
        IAuditService audit,
        IDateTimeProvider clock,
        ILogger<BudgetService> logger,
        IOutbox outbox)
    {
        _outbox      = outbox;
        _budgets     = budgets;
        _users       = users;
        _uow         = uow;
        _currentUser = currentUser;
        _audit       = audit;
        _clock       = clock;
        _logger      = logger;
    }

    // ------------------------------------------------------------------ đọc --

    public async Task<IReadOnlyList<BudgetPeriodDto>> GetPeriodsAsync(CancellationToken ct = default) =>
        [.. (await _budgets.GetPeriodsAsync(ct)).Select(ToDto)];

    /// <summary>Đọc nhanh quỹ ngân sách phòng ban theo kỳ để hiển thị ở chi tiết phiếu xuất.</summary>
    public Task<DepartmentBudget?> FindDepartmentBudgetAsync(
        int departmentId, int periodId, CancellationToken ct = default) =>
        _budgets.GetAsync(departmentId, periodId, ct);

    public async Task<IReadOnlyList<MonthlyBudgetCheckDto>> GetMonthlyCheckAsync(
        string? yearMonth, int? departmentId, string? search, CancellationToken ct = default)
    {
        var ym = string.IsNullOrWhiteSpace(yearMonth)
            ? _clock.UtcNow.ToString("yyyy-MM")
            : yearMonth.Trim();

        var scopedDept = await ResolveScopedDepartmentIdAsync(ct);
        if (scopedDept.HasValue)
        {
            departmentId = scopedDept.Value;
        }

        var rows = await _budgets.GetMonthlyCheckAsync(ym, departmentId, search, ct);
        return [.. rows.Select(r => new MonthlyBudgetCheckDto(
            r.WbsCodeId, r.WbsCode, r.WbsName, r.Category,
            r.CostCenterId, r.CostCenterCode, r.CostCenterName,
            r.DepartmentId, r.DepartmentCode, r.DepartmentName,
            r.YearMonth, r.MonthlyBudget, r.ReservedAmount, r.UsedAmount, r.RemainingAmount,
            r.RequestCount, r.ContactName, r.ContactEmail, r.ContactPhone, r.TopUpRequestCount))];
    }

    public async Task<IReadOnlyList<WbsUsageTraceDto>> GetWbsUsageTraceAsync(
        string? yearMonth,
        int? departmentId,
        string? costCenterCode,
        string? wbsCode,
        string? requestNumber,
        string? material,
        CancellationToken ct = default)
    {
        var scopedDept = await ResolveScopedDepartmentIdAsync(ct);
        if (scopedDept.HasValue)
        {
            departmentId = scopedDept.Value;
        }

        var rows = await _budgets.GetWbsUsageTraceAsync(
            yearMonth, departmentId, costCenterCode, wbsCode, requestNumber, material, ct);

        return [.. rows.Select(r => new WbsUsageTraceDto(
            r.WbsCode, r.WbsName, r.CostCenterCode, r.CostCenterName,
            r.DepartmentId, r.DepartmentCode, r.DepartmentName,
            r.IssueRequestId, r.RequestNumber, r.RequestDate,
            r.ApprovalStatus, r.FulfillmentStatus, r.RequesterFullName,
            r.IssueRequestDetailId, r.MaterialCode, r.MaterialName, r.UomCode,
            r.RequestedQuantity, r.IssuedQuantity, r.UnitPrice,
            r.BudgetAmount, r.IssuedAmount, r.BudgetRequired))];
    }

    public async Task<IReadOnlyList<CostCenterDto>> GetCostCentersAsync(
        int? departmentId, CancellationToken ct = default)
    {
        var rows = await _budgets.GetCostCentersAsync(departmentId, ct);
        return [.. rows.Select(r => new CostCenterDto(
            r.Id, r.Code, r.Name, r.DepartmentId, r.DepartmentCode, r.DepartmentName,
            r.IsDefault, r.ContactName, r.ContactEmail, r.ContactPhone))];
    }

    public async Task<IReadOnlyList<WbsCodeDto>> GetWbsCodesAsync(
        int? departmentId, int? costCenterId, CancellationToken ct = default)
    {
        var rows = await _budgets.GetWbsCodesAsync(departmentId, costCenterId, ct);
        return [.. rows.Select(r => new WbsCodeDto(
            r.Id, r.Code, r.Name, r.Category,
            r.CostCenterId, r.CostCenterCode, r.CostCenterName,
            r.DepartmentId, r.DepartmentCode, r.DepartmentName,
            r.MonthlyBudget, r.ContactName, r.ContactEmail, r.ContactPhone,
            DateOnly.FromDateTime(r.ValidFrom), DateOnly.FromDateTime(r.ValidTo)))];
    }

    public async Task<WbsCodeDto> CreateWbsCodeAsync(
        CreateWbsCodeRequest request, CancellationToken ct = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        var name = request.Name.Trim();
        var category = string.IsNullOrWhiteSpace(request.Category) ? "OPX" : request.Category.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code))
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "WBS code is required.");
        if (string.IsNullOrWhiteSpace(name))
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "WBS name is required.");
        if (request.MonthlyBudget < 0)
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Monthly budget cannot be negative.");
        if (string.IsNullOrWhiteSpace(request.ContactName) || string.IsNullOrWhiteSpace(request.ContactEmail))
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Budget contact name and email are required.");

        var year = _clock.UtcNow.Year;
        var validFrom = request.ValidFrom ?? new DateOnly(year, 1, 1);
        var validTo   = request.ValidTo   ?? new DateOnly(year, 12, 31);

        var id = await _budgets.CreateWbsCodeAsync(
            code, name, category, request.CostCenterId, request.DepartmentId,
            request.MonthlyBudget, request.ContactName.Trim(), request.ContactEmail.Trim(),
            request.ContactPhone?.Trim(), validFrom, validTo, ct);

        var all = await GetWbsCodesAsync(request.DepartmentId, request.CostCenterId, ct);
        return all.First(x => x.Id == id);
    }

    public async Task<BudgetTopUpRequestResultDto> RequestTopUpAsync(
        BudgetTopUpRequestInput input,  CancellationToken ct = default)
    {
        if (input.RequestedAmount <= 0)
            throw new BusinessRuleException(ErrorCodes.ValidationFailed, "Requested top-up amount must be greater than 0.");
        if (string.IsNullOrWhiteSpace(input.Reason))
            throw new BusinessRuleException(ErrorCodes.ReasonRequired, "Top-up reason is required.");

        var userId = _currentUser.UserId
            ?? throw new UnauthorizedException(ErrorCodes.Unauthorized, "Not authenticated.");

        var ym = string.IsNullOrWhiteSpace(input.YearMonth)
            ? _clock.UtcNow.ToString("yyyy-MM")
            : input.YearMonth.Trim();

        string contactName = "Finance / Budget Control";
        string contactEmail = "huong.do@mms-factory.vn";
        string scopeLabel = $"Department #{input.DepartmentId}";

        if (input.WbsCodeId.HasValue)
        {
            var wbsList = await _budgets.GetWbsCodesAsync(null, null, ct);
            var wbs = wbsList.FirstOrDefault(w => w.Id == input.WbsCodeId.Value);
            if (wbs is not null)
            {
                contactName  = wbs.ContactName;
                contactEmail = wbs.ContactEmail;
                scopeLabel   = $"{wbs.Code} ({wbs.Name}) · {wbs.CostCenterCode} · {wbs.DepartmentName}";
            }
        }
        else if (input.CostCenterId.HasValue)
        {
            var ccList = await _budgets.GetCostCentersAsync(null, ct);
            var cc = ccList.FirstOrDefault(c => c.Id == input.CostCenterId.Value);
            if (cc is not null)
            {
                contactName  = cc.ContactName;
                contactEmail = cc.ContactEmail;
                scopeLabel   = $"{cc.Code} ({cc.Name}) · {cc.DepartmentName}";
            }
        }

        return await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var id = await _budgets.CreateTopUpRequestAsync(
                ym, input.DepartmentId, input.CostCenterId, input.WbsCodeId,
                input.RequestedAmount, input.Reason.Trim(), contactName, contactEmail, userId, innerCt);

            await _outbox.EnqueueAsync(new BudgetTopUpRequested(
                id, ym, scopeLabel, input.RequestedAmount, input.Reason.Trim(), contactEmail,
                new EventActor(_currentUser.UserId, _currentUser.UserName)), innerCt);

            // true nghĩa là thư đã vào hàng đợi; Notification lo phần gửi và thử lại.
            return new BudgetTopUpRequestResultDto(id, ym, contactName, contactEmail, input.RequestedAmount, true);
        }, cancellationToken: ct);
    }

    public async Task AssignIssueRequestCostTrackingAsync(
        int issueRequestId, int departmentId, int? costCenterId, int? wbsCodeId, CancellationToken ct = default)
    {
        if (!costCenterId.HasValue)
        {
            var ccs = await _budgets.GetCostCentersAsync(departmentId, ct);
            costCenterId = ccs.FirstOrDefault(c => c.IsDefault)?.Id ?? ccs.FirstOrDefault()?.Id;
        }

        if (!wbsCodeId.HasValue)
        {
            var wbsList = await _budgets.GetWbsCodesAsync(departmentId, costCenterId, ct);
            var picked  = wbsList.FirstOrDefault()
                          ?? (await _budgets.GetWbsCodesAsync(departmentId, null, ct)).FirstOrDefault();
            wbsCodeId = picked?.Id;
        }

        await _budgets.SetIssueRequestCostTrackingAsync(issueRequestId, costCenterId, wbsCodeId, ct);
    }

    public Task<IssueRequestCostTrackingRow?> GetIssueRequestCostTrackingAsync(
        int issueRequestId, CancellationToken ct = default) =>
        _budgets.GetIssueRequestCostTrackingAsync(issueRequestId, ct);

    /// <summary>Kỳ đang mở chứa ngày hôm nay; không có thì là lỗi cấu hình.</summary>
    public async Task<BudgetPeriod> GetCurrentPeriodAsync(CancellationToken ct = default)
    {
        var today  = DateOnly.FromDateTime(_clock.UtcNow);
        var period = await _budgets.GetOpenPeriodAsync(today, ct);

        return period ?? throw new BusinessRuleException(
            RequisitionErrors.BudgetNotConfigured,
            "No open budget period is configured for today.");
    }

    public async Task<PagedResult<DepartmentBudgetDto>> SearchAsync(
        PagedQuery query, int? periodId, int? departmentId, CancellationToken ct = default)
    {
        var scopedDepartmentId = await ResolveScopedDepartmentIdAsync(ct);

        if (scopedDepartmentId.HasValue)
        {
            departmentId = scopedDepartmentId.Value;
        }

        var result = await _budgets.SearchAsync(query, periodId, departmentId, ct);

        return result.Map(ToDto);
    }

    public async Task<PagedResult<BudgetTransactionDto>> GetTransactionsAsync(
        PagedQuery query, int departmentId, int periodId, string? type, CancellationToken ct = default)
    {
        var scopedDepartmentId = await ResolveScopedDepartmentIdAsync(ct);

        if (scopedDepartmentId.HasValue && scopedDepartmentId.Value != departmentId)
        {
            throw new ForbiddenException(
                RequisitionErrors.DepartmentMismatch,
                "You can only view the budget ledger for your own department.");
        }

        var budget = await _budgets.GetAsync(departmentId, periodId, ct)
                     ?? throw new NotFoundException(
                         RequisitionErrors.BudgetNotConfigured,
                         "No budget has been allocated for this department in the selected period.");

        var result = await _budgets.SearchTransactionsAsync(query, budget.Id, type, ct);

        return result.Map(ToDto);
    }

    /// <summary>
    /// Đối soát số dư với sổ cái. Dùng cho màn hình kiểm tra và cho test nghiệm thu
    /// Phase 2: sau mọi chuỗi approve/reject, hai con số phải luôn bằng nhau.
    /// </summary>
    public async Task<IReadOnlyList<BudgetReconciliationDto>> ReconcileAsync(
        int? periodId, CancellationToken ct = default)
    {
        var scopedDepartmentId = await ResolveScopedDepartmentIdAsync(ct);

        return [.. (await _budgets.ReconcileAsync(periodId, scopedDepartmentId, ct)).Select(r => new BudgetReconciliationDto(
            r.DepartmentBudgetId, r.DepartmentCode,
            r.BalanceCommitted, r.LedgerCommitted,
            r.BalanceRefunded, r.LedgerRefunded,
            r.BalanceAdjusted, r.LedgerAdjusted,
            r.IsMatched))];
    }

    /// <summary>
    /// Xem trước ngân sách cho một số tiền dự kiến. Chỉ để hiển thị: số liệu có
    /// thể đổi giữa lúc xem và lúc duyệt, nên quyết định thật luôn được chốt lại
    /// trong <see cref="ReserveAsync"/> dưới khóa dòng.
    /// </summary>
    public async Task<BudgetPreviewDto> PreviewAsync(
        int departmentId, int periodId, decimal requiredAmount, CancellationToken ct = default)
    {
        var budget = await _budgets.GetAsync(departmentId, periodId, ct);
        var period = await _budgets.GetPeriodByIdAsync(periodId, ct);

        if (budget is null)
        {
            return new BudgetPreviewDto(
                departmentId, null, periodId, period?.Code,
                0, requiredAmount, requiredAmount, requiredAmount <= 0, HasBudgetRecord: false);
        }

        var shortfall = Math.Max(0, requiredAmount - budget.AvailableAmount);

        return new BudgetPreviewDto(
            departmentId, budget.DepartmentName, periodId, budget.BudgetPeriodCode,
            budget.AvailableAmount, requiredAmount, shortfall,
            IsSufficient: shortfall == 0, HasBudgetRecord: true);
    }

    // ------------------------------------------------------------- thay đổi --

    /// <summary>
    /// Giữ chỗ ngân sách khi Leader approve (spec 4.3 bước 2-5).
    /// <paramref name="amount"/> bằng 0 thì không làm gì và không tạo giao dịch
    /// rỗng — vật tư miễn budget không được sinh deduction giả (spec 4.5).
    /// </summary>
    public async Task<BudgetTransaction?> ReserveAsync(
        IssueRequest request, decimal amount, CancellationToken ct = default)
    {
        if (amount <= 0)
        {
            return null;
        }

        RequireTransaction();

        // Lớp chống trừ lặp thứ nhất; unique index ở database là lớp thứ hai.
        if (await _budgets.HasTransactionAsync(request.Id, BudgetTransactionTypes.Reserve, ct))
        {
            throw new ConflictException(
                RequisitionErrors.BudgetAlreadyReserved,
                "Budget has already been reserved for this request.");
        }

        var budget = await LockBudgetAsync(request.DepartmentId, request.BudgetPeriodId, ct);

        if (budget.AvailableAmount < amount)
        {
            // Trả đủ ba con số để màn hình duyệt nói rõ thiếu bao nhiêu (spec 4.3).
            throw new BusinessRuleException(
                    RequisitionErrors.BudgetInsufficient,
                    $"Insufficient department budget. Available {budget.AvailableAmount:N0}, "
                    + $"required {amount:N0}, shortfall {amount - budget.AvailableAmount:N0}.")
                .With("availableAmount", budget.AvailableAmount)
                .With("requiredAmount", amount)
                .With("shortfallAmount", amount - budget.AvailableAmount);
        }

        await _budgets.ApplyAmountsAsync(budget.Id, amount, 0, 0, 0, ct);

        return await WriteLedgerAsync(
            budget, BudgetTransactionTypes.Reserve, amount,
            balanceAfter: budget.AvailableAmount - amount,
            request: request,
            reason: $"Reserved for issue request {request.RequestNumber}",
            auditAction: AuditActions.BudgetReserve,
            ct: ct);
    }

    /// <summary>
    /// Hoàn ngân sách đã giữ chỗ: GPS reject, hủy request (OQ-01, OQ-02) hoặc
    /// phần chưa xuất khi đóng thiếu hàng (OQ-12).
    /// </summary>
    public async Task<BudgetTransaction?> RefundAsync(
        IssueRequest request, decimal amount, string reason, CancellationToken ct = default, bool settlement = false)
    {
        if (amount <= 0)
        {
            return null;
        }

        RequireTransaction();

        if (await _budgets.HasTransactionAsync(request.Id, BudgetTransactionTypes.Refund, ct))
        {
            throw new ConflictException(
                RequisitionErrors.BudgetAlreadyRefunded,
                "Budget has already been refunded for this request.");
        }

        var budget = await LockBudgetAsync(request.DepartmentId, request.BudgetPeriodId, ct, settlement);

        // Hoàn thì nhả phần đang giữ chỗ ra, đồng thời cộng vào cột đã hoàn để
        // vẫn nhìn được tổng tiền đã quay về trong kỳ.
        await _budgets.ApplyAmountsAsync(budget.Id, -amount, 0, amount, 0, ct);

        return await WriteLedgerAsync(
            budget, BudgetTransactionTypes.Refund, amount,
            balanceAfter: budget.AvailableAmount + amount,
            request: request,
            reason: reason,
            auditAction: AuditActions.BudgetRefund,
            ct: ct);
    }

    /// <summary>
    /// Chốt phần đã thực xuất: chuyển từ giữ chỗ sang đã dùng. Số khả dụng không
    /// đổi vì khoản này đã được trừ từ lúc Leader approve.
    /// </summary>
    public async Task<BudgetTransaction?> ConsumeAsync(
        IssueRequest request, decimal amount, CancellationToken ct = default, bool settlement = false)
    {
        if (amount <= 0)
        {
            return null;
        }

        RequireTransaction();

        if (await _budgets.HasTransactionAsync(request.Id, BudgetTransactionTypes.Consume, ct))
        {
            throw new ConflictException(
                ErrorCodes.Conflict,
                "Budget has already been consumed for this request.");
        }

        var budget = await LockBudgetAsync(request.DepartmentId, request.BudgetPeriodId, ct, settlement);

        await _budgets.ApplyAmountsAsync(budget.Id, -amount, amount, 0, 0, ct);

        return await WriteLedgerAsync(
            budget, BudgetTransactionTypes.Consume, amount,
            balanceAfter: budget.AvailableAmount,
            request: request,
            reason: $"Consumed issued amount for request {request.RequestNumber}",
            auditAction: AuditActions.BudgetConsume,
            ct: ct);
    }

    /// <summary>
    /// Mở kỳ ngân sách trọn một năm dương lịch và cấp ngân sách gốc cho từng phòng.
    ///
    /// Ngân sách gốc không ghi vào sổ cái, giống dữ liệu các kỳ trước: sổ cái chỉ
    /// chứa phát sinh, và đối soát chỉ so phần phát sinh. Dấu vết nằm ở audit log.
    /// </summary>
    public Task<BudgetPeriodDto> OpenPeriodAsync(
        OpenBudgetPeriodRequest request, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var period = new BudgetPeriod
            {
                Code      = $"FY{request.Year:D4}",
                Name      = $"Năm tài chính {request.Year:D4}",
                StartDate = new DateOnly(request.Year, 1, 1),
                EndDate   = new DateOnly(request.Year, 12, 31),
            };

            var periods = await _budgets.GetPeriodsForUpdateAsync(innerCt);

            if (periods.Any(p => string.Equals(p.Code, period.Code, StringComparison.OrdinalIgnoreCase)))
            {
                throw new BusinessRuleException(
                    ErrorCodes.DuplicateCode, $"Budget period {period.Code} already exists.");
            }

            // Hai kỳ chồng ngày thì phiếu xuất không biết trừ tiền vào kỳ nào.
            var overlap = periods.FirstOrDefault(p => p.StartDate <= period.EndDate && p.EndDate >= period.StartDate);

            if (overlap is not null)
            {
                throw new BusinessRuleException(
                    RequisitionErrors.BudgetPeriodOverlap,
                    $"Budget period {period.Code} overlaps existing period {overlap.Code}.");
            }

            period.Id = await _budgets.InsertPeriodAsync(period, innerCt);

            await _audit.LogAsync(
                AuditActions.PeriodOpen, AuditEntityTypes.BudgetPeriod, period.Id,
                newValue: new { period.Code, period.StartDate, period.EndDate },
                description: $"Opened budget period {period.Code}",
                cancellationToken: innerCt);

            await InsertAllocationsAsync(period, request.Allocations, innerCt);

            return ToDto(period);
        }, cancellationToken: ct);

    /// <summary>Cấp ngân sách cho phòng còn thiếu trong kỳ đã mở. Phòng đã có thì phải dùng điều chỉnh.</summary>
    public Task<BudgetPeriodDto> AllocateAsync(
        int periodId, AllocateBudgetRequest request, CancellationToken ct = default) =>
        _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var period = (await _budgets.GetPeriodsForUpdateAsync(innerCt)).FirstOrDefault(p => p.Id == periodId)
                         ?? throw new NotFoundException(
                             RequisitionErrors.BudgetNotConfigured, "Budget period not found.");

            if (!period.IsOpen)
            {
                throw new BusinessRuleException(
                    RequisitionErrors.BudgetPeriodClosed,
                    $"Budget period {period.Code} is closed; no new transactions are allowed.");
            }

            await InsertAllocationsAsync(period, request.Allocations, innerCt);

            return ToDto(period);
        }, cancellationToken: ct);

    /// <summary>Kế toán điều chỉnh ngân sách, cộng hoặc trừ.</summary>
    public async Task<DepartmentBudgetDto> AdjustAsync(
        AdjustBudgetRequest request, CancellationToken ct = default)
    {
        if (request.Amount == 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, "Adjustment amount must be non-zero.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            throw new BusinessRuleException(
                ErrorCodes.ReasonRequired, "Budget adjustment reason is required.");
        }

        return await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var budget = await LockBudgetAsync(request.DepartmentId, request.BudgetPeriodId, innerCt);

            var available = budget.AvailableAmount + request.Amount;

            if (available < 0)
            {
                throw new BusinessRuleException(
                        RequisitionErrors.BudgetInsufficient,
                        "This adjustment would result in a negative available budget.")
                    .With("availableAmount", budget.AvailableAmount)
                    .With("requiredAmount", -request.Amount);
            }

            await _budgets.ApplyAmountsAsync(budget.Id, 0, 0, 0, request.Amount, innerCt);

            await WriteLedgerAsync(
                budget, BudgetTransactionTypes.Adjustment, request.Amount,
                balanceAfter: available,
                request: null,
                reason: request.Reason.Trim(),
                auditAction: AuditActions.BudgetAdjust,
                ct: innerCt);

            var updated = await _budgets.GetAsync(request.DepartmentId, request.BudgetPeriodId, innerCt);

            return ToDto(updated!);
        }, cancellationToken: ct);
    }

    /// <summary>
    /// Cấp thêm ngân sách do đối chiếu SAP, kèm số hiệu phiếu điều chỉnh để hai
    /// phía nhìn được nhau (spec 12.1 bước 7).
    ///
    /// Tách khỏi <see cref="AdjustAsync"/> vì ở đây người bấm không gõ tay số
    /// tiền từ đầu: nó đến từ chênh lệch đã tính được, và cần để lại dấu vết
    /// ngược về lô đối chiếu. Phần siết (số tiền khác 0, không làm âm khả dụng,
    /// bắt buộc lý do) vẫn dùng chung đường, không nới ra.
    /// </summary>
    /// <returns>Id bút toán ngân sách vừa ghi.</returns>
    public async Task<long> AdjustForReconciliationAsync(
        int departmentId, int budgetPeriodId, decimal amount,
        string reason, string referenceNo, CancellationToken ct = default)
    {
        if (amount == 0)
        {
            throw new BusinessRuleException(
                ErrorCodes.ValidationFailed, "Adjustment amount must be non-zero.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new BusinessRuleException(
                ErrorCodes.ReasonRequired, "Budget adjustment reason is required.");
        }

        return await _uow.ExecuteInTransactionAsync(async innerCt =>
        {
            var budget    = await LockBudgetAsync(departmentId, budgetPeriodId, innerCt);
            var available = budget.AvailableAmount + amount;

            if (available < 0)
            {
                throw new BusinessRuleException(
                        RequisitionErrors.BudgetInsufficient,
                        "This adjustment would result in a negative available budget.")
                    .With("availableAmount", budget.AvailableAmount)
                    .With("requiredAmount", -amount);
            }

            await _budgets.ApplyAmountsAsync(budget.Id, 0, 0, 0, amount, innerCt);

            var transaction = await WriteLedgerAsync(
                budget, BudgetTransactionTypes.Adjustment, amount,
                balanceAfter: available,
                request: null,
                reason: reason.Trim(),
                auditAction: AuditActions.BudgetAdjust,
                ct: innerCt,
                referenceNo: referenceNo);

            return transaction.Id;
        }, cancellationToken: ct);
    }

    // ----------------------------------------------------------------- nội bộ --

    private async Task InsertAllocationsAsync(
        BudgetPeriod period, IReadOnlyList<BudgetAllocationInput> allocations, CancellationToken ct)
    {
        foreach (var allocation in allocations)
        {
            if (await _budgets.GetAsync(allocation.DepartmentId, period.Id, ct) is { } existing)
            {
                throw new ConflictException(
                    ErrorCodes.Conflict,
                    $"Department {existing.DepartmentCode} already has a budget in {period.Code}; use an adjustment instead.");
            }

            var id = await _budgets.InsertAllocationAsync(allocation.DepartmentId, period.Id, allocation.Amount, ct);

            if (id == 0)
            {
                throw new BusinessRuleException(
                    ErrorCodes.ValidationFailed,
                    $"Department #{allocation.DepartmentId} does not exist or is inactive.");
            }

            await _audit.LogAsync(
                AuditActions.Create, AuditEntityTypes.DepartmentBudget, id,
                newValue: new { period = period.Code, allocation.DepartmentId, allocation.Amount },
                description: $"Allocated initial budget for {period.Code}",
                cancellationToken: ct);
        }
    }

    /// <summary>
    /// Admin, Kế toán, PM và GPS được xem ngân sách toàn nhà máy.
    /// Requester và Leader chỉ được xem ngân sách thuộc phòng ban của chính mình.
    /// </summary>
    private async Task<int?> ResolveScopedDepartmentIdAsync(CancellationToken ct)
    {
        if (_currentUser.IsInRole(RoleCodes.Admin)
            || _currentUser.IsInRole(RoleCodes.Accounting)
            || _currentUser.IsInRole(RoleCodes.Pm)
            || _currentUser.IsInRole(RoleCodes.Gps))
        {
            return null;
        }

        var user = await _users.GetByIdAsync(_currentUser.UserId ?? 0, ct);
        return user?.DepartmentId ?? -1;
    }

    private async Task<DepartmentBudget> LockBudgetAsync(
        int departmentId, int periodId, CancellationToken ct, bool settlement = false)
    {
        var period = await _budgets.GetPeriodByIdAsync(periodId, ct)
                     ?? throw new NotFoundException(
                         RequisitionErrors.BudgetNotConfigured, "Budget period not found.");

        // Quyết toán khoản đã giữ chỗ thì luôn được: hàng đã ra khỏi kho rồi, từ
        // chối ở đây chỉ làm tiền treo mãi trong một kỳ đã đóng.
        if (!period.IsOpen && !settlement)
        {
            throw new BusinessRuleException(
                RequisitionErrors.BudgetPeriodClosed,
                $"Budget period {period.Code} is closed; no new transactions are allowed.");
        }

        return await _budgets.GetForUpdateAsync(departmentId, periodId, ct)
               ?? throw new BusinessRuleException(
                   RequisitionErrors.BudgetNotConfigured,
                   "Department does not have a budget allocated for this period.");
    }

    private async Task<BudgetTransaction> WriteLedgerAsync(
        DepartmentBudget budget,
        string type,
        decimal amount,
        decimal balanceAfter,
        IssueRequest? request,
        string reason,
        string auditAction,
        CancellationToken ct,
        string? referenceNo = null)
    {
        var transaction = new BudgetTransaction
        {
            DepartmentBudgetId = budget.Id,
            TransactionType    = type,
            Amount             = amount,
            IssueRequestId     = request?.Id,
            ReferenceNo        = referenceNo ?? request?.RequestNumber,
            Reason             = reason,
            BalanceAfter       = balanceAfter,
            CreatedByUserId    = _currentUser.UserId,
            CreatedByUserName  = _currentUser.UserName,
            CreatedAt          = _clock.UtcNow,
        };

        transaction.Id = await _budgets.InsertTransactionAsync(transaction, ct);

        await _audit.LogAsync(
            auditAction,
            AuditEntityTypes.DepartmentBudget,
            budget.Id,
            newValue: new
            {
                type,
                amount,
                balanceAfter,
                requestNumber = request?.RequestNumber,
                departmentCode = budget.DepartmentCode,
            },
            description: reason,
            cancellationToken: ct);

        _logger.LogInformation(
            "Ngân sách {Department} {Type} {Amount}; khả dụng còn {Balance}.",
            budget.DepartmentCode, type, amount, balanceAfter);

        return transaction;
    }

    /// <summary>
    /// Chặn lập trình viên gọi nhầm ngoài transaction: tiền đổi mà trạng thái
    /// request không đổi là tình huống không bao giờ được phép xảy ra.
    /// </summary>
    private void RequireTransaction()
    {
        if (!_uow.HasActiveTransaction)
        {
            throw new InvalidOperationException(
                "Budget operations must execute within the caller's active transaction (spec 19.1).");
        }
    }

    private static BudgetPeriodDto ToDto(BudgetPeriod p) =>
        new(p.Id, p.Code, p.Name, p.StartDate, p.EndDate, p.Status);

    private static DepartmentBudgetDto ToDto(DepartmentBudget b) =>
        new(b.Id, b.DepartmentId, b.DepartmentCode, b.DepartmentName,
            b.BudgetPeriodId, b.BudgetPeriodCode,
            b.BudgetAmount, b.AdjustedAmount, b.ReservedAmount,
            b.UsedAmount, b.RefundedAmount, b.AvailableAmount);

    private static BudgetTransactionDto ToDto(BudgetTransaction t) =>
        new(t.Id, t.TransactionType, t.Amount, t.IssueRequestId, t.RequestNumber,
            t.ReferenceNo, t.Reason, t.BalanceAfter, t.CreatedByUserName, t.CreatedAt);
}

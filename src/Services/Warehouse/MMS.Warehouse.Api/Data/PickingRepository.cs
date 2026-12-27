using Microsoft.Data.SqlClient;

namespace MMS.Warehousing;

public sealed class PickingRepository : IPickingRepository
{
    /// <summary>Mã lỗi SQL Server cho vi phạm chỉ mục duy nhất.</summary>
    private const int UniqueViolation           = 2601;
    private const int UniqueConstraintViolation = 2627;

    private readonly IUnitOfWork _uow;

    public PickingRepository(IUnitOfWork uow) => _uow = uow;

    // ------------------------------------------------------------ phiên --

    public async Task<int> InsertSessionAsync(PickingSession session, CancellationToken ct = default)
    {
        try
        {
            return await _uow.ExecuteScalarSpAsync<int>(
                "dbo.usp_Picking_InsertSession",
                new
                {
                    session.IssueRequestId,
                    session.ClaimedByUserId,
                    session.ClaimedAt,
                    session.ExpiresAt,
                    session.DeviceId,
                    session.CreatedAt
                }, ct);
        }
        catch (SqlException ex) when (ex.Number is UniqueViolation or UniqueConstraintViolation)
        {
            throw new DuplicateClaimException(ex);
        }
    }

    public Task<PickingSession?> GetActiveSessionAsync(int issueRequestId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<PickingSession>(
            "dbo.usp_Picking_GetActiveSession", new { IssueRequestId = issueRequestId }, ct);

    public Task<PickingSession?> GetLatestSessionAsync(int issueRequestId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<PickingSession>(
            "dbo.usp_Picking_GetLatestSession", new { IssueRequestId = issueRequestId }, ct);

    public Task<PickingSession?> GetSessionForUpdateAsync(int sessionId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<PickingSession>(
            "dbo.usp_Picking_GetSessionForUpdate", new { SessionId = sessionId }, ct);

    public Task<PickingSession?> GetSessionByIdAsync(int sessionId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<PickingSession>(
            "dbo.usp_Picking_GetSessionById", new { SessionId = sessionId }, ct);

    public Task<int> ReleaseSessionAsync(
        int sessionId, string releaseType, int? releasedByUserId, string? reason,
        DateTime releasedAt, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Picking_ReleaseSession",
            new
            {
                SessionId        = sessionId,
                ReleaseType      = releaseType,
                ReleasedByUserId = releasedByUserId,
                Reason           = reason,
                ReleasedAt       = releasedAt
            }, ct);

    public Task<int> TouchSessionAsync(
        int sessionId, DateTime lastScanAt, DateTime expiresAt, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Picking_TouchSession",
            new { SessionId = sessionId, LastScanAt = lastScanAt, ExpiresAt = expiresAt }, ct);

    public async Task<IReadOnlyList<PickingSession>> GetExpiredSessionsAsync(
        DateTime asOf, int limit, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<PickingSession>(
            "dbo.usp_Picking_GetExpiredSessions", new { AsOf = asOf, Limit = limit }, ct)];

    // ------------------------------------------------------------- quét --

    public Task<int> InsertScanAsync(PickingScan scan, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Picking_InsertScan",
            new
            {
                scan.PickingSessionId,
                scan.IssueRequestId,
                scan.IssueRequestDetailId,
                scan.ScanId,
                scan.ScanType,
                scan.PackageId,
                scan.MaterialId,
                scan.LotId,
                scan.Quantity,
                scan.ScannedByUserId,
                scan.DeviceId,
                scan.ClientScannedAt,
                scan.Note,
                scan.CreatedAt
            }, ct);

    public Task<PickingScan?> GetScanByScanIdAsync(Guid scanId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<PickingScan>(
            "dbo.usp_Picking_GetScanByScanId", new { ScanId = scanId }, ct);

    public Task<PickingScan?> GetScanByIdAsync(int id, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<PickingScan>(
            "dbo.usp_Picking_GetScanById", new { Id = id }, ct);

    public async Task<IReadOnlyList<PickingScan>> GetScansAsync(
        int issueRequestId, bool includeVoided, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<PickingScan>(
            "dbo.usp_Picking_GetScans",
            new { IssueRequestId = issueRequestId, IncludeVoided = includeVoided }, ct)];

    public Task<int> VoidScanAsync(
        int scanId, int voidedByUserId, string reason, DateTime voidedAt, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Picking_VoidScan",
            new { ScanId = scanId, VoidedByUserId = voidedByUserId, Reason = reason, VoidedAt = voidedAt }, ct);

    public Task<PickingScan?> GetActiveScanForPackageAsync(int packageId, CancellationToken ct = default) =>
        _uow.QueryFirstOrDefaultSpAsync<PickingScan>(
            "dbo.usp_Picking_GetActiveScanForPackage", new { PackageId = packageId }, ct);

    public async Task<IReadOnlyList<PickingScan>> GetActiveScansForPackageAsync(
        int packageId, CancellationToken ct = default) =>
        [.. await _uow.QuerySpAsync<PickingScan>(
            "dbo.usp_Picking_GetActiveScansForPackage", new { PackageId = packageId }, ct)];

    // ------------------------------------------------------ phiếu xuất --

    public async Task<string> NextTransactionNumberAsync(DateTime now, CancellationToken ct = default)
    {
        const string prefix = "GI";
        var periodKey = now.ToString("yyyyMM");

        var next = await _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_DocumentCounters_Next",
            new { Prefix = prefix, PeriodKey = periodKey }, ct);

        return $"{prefix}-{periodKey}-{next:D4}";
    }

    public Task<int> InsertTransactionAsync(IssueTransaction transaction, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Picking_InsertTransaction",
            new
            {
                transaction.TransactionNumber,
                transaction.IssueRequestId,
                transaction.WarehouseId,
                transaction.IssuedByUserId,
                transaction.TransactionDate,
                transaction.TotalQuantity,
                transaction.TotalAmount,
                transaction.IsShortClosed,
                transaction.ClosingReason,
                transaction.CreatedAt
            }, ct);

    public Task<int> UpdateTransactionTotalsAsync(
        int transactionId, decimal totalQuantity, decimal totalAmount, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Picking_UpdateTransactionTotals",
            new { TransactionId = transactionId, TotalQuantity = totalQuantity, TotalAmount = totalAmount }, ct);

    public Task<int> InsertTransactionLineAsync(IssueTransactionLine line, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Picking_InsertTransactionLine",
            new
            {
                line.IssueTransactionId,
                line.IssueRequestDetailId,
                line.MaterialId,
                line.WarehouseId,
                line.LotId,
                line.BinId,
                line.Quantity,
                line.UnitCost,
                line.UnitPrice,
                line.Amount,
                line.CreatedAt
            }, ct);

    public async Task<IssueTransaction?> GetTransactionByRequestAsync(
        int issueRequestId, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Picking_GetTransactionByRequest",
            new { IssueRequestId = issueRequestId }, ct);

        var header = await grid.ReadFirstOrDefaultAsync<IssueTransaction>();

        if (header is null)
        {
            return null;
        }

        header.Lines = (await grid.ReadAsync<IssueTransactionLine>()).ToList();
        return header;
    }

    public Task<int> AddIssuedQuantityAsync(
        int issueRequestDetailId, decimal quantity, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_Picking_AddIssuedQuantity",
            new { IssueRequestDetailId = issueRequestDetailId, Quantity = quantity }, ct);

    public Task<int> SetLineShortageReasonAsync(
        int issueRequestDetailId, int? shortageReasonId, CancellationToken ct = default) =>
        _uow.ExecuteScalarSpAsync<int>(
            "dbo.usp_IssueRequestDetails_SetShortageReason",
            new { Id = issueRequestDetailId, ShortageReasonId = shortageReasonId }, ct);

    public async Task<PickingBoardData> GetBoardDataAsync(
        int issueRequestId, CancellationToken ct = default)
    {
        await using var grid = await _uow.QueryMultipleSpAsync(
            "dbo.usp_Picking_GetBoardData",
            new { IssueRequestId = issueRequestId }, ct);

        var session = await grid.ReadFirstOrDefaultAsync<PickingSession>();
        var scans   = (await grid.ReadAsync<PickingScan>()).ToList();
        var tx      = await grid.ReadFirstOrDefaultAsync<IssueTransaction>();
        var txLines = (await grid.ReadAsync<IssueTransactionLine>()).ToList();

        if (tx is not null)
        {
            tx.Lines = txLines;
        }

        var metrics = (await grid.ReadAsync<PickingLineMetric>()).ToList();

        return new PickingBoardData(session, scans, tx, metrics);
    }

    public async Task<IReadOnlyList<PickingQueueItem>> GetQueueAsync(
        int top, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<PickingQueueItem>(
            "dbo.usp_Picking_GetQueue", new { Top = top }, ct)).ToList();

    public async Task<IReadOnlyList<PickingDesktopLineRow>> GetDesktopLinesAsync(
        string mode, int top, CancellationToken ct = default) =>
        (await _uow.QuerySpAsync<PickingDesktopLineRow>(
            "dbo.usp_Picking_GetDesktopLines", new { Mode = mode, Top = top }, ct)).ToList();
}

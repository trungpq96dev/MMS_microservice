using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MMS.Requisition.Features.Dashboard;

/// <summary>Phần số liệu của service này trên trang tổng quan; chỉ Reporting gọi.</summary>
[ApiController]
[Authorize]
[Route("internal/dashboard")]
public sealed class InternalDashboardController(IUnitOfWork uow) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<RequisitionDashboardSlice>> GetAsync(
        [FromQuery] int days, [FromQuery] int listSize, CancellationToken cancellationToken)
    {
        await using var grid = await uow.QueryMultipleAsync(
            """
            DECLARE @WindowStart DATETIME2(3) = DATEADD(DAY, -@days, SYSUTCDATETIME());

            SELECT COUNT(1) FROM dbo.IssueRequests WHERE ApprovalStatus IN (N'Submitted', N'LeaderApproved');
            SELECT COUNT(1) FROM dbo.IssueRequests
            WHERE ApprovalStatus IN (N'Submitted', N'LeaderApproved') AND ISNULL(SubmittedAt, CreatedAt) >= @WindowStart;

            SELECT d.Id AS DepartmentId, d.Code AS DepartmentCode, d.Name AS DepartmentName, p.Code AS PeriodCode,
                   CAST(p.StartDate AS DATETIME) AS PeriodStartDate, CAST(p.EndDate AS DATETIME) AS PeriodEndDate,
                   b.BudgetAmount + ISNULL(b.AdjustedAmount, 0) AS AllocatedAmount,
                   b.ReservedAmount, b.UsedAmount, b.AvailableAmount,
                   CASE WHEN b.BudgetAmount + ISNULL(b.AdjustedAmount, 0) > 0
                        THEN ROUND((b.UsedAmount + b.ReservedAmount) * 100.0 / (b.BudgetAmount + ISNULL(b.AdjustedAmount, 0)), 1)
                        ELSE CAST(0 AS DECIMAL(18,1)) END AS ConsumedPercent
            FROM dbo.DepartmentBudgets b
            JOIN dbo.DepartmentReplicas d ON d.Id = b.DepartmentId
            JOIN dbo.BudgetPeriods p      ON p.Id = b.BudgetPeriodId
            -- Kỳ năm sau có thể mở sẵn từ trước; chỉ lấy kỳ mới nhất đã bắt đầu.
            WHERE p.Id = (SELECT TOP (1) Id FROM dbo.BudgetPeriods
                          WHERE Status = N'Open' AND StartDate <= CAST(SYSUTCDATETIME() AS DATE)
                          ORDER BY StartDate DESC)
            ORDER BY d.Code;

            SELECT TOP (@listSize) r.Id AS EntityId, r.RequestNumber AS Number, r.Purpose AS Title, r.ApprovalStatus AS Status,
                   u.FullName AS ActorName, ISNULL(r.SubmittedAt, r.CreatedAt) AS At
            FROM dbo.IssueRequests r
            JOIN dbo.UserReplicas u ON u.Id = r.RequesterUserId
            WHERE r.ApprovalStatus IN (N'Submitted', N'LeaderApproved')
            ORDER BY ISNULL(r.SubmittedAt, r.CreatedAt) DESC;
            """, new { days, listSize }, cancellationToken);

        return Ok(new RequisitionDashboardSlice(
            await grid.ReadSingleAsync<int>(), await grid.ReadSingleAsync<int>(),
            (await grid.ReadAsync<DashboardBudgetDto>()).ToList(),
            (await grid.ReadAsync<DashboardApprovalRow>()).ToList()));
    }
}

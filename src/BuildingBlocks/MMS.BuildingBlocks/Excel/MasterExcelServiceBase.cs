using System.Globalization;

namespace MMS.BuildingBlocks;

/// <summary>
/// Khung Import/Export Excel danh mục. Mỗi service chỉ khai báo danh mục nó sở hữu;
/// MERGE, audit và event cùng một transaction, cache xóa sau khi commit.
/// </summary>
public abstract class MasterExcelServiceBase(
    IMasterExcelCodec codec, IUnitOfWork uow, IAuditService audit, ICurrentUser currentUser, IDateTimeProvider clock)
{
    private const int ExportMaxRows = 10_000;

    /// <summary>Kích thước mỗi lượt lấy, đúng bằng trần của <see cref="PagedQuery"/>.</summary>
    private const int ExportPageSize = 200;

    /// <summary>
    /// Lấy hết các trang của một danh sách.
    ///
    /// <see cref="PagedQuery"/> ép <c>PageSize</c> về tối đa 200, và trần ấy
    /// bảo vệ API công khai nên không được nâng. Xin một trang 10.000 dòng rồi
    /// tin vào nó là file export lặng lẽ cụt ở dòng 200: không lỗi, không cảnh
    /// báo, chỉ thiếu — cho tới khi có người ngồi so số.
    /// </summary>
    protected static async Task<List<T>> AllPagesAsync<T>(
        Func<PagedQuery, Task<PagedResult<T>>> fetchPage)
    {
        var all = new List<T>();

        for (var page = 1; ; page++)
        {
            var result = await fetchPage(new PagedQuery { Page = page, PageSize = ExportPageSize });

            all.AddRange(result.Items);

            // Dừng khi trang cuối ngắn hơn, khi đã đủ tổng số, hoặc khi chạm
            // trần export — trần sau cùng là chốt chặn chống vòng lặp vô tận
            // nếu nguồn dữ liệu trả về khác mong đợi.
            if (result.Items.Count < ExportPageSize
                || all.Count >= result.TotalCount
                || all.Count >= ExportMaxRows)
            {
                break;
            }
        }

        return all;
    }

    protected IMasterExcelCodec Codec => codec;
    protected IUnitOfWork Uow => uow;
    protected ICurrentUser CurrentUser => currentUser;

    protected const string XlsxContentType = MasterExcelExportResult.XlsxContentType;

    protected abstract IReadOnlySet<string> Entities { get; }

    protected abstract Task<MasterExcelExportResult> ExportCoreAsync(string entity, string stamp, CancellationToken ct);

    protected abstract Task<MasterImportResultDto> ImportCoreAsync(
        string entity, Guid batchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct);

    /// <summary>Xếp event cho các dòng vừa đổi, trong transaction của lần import.</summary>
    protected abstract Task PublishAsync(string entity, IReadOnlyCollection<string> codes, CancellationToken ct);

    protected abstract Task InvalidateAsync(string entity, IReadOnlyCollection<string> codes, CancellationToken ct);

    /// <summary>Cột chứa mã định danh của danh mục.</summary>
    protected virtual string KeyColumn(string entity) => "Code";

    public Task<MasterExcelExportResult> ExportAsync(string entity, CancellationToken ct = default) =>
        ExportCoreAsync(Normalize(entity), clock.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture), ct);

    public async Task<MasterImportResultDto> ImportAsync(string entity, Stream stream, CancellationToken ct = default)
    {
        var key   = Normalize(entity);
        var rows  = codec.ReadRows(stream);
        var codes = rows
            .Select(r => MasterExcelCells.GetText(r, KeyColumn(key)))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var result = await uow.ExecuteInTransactionAsync(async token =>
        {
            var merged = await ImportCoreAsync(key, Guid.NewGuid(), rows, currentUser.UserId, clock.UtcNow, token);

            if (merged.AffectedRows > 0)
            {
                await PublishAsync(key, codes, token);
                await audit.LogAsync(
                    AuditActions.Update, "MasterExcelImport", merged.ImportBatchId.ToString(),
                    newValue: new
                    {
                        merged.ImportBatchId, merged.Entity, merged.TotalRows, merged.CreatedCount,
                        merged.UpdatedCount, merged.AffectedRows, merged.FailedCount,
                    },
                    description: $"Imported & merged Master '{merged.Entity}' (batch {merged.ImportBatchId:D}): +{merged.CreatedCount} created, ~{merged.UpdatedCount} updated ({merged.AffectedRows} affected), {merged.FailedCount} failed",
                    cancellationToken: token);
            }

            return merged;
        }, cancellationToken: ct);

        if (result.AffectedRows > 0)
        {
            await InvalidateAsync(key, codes, ct);
        }

        return result;
    }

    private string Normalize(string entity)
    {
        var key = (entity ?? string.Empty).Trim().ToLowerInvariant();

        return Entities.Contains(key) ? key : throw new BusinessRuleException(
            ErrorCodes.ValidationFailed,
            $"Master entity '{entity}' does not support Excel Import/Export. "
            + "Supported entities: materials, categories, uoms, suppliers, warehouses, departments, users, roles.");
    }
}

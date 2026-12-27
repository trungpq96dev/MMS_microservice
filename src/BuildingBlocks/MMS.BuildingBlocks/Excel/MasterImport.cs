using System.Data;
using System.Reflection;
using Microsoft.Data.SqlClient;

namespace MMS.BuildingBlocks;

/// <summary>Chi tiết 1 dòng lỗi khi Import Master từ Excel.</summary>
public sealed record MasterImportRowError(
    int RowNumber,
    string? Key,
    string Message);

/// <summary>Tổng hợp kết quả Import Master Data từ file Excel qua bảng tạm + SP MERGE theo GUID.</summary>
public sealed record MasterImportResultDto(
    string Entity,
    int TotalRows,
    int CreatedCount,
    int UpdatedCount,
    int FailedCount,
    IReadOnlyList<MasterImportRowError> Errors,
    Guid ImportBatchId = default,
    int AffectedRows = 0);

/// <summary>Nạp các dòng vào bảng tạm rồi gọi SP MERGE. Tên thuộc tính của dòng = tên cột bảng tạm.</summary>
public sealed class MasterImportStore(IUnitOfWork uow)
{
    public async Task<MasterImportResultDto> StageAndMergeAsync<TRow>(
        string entity, string stagingTable, string mergeProcedure, Guid batchId, IReadOnlyList<TRow> rows,
        int? actorUserId, DateTime whenUtc, CancellationToken ct)
    {
        if (rows.Count == 0)
        {
            return new MasterImportResultDto(entity, 0, 0, 0, 0, [], batchId);
        }

        var properties = typeof(TRow).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var table      = new DataTable();
        table.Columns.Add("ImportBatchId", typeof(Guid));
        foreach (var p in properties)
        {
            table.Columns.Add(p.Name, Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType);
        }

        foreach (var row in rows)
        {
            table.Rows.Add([batchId, .. properties.Select(p => p.GetValue(row) ?? DBNull.Value)]);
        }

        using (var bulk = new SqlBulkCopy(
                   (SqlConnection)uow.Connection, SqlBulkCopyOptions.Default, (SqlTransaction?)uow.Transaction))
        {
            bulk.DestinationTableName = stagingTable;
            bulk.BatchSize            = 1000;
            foreach (DataColumn column in table.Columns)
            {
                bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            }

            await bulk.WriteToServerAsync(table, ct);
        }

        await using var grid = await uow.QueryMultipleSpAsync(
            mergeProcedure, new { ImportBatchId = batchId, ActorUserId = actorUserId, WhenUtc = whenUtc }, ct);

        var summary = await grid.ReadSingleAsync<Summary>();
        var errors  = (await grid.ReadAsync<MasterImportRowError>()).ToList();
        uow.RecordAffectedRows(summary.AffectedRows);

        return new MasterImportResultDto(
            entity, summary.TotalRows, summary.CreatedCount, summary.UpdatedCount, summary.FailedCount,
            errors, batchId, summary.AffectedRows);
    }

    private sealed class Summary
    {
        public int TotalRows { get; set; }
        public int CreatedCount { get; set; }
        public int UpdatedCount { get; set; }
        public int FailedCount { get; set; }
        public int AffectedRows { get; set; }
    }
}

using System.Data;
using Dapper;

namespace MMS.BuildingBlocks;

/// <summary>
/// Gói các lệnh Dapper lại để mọi repository luôn gắn đúng transaction và
/// CancellationToken của UnitOfWork, đồng thời tự ghi nhận số dòng thay đổi
/// (AffectedRows) từ các Stored Procedure Create/Update/Delete để báo về UI.
/// </summary>
public static class SqlRunner
{
    public static CommandDefinition Command(
        this IUnitOfWork uow,
        string sql,
        object? parameters = null,
        CancellationToken cancellationToken = default,
        int? commandTimeout = null,
        CommandType commandType = CommandType.Text) =>
        new(sql, parameters, uow.Transaction, commandTimeout, commandType,
            CommandFlags.Buffered, cancellationToken);

    public static Task<IEnumerable<T>> QueryAsync<T>(
        this IUnitOfWork uow, string sql, object? parameters = null,
        CancellationToken cancellationToken = default) =>
        uow.Connection.QueryAsync<T>(uow.Command(sql, parameters, cancellationToken));

    public static Task<T?> QueryFirstOrDefaultAsync<T>(
        this IUnitOfWork uow, string sql, object? parameters = null,
        CancellationToken cancellationToken = default) =>
        uow.Connection.QueryFirstOrDefaultAsync<T>(uow.Command(sql, parameters, cancellationToken));

    public static Task<T> ExecuteScalarAsync<T>(
        this IUnitOfWork uow, string sql, object? parameters = null,
        CancellationToken cancellationToken = default) =>
        uow.Connection.ExecuteScalarAsync<T>(uow.Command(sql, parameters, cancellationToken))!;

    public static Task<int> ExecuteAsync(
        this IUnitOfWork uow, string sql, object? parameters = null,
        CancellationToken cancellationToken = default) =>
        uow.Connection.ExecuteAsync(uow.Command(sql, parameters, cancellationToken));

    public static Task<SqlMapper.GridReader> QueryMultipleAsync(
        this IUnitOfWork uow, string sql, object? parameters = null,
        CancellationToken cancellationToken = default) =>
        uow.Connection.QueryMultipleAsync(uow.Command(sql, parameters, cancellationToken));

    // --------------------------------------------------- Stored Procedures --

    public static Task<IEnumerable<T>> QuerySpAsync<T>(
        this IUnitOfWork uow, string storedProcedure, object? parameters = null,
        CancellationToken cancellationToken = default) =>
        uow.Connection.QueryAsync<T>(
            uow.Command(storedProcedure, parameters, cancellationToken, commandType: CommandType.StoredProcedure));

    public static Task<T?> QueryFirstOrDefaultSpAsync<T>(
        this IUnitOfWork uow, string storedProcedure, object? parameters = null,
        CancellationToken cancellationToken = default) =>
        uow.Connection.QueryFirstOrDefaultAsync<T>(
            uow.Command(storedProcedure, parameters, cancellationToken, commandType: CommandType.StoredProcedure));

    public static async Task<T> ExecuteScalarSpAsync<T>(
        this IUnitOfWork uow, string storedProcedure, object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        var result = await uow.Connection.ExecuteScalarAsync<T>(
            uow.Command(storedProcedure, parameters, cancellationToken, commandType: CommandType.StoredProcedure))!;

        if (typeof(T) == typeof(int) && result is int intVal && intVal > 0 && !IsSystemSideEffectSp(storedProcedure))
        {
            if (IsCountReturningSp(storedProcedure))
            {
                uow.RecordAffectedRows(intVal);
            }
            else if (IsInsertSp(storedProcedure))
            {
                uow.RecordAffectedRows(1);
            }
        }

        return result!;
    }

    public static async Task<int> ExecuteSpAsync(
        this IUnitOfWork uow, string storedProcedure, object? parameters = null,
        CancellationToken cancellationToken = default)
    {
        // Các SP Delete/SetRoles đã trả về SELECT @AffectedRows AS AffectedRows;
        // đọc trực tiếp scalar để lấy chính xác số dòng đã tác động.
        if (IsCountReturningSp(storedProcedure) && !IsSystemSideEffectSp(storedProcedure))
        {
            var affected = await uow.Connection.ExecuteScalarAsync<int>(
                uow.Command(storedProcedure, parameters, cancellationToken, commandType: CommandType.StoredProcedure));
            if (affected > 0)
            {
                uow.RecordAffectedRows(affected);
            }
            return affected;
        }

        return await uow.Connection.ExecuteAsync(
            uow.Command(storedProcedure, parameters, cancellationToken, commandType: CommandType.StoredProcedure));
    }

    public static Task<SqlMapper.GridReader> QueryMultipleSpAsync(
        this IUnitOfWork uow, string storedProcedure, object? parameters = null,
        CancellationToken cancellationToken = default) =>
        uow.Connection.QueryMultipleAsync(
            uow.Command(storedProcedure, parameters, cancellationToken, commandType: CommandType.StoredProcedure));

    private static bool IsSystemSideEffectSp(string sp) =>
        sp.Contains("AuditLogs_", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("Outbox_", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("RefreshTokens_", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("EmailNotifications_", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("DocumentCounters_", StringComparison.OrdinalIgnoreCase);

    private static bool IsInsertSp(string sp) =>
        sp.Contains("_Insert", StringComparison.OrdinalIgnoreCase);

    private static bool IsCountReturningSp(string sp) =>
        sp.Contains("_Update", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("_Delete", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("_SetActive", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("_ResetPassword", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("_SetRoles", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("_ChangeStatus", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("_ChangeApprovalStatus", StringComparison.OrdinalIgnoreCase)
        || sp.Contains("_ChangeFulfillmentStatus", StringComparison.OrdinalIgnoreCase);
}

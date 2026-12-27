using System.Data;

namespace MMS.BuildingBlocks;

/// <summary>
/// Một kết nối SQL cho mỗi HTTP request, kèm transaction tường minh (QĐ-02).
/// Repository dùng <see cref="Connection"/> và <see cref="Transaction"/>;
/// service quyết định khi nào mở/commit transaction.
/// Không dùng TransactionScope để tránh escalate sang MSDTC.
/// </summary>
public interface IUnitOfWork : IAsyncDisposable
{
    IDbConnection Connection { get; }

    IDbTransaction? Transaction { get; }

    bool HasActiveTransaction { get; }

    /// <summary>Tổng số bản ghi nghiệp vụ thay đổi (Insert/Update/Delete/Merge) trong request hiện tại.</summary>
    int AffectedRows { get; }

    /// <summary>Cộng dồn số bản ghi đã thay đổi từ kết quả Stored Procedure để trả về UI qua header X-Affected-Rows.</summary>
    void RecordAffectedRows(int count);

    Task BeginTransactionAsync(
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);

    Task CommitAsync(CancellationToken cancellationToken = default);

    Task RollbackAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Chạy <paramref name="action"/> trong một transaction: lỗi ở bất kỳ bước nào
    /// thì rollback toàn bộ (spec 19.1).
    /// </summary>
    Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);
}

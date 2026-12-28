using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace MMS.BuildingBlocks;

/// <summary>
/// Một kết nối SQL cho mỗi HTTP request kèm transaction tường minh (QĐ-02).
/// Lồng nhau thì gọi trong cùng transaction của lớp ngoài, nên service gọi service
/// vẫn chỉ có đúng một transaction và rollback là toàn bộ (spec 19.1).
/// </summary>
public sealed class UnitOfWork : IUnitOfWork
{
    private const int DeadlockVictim = 1205;
    private const int MaxAttempts    = 3;

    private readonly SqlConnection _connection;
    private SqlTransaction? _transaction;
    private bool _disposed;
    private int _affectedRows;

    public UnitOfWork(IOptions<DatabaseOptions> options)
    {
        _connection = new SqlConnection(options.Value.ConnectionString);
    }

    /// <summary>
    /// Kết nối đang mở. Mở đồng bộ ở lần dùng đầu tiên: connection pool làm việc này
    /// gần như tức thời nên không đáng để phức tạp hóa chữ ký của toàn bộ repository.
    /// </summary>
    public IDbConnection Connection
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_connection.State != ConnectionState.Open)
            {
                _connection.Open();
            }

            return _connection;
        }
    }

    public IDbTransaction? Transaction => _transaction;

    public bool HasActiveTransaction => _transaction is not null;

    public int AffectedRows => _affectedRows;

    public void RecordAffectedRows(int count)
    {
        if (count > 0)
        {
            _affectedRows += count;
        }
    }

    public async Task BeginTransactionAsync(
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_transaction is not null)
        {
            throw new InvalidOperationException("Đã có transaction đang mở trên UnitOfWork này.");
        }

        if (_connection.State != ConnectionState.Open)
        {
            await _connection.OpenAsync(cancellationToken);
        }

        _transaction = (SqlTransaction)await _connection.BeginTransactionAsync(isolationLevel, cancellationToken);
    }

    public async Task CommitAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction is null)
        {
            throw new InvalidOperationException("Không có transaction nào để commit.");
        }

        try
        {
            await _transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task RollbackAsync(CancellationToken cancellationToken = default)
    {
        if (_transaction is null)
        {
            return;
        }

        try
        {
            await _transaction.RollbackAsync(cancellationToken);
        }
        finally
        {
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }

    public async Task<T> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<T>> action,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default)
    {
        // Lồng nhau: dùng lại transaction của lớp ngoài thay vì mở transaction thứ hai.
        if (_transaction is not null)
        {
            return await action(cancellationToken);
        }

        var affectedBefore = AffectedRows;

        for (var attempt = 1; ; attempt++)
        {
            await BeginTransactionAsync(isolationLevel, cancellationToken);

            try
            {
                var result = await action(cancellationToken);
                await CommitAsync(cancellationToken);
                return result;
            }
            catch (SqlException ex) when (ex.Number == DeadlockVictim && attempt < MaxAttempts)
            {
                // SQL Server đã hủy cả transaction nên chạy lại từ đầu là an toàn. Chờ lệch nhau để không khóa chéo lần nữa.
                await RollbackAsync(CancellationToken.None);
                _affectedRows = affectedBefore;
                await Task.Delay(Random.Shared.Next(20, 100) * attempt, cancellationToken);
            }
            catch
            {
                await RollbackAsync(CancellationToken.None);
                throw;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // Request kết thúc mà transaction còn mở nghĩa là có lỗi: rollback cho chắc.
        if (_transaction is not null)
        {
            await _transaction.RollbackAsync();
            await _transaction.DisposeAsync();
            _transaction = null;
        }

        await _connection.DisposeAsync();
    }
}

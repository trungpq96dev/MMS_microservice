using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MMS.BuildingBlocks;

/// <summary>
/// Ghi audit log từ Backend (spec 13.2).
///
/// Dùng chung IUnitOfWork với nghiệp vụ nên bản ghi audit nằm trong cùng transaction:
/// nghiệp vụ rollback thì audit cũng rollback, không bao giờ có audit "ma" cho
/// một thao tác chưa từng xảy ra (QĐ-09).
/// </summary>
public sealed class AuditService : IAuditService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy   = JsonNamingPolicy.CamelCase,
        WriteIndented          = false
    };

    /// <summary>Thuộc tính không bao giờ được ghi vào audit (spec 19.4).</summary>
    private static readonly HashSet<string> RedactedProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "passwordHash", "token", "accessToken", "refreshToken",
        "tokenHash", "secret", "apiKey", "rowVersion"
    };

    private readonly IAuditLogRepository _repository;
    private readonly ICurrentUser        _currentUser;
    private readonly IDateTimeProvider   _clock;

    public AuditService(
        IAuditLogRepository repository,
        ICurrentUser currentUser,
        IDateTimeProvider clock)
    {
        _repository  = repository;
        _currentUser = currentUser;
        _clock       = clock;
    }

    public Task LogAsync(
        string action,
        string entityType,
        object? entityId = null,
        object? oldValue = null,
        object? newValue = null,
        string? description = null,
        CancellationToken cancellationToken = default) =>
        _repository.InsertAsync(new AuditLog
        {
            UserId        = _currentUser.UserId,
            UserName      = _currentUser.UserName,
            Action        = action,
            EntityType    = entityType,
            EntityId      = entityId?.ToString(),
            OldValue      = Serialize(oldValue),
            NewValue      = Serialize(newValue),
            DeviceId      = Truncate(_currentUser.DeviceId, 128),
            IPAddress     = Truncate(_currentUser.IpAddress, 64),
            Description   = Truncate(description, 500),
            CorrelationId = _currentUser.CorrelationId,
            CreatedAt     = _clock.UtcNow
        }, cancellationToken);

    public Task LogAsAsync(
        int userId,
        string userName,
        string action,
        string entityType,
        object? entityId = null,
        string? description = null,
        CancellationToken cancellationToken = default) =>
        _repository.InsertAsync(new AuditLog
        {
            UserId        = userId,
            UserName      = Truncate(userName, 64),
            Action        = action,
            EntityType    = entityType,
            EntityId      = entityId?.ToString(),
            DeviceId      = Truncate(_currentUser.DeviceId, 128),
            IPAddress     = Truncate(_currentUser.IpAddress, 64),
            Description   = Truncate(description, 500),
            CorrelationId = _currentUser.CorrelationId,
            CreatedAt     = _clock.UtcNow
        }, cancellationToken);

    public Task LogAnonymousAsync(
        string action,
        string entityType,
        object? entityId = null,
        string? description = null,
        CancellationToken cancellationToken = default) =>
        _repository.InsertAsync(new AuditLog
        {
            UserId        = null,
            UserName      = entityId?.ToString(),
            Action        = action,
            EntityType    = entityType,
            EntityId      = entityId?.ToString(),
            DeviceId      = Truncate(_currentUser.DeviceId, 128),
            IPAddress     = Truncate(_currentUser.IpAddress, 64),
            Description   = Truncate(description, 500),
            CorrelationId = _currentUser.CorrelationId,
            CreatedAt     = _clock.UtcNow
        }, cancellationToken);

    /// <summary>Serialize sang JSON và che các trường nhạy cảm.</summary>
    private static string? Serialize(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var node = JsonSerializer.SerializeToNode(value, SerializerOptions);

        if (node is JsonObject obj)
        {
            foreach (var key in obj.Select(p => p.Key).ToList())
            {
                if (RedactedProperties.Contains(key))
                {
                    obj[key] = "***";
                }
            }
        }

        return node?.ToJsonString(SerializerOptions);
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) || value.Length <= maxLength
            ? value
            : value[..maxLength];
}

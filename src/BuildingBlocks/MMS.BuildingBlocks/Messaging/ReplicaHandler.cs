using System.Reflection;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MMS.Contracts;

namespace MMS.BuildingBlocks;

/// <summary>Bảng nào chứa bản sao của event T.</summary>
public sealed record ReplicaTable<T>(string Name);

/// <summary>
/// Ghi event vào bảng bản sao cùng tên cột. Event cũ hơn bản đang giữ bị bỏ qua.
/// Danh sách được lưu dạng JSON.
/// </summary>
public sealed class ReplicaHandler<T>(IUnitOfWork uow, ReplicaTable<T> table) : IIntegrationEventHandler<T>
    where T : IIntegrationEvent
{
    private static readonly PropertyInfo[] Columns =
        typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance);

    public Task HandleAsync(T integrationEvent, MessageContext context, CancellationToken ct)
    {
        var parameters = new DynamicParameters();
        parameters.Add("Version", context.Sequence);

        foreach (var column in Columns)
        {
            var value = column.GetValue(integrationEvent);
            parameters.Add(column.Name, value switch
            {
                IReadOnlyList<string> list => JsonSerializer.Serialize(list),
                DateOnly date              => date.ToDateTime(TimeOnly.MinValue),
                _                          => value
            });
        }

        var names   = Columns.Select(c => c.Name).Append("Version").ToList();
        var updates = string.Join(", ", names.Where(n => n != "Id").Select(n => $"[{n}] = @{n}"));

        return uow.ExecuteAsync(
            $"""
             MERGE {table.Name} WITH (HOLDLOCK) AS t
             USING (SELECT @Id AS Id) AS s ON t.Id = s.Id
             WHEN MATCHED AND t.Version < @Version THEN UPDATE SET {updates}
             WHEN NOT MATCHED THEN
                 INSERT ({string.Join(", ", names.Select(n => $"[{n}]"))})
                 VALUES ({string.Join(", ", names.Select(n => "@" + n))});
             """, parameters, ct);
    }
}

public static class ReplicaExtensions
{
    public static IServiceCollection AddReplica<T>(this IServiceCollection services, string table)
        where T : IIntegrationEvent
    {
        services.AddSingleton(new ReplicaTable<T>(table));
        return services.AddEventHandler<T, ReplicaHandler<T>>();
    }
}

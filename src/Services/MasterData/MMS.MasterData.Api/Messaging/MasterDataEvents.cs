using System.Text.Json;

namespace MMS.MasterData.Messaging;

/// <summary>Đọc trạng thái hiện tại rồi xếp vào Outbox, trong transaction của nơi gọi.</summary>
public sealed class MasterDataEvents(IUnitOfWork uow, IOutbox outbox)
{
    private static readonly Dictionary<Type, string> Sources = new()
    {
        [typeof(DepartmentChanged)] =
            "SELECT Id, Code, Name, IsActive, ManagerUserId FROM dbo.Departments",
        [typeof(MaterialChanged)] =
            """
            SELECT Id, MaterialCode, MaterialName, Description, CategoryId, UomId, SupplierId,
                   DefaultWarehouseId, DestinationWarehouseId, DefaultBinId, ExpiryDate, MaterialRoutingType,
                   BudgetRequired, PackingRequired, MasterMaterialSize, AllowSizeRounding,
                   FIFORequired, StandardPrice, MinStockLevel, IsActive, PickingStrategy
            FROM dbo.Materials
            """,
        [typeof(UnitOfMeasureChanged)] = "SELECT Id, Code, Name, IsActive FROM dbo.UnitsOfMeasure",
        [typeof(WarehouseChanged)]     = "SELECT Id, Code, Name, WarehouseType, IsActive FROM dbo.Warehouses",
        [typeof(WarehouseBinChanged)] =
            "SELECT Id, WarehouseId, Code, Name, ZoneCode, RackCode, ShelfLevel, BinPurpose, IsActive FROM dbo.WarehouseBins",
        [typeof(ShortageReasonChanged)] =
            "SELECT Id, Code, NameEn, NameVi, Scope, SortOrder, IsActive FROM dbo.ShortageReasons",
        [typeof(SupplierChanged)] =
            "SELECT Id, Code, Name, ContactName, Email, Phone, Address, IsActive FROM dbo.Suppliers",
        [typeof(MaterialCategoryChanged)] = "SELECT Id, Code, Name, IsActive FROM dbo.MaterialCategories",
    };

    /// <summary>UPDLOCK giữ dòng tới khi commit nên thứ tự event khớp thứ tự thay đổi.</summary>
    public async Task ChangedAsync<T>(int id, CancellationToken ct) where T : IIntegrationEvent =>
        await outbox.EnqueueAsync((await ReadAsync<T>("WHERE Id = @id", new { id }, ct)).Single(), ct);

    /// <summary>Sau khi import Excel: phát lại mọi dòng có mã nằm trong file.</summary>
    public async Task ChangedByCodeAsync<T>(string column, IReadOnlyCollection<string> codes, CancellationToken ct)
        where T : IIntegrationEvent
    {
        var rows = await ReadAsync<T>(
            $"WHERE {column} IN (SELECT value COLLATE DATABASE_DEFAULT FROM OPENJSON(@codes))",
            new { codes = JsonSerializer.Serialize(codes) }, ct);

        foreach (var row in rows)
        {
            await outbox.EnqueueAsync(row, ct);
        }
    }

    public async Task PublishAllAsync<T>(CancellationToken ct) where T : IIntegrationEvent
    {
        foreach (var row in await ReadAsync<T>("", null, ct))
        {
            await outbox.EnqueueAsync(row, ct);
        }
    }

    /// <summary>Qua JSON để cột tự khớp với record của event, kể cả DateOnly.</summary>
    private async Task<List<T>> ReadAsync<T>(string where, object? args, CancellationToken ct)
    {
        var rows = await uow.QueryAsync<string>(
            $"""
             SELECT (SELECT s.* FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER)
             FROM ({Sources[typeof(T)]} WITH (UPDLOCK, HOLDLOCK) {where}) s
             ORDER BY s.Id;
             """, args, ct);

        return rows.Select(json => JsonSerializer.Deserialize<T>(json, JsonSerializerOptions.Web)!).ToList();
    }
}

public sealed class MasterDataSnapshot(MasterDataEvents events) : ISnapshotSource
{
    public string Name => "masterdata:v4";

    public async Task PublishAsync(CancellationToken ct)
    {
        await events.PublishAllAsync<UnitOfMeasureChanged>(ct);
        await events.PublishAllAsync<WarehouseChanged>(ct);
        await events.PublishAllAsync<WarehouseBinChanged>(ct);
        await events.PublishAllAsync<SupplierChanged>(ct);
        await events.PublishAllAsync<MaterialCategoryChanged>(ct);
        await events.PublishAllAsync<MaterialChanged>(ct);
        await events.PublishAllAsync<ShortageReasonChanged>(ct);
        await events.PublishAllAsync<DepartmentChanged>(ct);
    }
}

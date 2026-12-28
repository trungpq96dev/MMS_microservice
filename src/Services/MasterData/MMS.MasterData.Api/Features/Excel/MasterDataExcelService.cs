using System.Globalization;
using static MMS.BuildingBlocks.MasterExcelCells;

namespace MMS.MasterData.Features.Excel;

public sealed class MasterDataExcelService(
    IMasterExcelCodec codec, MasterImportStore store, IUnitOfWork uow, IAuditService audit,
    ICurrentUser currentUser, IDateTimeProvider clock, ICacheService cache,
    MasterDataEvents events, IMaterialRepository materials, ICategoryRepository categoryRepository, ISupplierRepository supplierRepository, IUnitRepository unitRepository,
    IWarehouseRepository warehouses, IDepartmentRepository departments) : MasterExcelServiceBase(codec, uow, audit, currentUser, clock)
{
    protected override IReadOnlySet<string> Entities { get; } = new HashSet<string> { "materials", "categories", "uoms", "suppliers", "warehouses", "departments" };

    protected override Task<MasterExcelExportResult> ExportCoreAsync(string entity, string stamp, CancellationToken ct) => entity switch
    {
        "materials" => ExportMaterialsAsync(stamp, ct),
        "categories" => ExportCategoriesAsync(stamp, ct),
        "uoms" => ExportUomsAsync(stamp, ct),
        "suppliers" => ExportSuppliersAsync(stamp, ct),
        "warehouses" => ExportWarehousesAsync(stamp, ct),
        _ => ExportDepartmentsAsync(stamp, ct),
    };

    protected override Task<MasterImportResultDto> ImportCoreAsync(
        string entity, Guid batchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct) => entity switch
    {
        "materials" => ImportMaterialsAsync(batchId, rows, actorId, now, ct),
        "categories" => ImportCategoriesAsync(batchId, rows, actorId, now, ct),
        "uoms" => ImportUomsAsync(batchId, rows, actorId, now, ct),
        "suppliers" => ImportSuppliersAsync(batchId, rows, actorId, now, ct),
        "warehouses" => ImportWarehousesAsync(batchId, rows, actorId, now, ct),
        _ => ImportDepartmentsAsync(batchId, rows, actorId, now, ct),
    };

    protected override string KeyColumn(string entity) => entity == "materials" ? "MaterialCode" : "Code";

    protected override Task PublishAsync(string entity, IReadOnlyCollection<string> codes, CancellationToken ct) => entity switch
    {
        "materials"  => events.ChangedByCodeAsync<MaterialChanged>("MaterialCode", codes, ct),
        "categories" => events.ChangedByCodeAsync<MaterialCategoryChanged>("Code", codes, ct),
        "uoms"       => events.ChangedByCodeAsync<UnitOfMeasureChanged>("Code", codes, ct),
        "suppliers"  => events.ChangedByCodeAsync<SupplierChanged>("Code", codes, ct),
        "warehouses" => events.ChangedByCodeAsync<WarehouseChanged>("Code", codes, ct),
        _            => events.ChangedByCodeAsync<DepartmentChanged>("Code", codes, ct),
    };

    /// <summary>Chi tiết vật tư, kho, phòng ban cache theo Id nên phải xóa từng khóa.</summary>
    protected override async Task InvalidateAsync(string entity, IReadOnlyCollection<string> codes, CancellationToken ct)
    {
        (string Table, string Column, Func<int, string> Key)? perId = entity switch
        {
            "materials"   => ("dbo.Materials", "MaterialCode", CacheKeys.Material),
            "warehouses"  => ("dbo.Warehouses", "Code", CacheKeys.Warehouse),
            "departments" => ("dbo.Departments", "Code", CacheKeys.Department),
            _             => null
        };

        if (perId is { } p)
        {
            var ids = await Uow.QueryAsync<int>(
                $"SELECT Id FROM {p.Table} WHERE {p.Column} IN (SELECT value COLLATE DATABASE_DEFAULT FROM OPENJSON(@codes));",
                new { codes = System.Text.Json.JsonSerializer.Serialize(codes) }, ct);
            await cache.RemoveManyAsync(ids.Select(p.Key), ct);
            return;
        }

        await cache.RemoveAsync(
            entity switch { "categories" => CacheKeys.Categories, "uoms" => CacheKeys.Units, _ => CacheKeys.Suppliers }, ct);
    }

    private static readonly HashSet<string> ValidWarehouseTypes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            WarehouseTypes.Gps,
            WarehouseTypes.Paint,
            WarehouseTypes.Special,
            WarehouseTypes.Other,
        };

    // =============================================================== MATERIALS

    private async Task<MasterExcelExportResult> ExportMaterialsAsync(string stamp, CancellationToken ct)
    {
        var rows = await AllPagesAsync(q => materials.SearchAsync(q, null, null, cancellationToken: ct));

        string[] headers =
        [
            "MaterialCode", "MaterialName", "Description",
            "CategoryCode", "UomCode", "SupplierCode", "SupplierName",
            "DefaultWarehouseCode", "DestinationWarehouseCode", "DefaultBinCode", "ExpiryDate",
            "BudgetRequired", "PackingRequired", "MasterMaterialSize", "AllowSizeRounding",
            "FIFORequired", "StandardPrice", "MinStockLevel", "IsActive",
        ];

        var dataRows = rows.Select(m => (IReadOnlyList<object?>)
        [
            m.MaterialCode, m.MaterialName, m.Description,
            m.CategoryCode, m.UomCode, m.SupplierCode, m.SupplierName,
            m.DefaultWarehouseCode, m.DestinationWarehouseCode, m.DefaultBinCode,
            m.ExpiryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            m.BudgetRequired, m.PackingRequired, m.MasterMaterialSize, m.AllowSizeRounding,
            m.FIFORequired, m.StandardPrice, m.MinStockLevel, m.IsActive,
        ]).ToList();

        MasterExcelColumnGuide[] guides =
        [
            new("MaterialCode", "Unique material code (existing -> update, new -> insert)", true, "MAT-031"),
            new("MaterialName", "Material name", true, "SKF 6205 Ball Bearing"),
            new("Description", "Detailed description", false, "Box of 10 pcs"),
            new("CategoryCode", "Material category code (must exist in Categories)", true, "MECH"),
            new("UomCode", "Unit of measure code (must exist in Units of Measure)", true, "PCS"),
            new("SupplierCode", "Supplier code (resolved to SupplierId in DB)", false, "SUP-005"),
            new("SupplierName", "Reference supplier name (exported for reference, ignored on import)", false, "SKF Vietnam Co."),
            new("DefaultWarehouseCode", "Default warehouse code", false, "WH-GPS"),
            new("DestinationWarehouseCode", "Destination warehouse code", false, "WH-GPS"),
            new("BudgetRequired", "Budget check required (1 = Yes, 0 = No)", false, "1"),
            new("PackingRequired", "QR package splitting required (1 = Yes, 0 = No)", false, "1"),
            new("MasterMaterialSize", "Standard pack size (> 0; >= 1 if PackingRequired = 1)", true, "10"),
            new("AllowSizeRounding", "Pack-size rounding on supplier orders (1 = Required, 0 = Loose allowed)", false, "1"),
            new("FIFORequired", "FIFO picking required (1 = Yes, 0 = No)", false, "1"),
            new("StandardPrice", "Standard unit price in VND (>= 0)", true, "100000"),
            new("MinStockLevel", "Minimum stock level", false, "20"),
            new("IsActive", "Active status (1 = Active, 0 = Inactive)", false, "1"),
        ];

        var bytes = Codec.WriteWorkbook("Materials", headers, dataRows, guides);
        return new MasterExcelExportResult(bytes, $"master_materials_{stamp}.xlsx", XlsxContentType);
    }

    private Task<MasterImportResultDto> ImportMaterialsAsync(
        Guid importBatchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct)
    {
        var staged = new List<StgMaterialRow>(rows.Count);

        foreach (var row in rows)
        {
            var code = GetText(row, "MaterialCode")?.ToUpperInvariant();
            try
            {
                if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Missing MaterialCode.");
                var name              = RequireText(row, "MaterialName", "Material name");
                var catCode           = RequireText(row, "CategoryCode", "Category code").ToUpperInvariant();
                var uomCode           = RequireText(row, "UomCode", "UoM code").ToUpperInvariant();
                var supCode           = GetText(row, "SupplierCode")?.ToUpperInvariant();
                var defWhCode         = GetText(row, "DefaultWarehouseCode")?.ToUpperInvariant();
                var dstWhCode         = GetText(row, "DestinationWarehouseCode")?.ToUpperInvariant();
                var binCode           = GetText(row, "DefaultBinCode")?.ToUpperInvariant();
                var expiryDate        = ParseNullableDate(row, "ExpiryDate");

                // null = "file không nói gì về cột này". Merge sẽ giữ nguyên
                // giá trị đang có khi cập nhật, và chỉ lấy mặc định khi tạo
                // mới. Quy ô trống về mặc định ngay ở đây là xóa dữ liệu của
                // người ta bằng một file ba cột.
                var budgetRequired    = ParseNullableBool(row, "BudgetRequired");
                var packingRequired   = ParseNullableBool(row, "PackingRequired");
                var masterSize        = ParseNullableDecimal(row, "MasterMaterialSize");
                var allowSizeRounding = ParseNullableBool(row, "AllowSizeRounding");
                var fifoRequired      = ParseNullableBool(row, "FIFORequired");
                var standardPrice     = ParseNullableDecimal(row, "StandardPrice");
                var minStock          = ParseNullableDecimal(row, "MinStockLevel");
                var isActive          = ParseNullableBool(row, "IsActive");

                if (masterSize is <= 0) throw new InvalidOperationException("MasterMaterialSize must be > 0.");
                if (packingRequired == true && masterSize is < 1) throw new InvalidOperationException("When PackingRequired = 1, MasterMaterialSize must be >= 1.");
                if (standardPrice is < 0) throw new InvalidOperationException("StandardPrice must be >= 0.");

                staged.Add(new StgMaterialRow(
                    row.RowNumber, code, name, GetText(row, "Description"),
                    catCode, uomCode, supCode, defWhCode, dstWhCode, binCode, expiryDate,
                    budgetRequired, packingRequired, masterSize, allowSizeRounding,
                    fifoRequired, standardPrice, minStock, isActive, true, null));
            }
            catch (Exception ex)
            {
                staged.Add(new StgMaterialRow(
                    row.RowNumber, code, null, null, null, null, null, null, null, null, null,
                    null, null, null, null, null, null, null, null, false, ex.Message));
            }
        }

        return store.StageAndMergeAsync(
            "materials", "dbo.Stg_MasterMaterials", "dbo.usp_MasterImport_MergeMaterials", importBatchId, staged, actorId, now, ct);
    }

    // ============================================================== CATEGORIES

    private async Task<MasterExcelExportResult> ExportCategoriesAsync(string stamp, CancellationToken ct)
    {
        var items = await categoryRepository.ListAllCategoriesAsync(ct);
        string[] headers = ["Code", "Name", "IsActive"];
        var dataRows = items.Select(c => (IReadOnlyList<object?>)[c.Code, c.Name, c.IsActive]).ToList();
        MasterExcelColumnGuide[] guides =
        [
            new("Code", "Unique material category code", true, "MECH"),
            new("Name", "Material category name", true, "Mechanical"),
            new("IsActive", "Status (1 = Active, 0 = Inactive)", false, "1"),
        ];

        var bytes = Codec.WriteWorkbook("Categories", headers, dataRows, guides);
        return new MasterExcelExportResult(bytes, $"master_categories_{stamp}.xlsx", XlsxContentType);
    }

    private Task<MasterImportResultDto> ImportCategoriesAsync(
        Guid importBatchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct)
    {
        var staged = new List<StgCategoryRow>(rows.Count);
        foreach (var row in rows)
        {
            var code = GetText(row, "Code")?.ToUpperInvariant();
            try
            {
                if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Missing Code.");
                var name     = RequireText(row, "Name", "Category name");
                var isActive = ParseBool(row, "IsActive", true);
                staged.Add(new StgCategoryRow(row.RowNumber, code, name, isActive, true, null));
            }
            catch (Exception ex)
            {
                staged.Add(new StgCategoryRow(row.RowNumber, code, null, true, false, ex.Message));
            }
        }

        return store.StageAndMergeAsync(
            "categories", "dbo.Stg_MasterCategories", "dbo.usp_MasterImport_MergeCategories", importBatchId, staged, actorId, now, ct);
    }

    // ==================================================================== UOMS

    private async Task<MasterExcelExportResult> ExportUomsAsync(string stamp, CancellationToken ct)
    {
        var items = await unitRepository.ListAllUnitsAsync(ct);
        string[] headers = ["Code", "Name", "DecimalPlaces", "IsActive"];
        var dataRows = items.Select(u => (IReadOnlyList<object?>)[u.Code, u.Name, (int)u.DecimalPlaces, u.IsActive]).ToList();
        MasterExcelColumnGuide[] guides =
        [
            new("Code", "Unique UoM code (max 16 characters)", true, "PCS"),
            new("Name", "Unit of measure name", true, "Piece"),
            new("DecimalPlaces", "Decimal places (0 to 4)", false, "0"),
            new("IsActive", "Status (1 = Active, 0 = Inactive)", false, "1"),
        ];

        var bytes = Codec.WriteWorkbook("UnitsOfMeasure", headers, dataRows, guides);
        return new MasterExcelExportResult(bytes, $"master_uoms_{stamp}.xlsx", XlsxContentType);
    }

    private Task<MasterImportResultDto> ImportUomsAsync(
        Guid importBatchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct)
    {
        var staged = new List<StgUnitRow>(rows.Count);
        foreach (var row in rows)
        {
            var code = GetText(row, "Code")?.ToUpperInvariant();
            try
            {
                if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Missing Code.");
                var name   = RequireText(row, "Name", "Unit of measure name");
                var decInt = ParseInt(row, "DecimalPlaces", 0);
                if (decInt < 0 || decInt > 4) throw new InvalidOperationException("DecimalPlaces must be between 0 and 4.");
                var isActive = ParseBool(row, "IsActive", true);
                staged.Add(new StgUnitRow(row.RowNumber, code, name, (byte)decInt, isActive, true, null));
            }
            catch (Exception ex)
            {
                staged.Add(new StgUnitRow(row.RowNumber, code, null, 0, true, false, ex.Message));
            }
        }

        return store.StageAndMergeAsync(
            "uoms", "dbo.Stg_MasterUnitsOfMeasure", "dbo.usp_MasterImport_MergeUnitsOfMeasure", importBatchId, staged, actorId, now, ct);
    }

    // =============================================================== SUPPLIERS

    private async Task<MasterExcelExportResult> ExportSuppliersAsync(string stamp, CancellationToken ct)
    {
        var rows = await AllPagesAsync(q => supplierRepository.SearchSuppliersAsync(q, cancellationToken: ct));
        string[] headers = ["Code", "Name", "ContactName", "Email", "Phone", "Address", "IsActive"];
        var dataRows = rows.Select(s => (IReadOnlyList<object?>)
            [s.Code, s.Name, s.ContactName, s.Email, s.Phone, s.Address, s.IsActive]).ToList();
        MasterExcelColumnGuide[] guides =
        [
            new("Code", "Unique supplier code", true, "SUP-016"),
            new("Name", "Supplier name", true, "ABC Equipment Co., Ltd."),
            new("ContactName", "Contact person", false, "John Doe"),
            new("Email", "Email for POs and documents", false, "sales@abc.example"),
            new("Phone", "Phone number", false, "0281234567"),
            new("Address", "Address", false, "Ho Chi Minh City"),
            new("IsActive", "Status (1 = Active, 0 = Inactive)", false, "1"),
        ];

        var bytes = Codec.WriteWorkbook("Suppliers", headers, dataRows, guides);
        return new MasterExcelExportResult(bytes, $"master_suppliers_{stamp}.xlsx", XlsxContentType);
    }

    private Task<MasterImportResultDto> ImportSuppliersAsync(
        Guid importBatchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct)
    {
        var staged = new List<StgSupplierRow>(rows.Count);
        foreach (var row in rows)
        {
            var code = GetText(row, "Code")?.ToUpperInvariant();
            try
            {
                if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Missing Code.");
                var name     = RequireText(row, "Name", "Supplier name");
                var isActive = ParseBool(row, "IsActive", true);
                staged.Add(new StgSupplierRow(
                    row.RowNumber, code, name,
                    GetText(row, "ContactName"), GetText(row, "Email"),
                    GetText(row, "Phone"), GetText(row, "Address"),
                    isActive, true, null));
            }
            catch (Exception ex)
            {
                staged.Add(new StgSupplierRow(row.RowNumber, code, null, null, null, null, null, true, false, ex.Message));
            }
        }

        return store.StageAndMergeAsync(
            "suppliers", "dbo.Stg_MasterSuppliers", "dbo.usp_MasterImport_MergeSuppliers", importBatchId, staged, actorId, now, ct);
    }

    // ============================================================== WAREHOUSES

    private async Task<MasterExcelExportResult> ExportWarehousesAsync(string stamp, CancellationToken ct)
    {
        var rows = await AllPagesAsync(q => warehouses.SearchAsync(q, ct));
        string[] headers = ["Code", "Name", "WarehouseType", "Description", "IsActive"];
        var dataRows = rows.Select(w => (IReadOnlyList<object?>)
            [w.Code, w.Name, w.WarehouseType, w.Description, w.IsActive]).ToList();
        MasterExcelColumnGuide[] guides =
        [
            new("Code", "Unique warehouse code", true, "WH-NEW"),
            new("Name", "Warehouse name", true, "Spare Parts Warehouse"),
            new("WarehouseType", "Warehouse type: GPS, Paint, Special, or Other", true, "Other"),
            new("Description", "Warehouse description", false, "Component storage warehouse"),
            new("IsActive", "Status (1 = Active, 0 = Inactive)", false, "1"),
        ];

        var bytes = Codec.WriteWorkbook("Warehouses", headers, dataRows, guides);
        return new MasterExcelExportResult(bytes, $"master_warehouses_{stamp}.xlsx", XlsxContentType);
    }

    private Task<MasterImportResultDto> ImportWarehousesAsync(
        Guid importBatchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct)
    {
        var staged = new List<StgWarehouseRow>(rows.Count);
        foreach (var row in rows)
        {
            var code = GetText(row, "Code")?.ToUpperInvariant();
            try
            {
                if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Missing Code.");
                var name   = RequireText(row, "Name", "Warehouse name");
                var whType = GetText(row, "WarehouseType") ?? WarehouseTypes.Other;
                var canonicalType = ValidWarehouseTypes.FirstOrDefault(
                    t => string.Equals(t, whType, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException(
                        $"Invalid WarehouseType '{whType}' (allowed values: GPS, Paint, Special, Other).");
                var isActive = ParseBool(row, "IsActive", true);

                staged.Add(new StgWarehouseRow(
                    row.RowNumber, code, name, canonicalType, GetText(row, "Description"), isActive, true, null));
            }
            catch (Exception ex)
            {
                staged.Add(new StgWarehouseRow(row.RowNumber, code, null, null, null, true, false, ex.Message));
            }
        }

        return store.StageAndMergeAsync(
            "warehouses", "dbo.Stg_MasterWarehouses", "dbo.usp_MasterImport_MergeWarehouses", importBatchId, staged, actorId, now, ct);
    }

    // ============================================================= DEPARTMENTS

    private async Task<MasterExcelExportResult> ExportDepartmentsAsync(string stamp, CancellationToken ct)
    {
        var rows  = await AllPagesAsync(q => departments.SearchAsync(q, ct));
        var users = (await Uow.QueryAsync<(int Id, string UserName)>("SELECT Id, UserName FROM dbo.UserReplicas;", null, ct))
            .ToDictionary(u => u.Id, u => u.UserName);

        string[] headers = ["Code", "Name", "ManagerUserName", "IsActive"];
        var dataRows = rows.Select(d => (IReadOnlyList<object?>)
        [
            d.Code,
            d.Name,
            d.ManagerUserId.HasValue && users.TryGetValue(d.ManagerUserId.Value, out var uName) ? uName : null,
            d.IsActive,
        ]).ToList();

        MasterExcelColumnGuide[] guides =
        [
            new("Code", "Unique department code", true, "PROD"),
            new("Name", "Department name", true, "Production"),
            new("ManagerUserName", "Department manager username", false, "leader"),
            new("IsActive", "Status (1 = Active, 0 = Inactive)", false, "1"),
        ];

        var bytes = Codec.WriteWorkbook("Departments", headers, dataRows, guides);
        return new MasterExcelExportResult(bytes, $"master_departments_{stamp}.xlsx", XlsxContentType);
    }

    private Task<MasterImportResultDto> ImportDepartmentsAsync(
        Guid importBatchId, IReadOnlyList<MasterExcelRow> rows, int? actorId, DateTime now, CancellationToken ct)
    {
        var staged = new List<StgDepartmentRow>(rows.Count);
        foreach (var row in rows)
        {
            var code = GetText(row, "Code")?.ToUpperInvariant();
            try
            {
                if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Missing Code.");
                var name     = RequireText(row, "Name", "Department name");
                var isActive = ParseBool(row, "IsActive", true);
                staged.Add(new StgDepartmentRow(
                    row.RowNumber, code, name, GetText(row, "ManagerUserName")?.ToLowerInvariant(), isActive, true, null));
            }
            catch (Exception ex)
            {
                staged.Add(new StgDepartmentRow(row.RowNumber, code, null, null, true, false, ex.Message));
            }
        }

        return store.StageAndMergeAsync(
            "departments", "dbo.Stg_MasterDepartments", "dbo.usp_MasterImport_MergeDepartments", importBatchId, staged, actorId, now, ct);
    }
}

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MMS.BuildingBlocks;

/// <summary>
/// Chạy các script trong thư mục database/ theo thứ tự tên file lúc khởi động
/// (chỉ bật ở Development). Script đã chạy được ghi vào dbo.SchemaVersions kèm
/// checksum nên không chạy lại; script sửa nội dung thì chạy lại — các script
/// đều viết idempotent nên an toàn.
///
/// Script có dòng "@initializer: skip" (ví dụ 01_create_database.sql) bị bỏ qua
/// vì lúc này đã kết nối sẵn vào database rồi.
///
/// Một thủ tục thường được định nghĩa lại ở nhiều script: bản đúng là bản ở
/// script có số lớn nhất. Vì thế chạy lại một script cũ là chưa đủ — nó ghi đè
/// thủ tục bằng bản cũ của chính nó, và các bản mới hơn ở script sau không được
/// chạy lại nên không giành lại được. Sau mỗi lần có script chạy lại, các batch
/// CREATE OR ALTER của mọi script đứng sau được phát lại theo đúng thứ tự tên
/// file để bản cuối cùng thắng (xem <see cref="ReplayProgrammabilityAsync"/>).
/// </summary>
public sealed partial class DatabaseInitializer
{
    private readonly DatabaseOptions _options;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(IOptions<DatabaseOptions> options, ILogger<DatabaseInitializer> logger)
    {
        _options = options.Value;
        _logger  = logger;
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        var scriptsPath = _options.ScriptsPath;

        if (string.IsNullOrWhiteSpace(scriptsPath) || !Directory.Exists(scriptsPath))
        {
            throw new InvalidOperationException($"Không tìm thấy thư mục script database: '{scriptsPath}'.");
        }

        var files = Directory
            .GetFiles(scriptsPath, "*.sql", SearchOption.TopDirectoryOnly)
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (files.Count == 0)
        {
            _logger.LogWarning("Thư mục {Path} không có script .sql nào.", scriptsPath);
            return;
        }

        await EnsureDatabaseExistsAsync(cancellationToken);

        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        // Chỉ một tiến trình được dựng schema tại một thời điểm.
        //
        // Nhiều instance cùng khởi động trên một database là chuyện thật: chạy
        // nhiều bản API sau cân bằng tải, rolling deploy, và bộ test tích hợp
        // dựng song song nhiều host. Không có khóa thì hai tiến trình cùng thấy
        // SchemaVersions trống rồi cùng CREATE TABLE, và tiến trình thua cuộc
        // ngã với "There is already an object named...".
        //
        // sp_getapplock với Owner = Session: khóa tự nhả khi connection đóng,
        // nên tiến trình chết giữa chừng không khóa chết các tiến trình sau.
        await AcquireSchemaLockAsync(connection, cancellationToken);

        await EnsureSchemaVersionsTableAsync(connection, cancellationToken);

        var applied = (await connection.QueryAsync<SchemaVersionRow>(
                new CommandDefinition(
                    "SELECT ScriptName, Checksum FROM dbo.SchemaVersions;",
                    cancellationToken: cancellationToken)))
            .ToDictionary(x => x.ScriptName, x => x.Checksum, StringComparer.OrdinalIgnoreCase);

        var scripts = new List<Script>(files.Count);

        foreach (var file in files)
        {
            var name    = Path.GetFileName(file);
            var content = await File.ReadAllTextAsync(file, Encoding.UTF8, cancellationToken);

            if (SkipMarker().IsMatch(content))
            {
                _logger.LogDebug("Bỏ qua {Script} (@initializer: skip).", name);
                continue;
            }

            scripts.Add(new Script(name, content));
        }

        // Vị trí script đầu tiên phải chạy lại, và có script nào đứng sau nó bị
        // bỏ qua hay không. Trên database dựng từ trống thì mọi script đều chạy,
        // không có gì bị bỏ qua, nên cũng không cần phát lại.
        var firstRanIndex    = -1;
        var skippedAfterThat = false;

        for (var i = 0; i < scripts.Count; i++)
        {
            var (name, content) = scripts[i];
            var checksum        = Checksum(content);

            if (applied.TryGetValue(name, out var previous) && previous == checksum)
            {
                if (firstRanIndex >= 0)
                {
                    skippedAfterThat = true;
                }

                continue;
            }

            if (firstRanIndex < 0)
            {
                firstRanIndex = i;
            }

            await RunScriptAsync(connection, name, content, checksum, cancellationToken);
        }

        if (firstRanIndex >= 0 && skippedAfterThat)
        {
            await ReplayProgrammabilityAsync(
                connection, scripts.Skip(firstRanIndex + 1), cancellationToken);
        }

        _logger.LogInformation("Database đã sẵn sàng ({Count} script được kiểm tra).", files.Count);
    }

    /// <summary>
    /// Phát lại các batch CREATE OR ALTER PROCEDURE/VIEW/FUNCTION/TRIGGER của
    /// những script đã cho, theo đúng thứ tự tên file, để định nghĩa mới nhất
    /// thắng sau khi một script cũ vừa được chạy lại.
    ///
    /// Chỉ phát lại phần thủ tục, không phát lại batch dữ liệu: nhiều script có
    /// cả phần seed (script 48 seed ma trận quyền chẳng hạn), chạy lại cả file
    /// sẽ cấp lại quyền cho vai trò mà quản trị viên đã cố ý gỡ.
    /// </summary>
    private async Task ReplayProgrammabilityAsync(
        SqlConnection connection, IEnumerable<Script> scripts, CancellationToken cancellationToken)
    {
        var replayed = 0;

        foreach (var (name, content) in scripts)
        {
            foreach (var batch in GoSeparator().Split(content))
            {
                if (!ProgrammabilityHeader().IsMatch(batch))
                {
                    continue;
                }

                try
                {
                    await connection.ExecuteAsync(new CommandDefinition(
                        batch,
                        commandTimeout: _options.CommandTimeoutSeconds,
                        cancellationToken: cancellationToken));

                    replayed++;
                }
                catch (SqlException ex)
                {
                    _logger.LogError(ex, "Lỗi khi phát lại thủ tục của {Script}.", name);
                    throw;
                }
            }
        }

        if (replayed > 0)
        {
            _logger.LogInformation(
                "Đã phát lại {Count} thủ tục/view/function của các script đứng sau script vừa chạy lại.",
                replayed);
        }
    }

    private async Task RunScriptAsync(
        SqlConnection connection, string name, string content, string checksum, CancellationToken cancellationToken)
    {
        var batches = GoSeparator().Split(content);
        var index   = 0;

        foreach (var batch in batches)
        {
            index++;

            if (string.IsNullOrWhiteSpace(batch))
            {
                continue;
            }

            try
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    batch,
                    commandTimeout: _options.CommandTimeoutSeconds,
                    cancellationToken: cancellationToken));
            }
            catch (SqlException ex)
            {
                _logger.LogError(ex, "Lỗi khi chạy {Script}, batch #{Batch}.", name, index);
                throw;
            }
        }

        await connection.ExecuteAsync(new CommandDefinition(
            """
            MERGE dbo.SchemaVersions AS t
            USING (SELECT @name AS ScriptName) AS s ON t.ScriptName = s.ScriptName
            WHEN MATCHED THEN UPDATE SET Checksum = @checksum, AppliedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED THEN INSERT (ScriptName, Checksum) VALUES (@name, @checksum);
            """,
            new { name, checksum },
            cancellationToken: cancellationToken));

        _logger.LogInformation("Đã áp dụng script {Script}.", name);
    }

    private static async Task EnsureSchemaVersionsTableAsync(
        SqlConnection connection, CancellationToken cancellationToken) =>
        await connection.ExecuteAsync(new CommandDefinition(
            """
            IF OBJECT_ID('dbo.SchemaVersions', 'U') IS NULL
            BEGIN
                CREATE TABLE dbo.SchemaVersions
                (
                    ScriptName NVARCHAR(128) NOT NULL,
                    Checksum   NVARCHAR(64)  NOT NULL,
                    AppliedAt  DATETIME2(3)  NOT NULL CONSTRAINT DF_SchemaVersions_AppliedAt DEFAULT (SYSUTCDATETIME()),
                    DurationMs INT           NULL,
                    CONSTRAINT PK_SchemaVersions PRIMARY KEY CLUSTERED (ScriptName)
                );
            END
            """,
            cancellationToken: cancellationToken));

    /// <summary>
    /// Giữ khóa tới khi connection đóng. Chờ tối đa 2 phút: dựng schema từ đầu
    /// mất vài giây, nhưng trên máy chậm thì vài tiến trình xếp hàng cũng lâu.
    /// </summary>
    /// <summary>
    /// Mỗi service sở hữu một database và tự tạo nó. Collation tiếng Việt và
    /// RCSI phải đặt ngay lúc tạo, vì so sánh chuỗi và khóa đều dựa vào chúng.
    /// </summary>
    private async Task EnsureDatabaseExistsAsync(CancellationToken cancellationToken)
    {
        var target = new SqlConnectionStringBuilder(_options.ConnectionString);
        var name   = target.InitialCatalog;
        target.InitialCatalog = "master";

        await using var connection = new SqlConnection(target.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        if (await connection.ExecuteScalarAsync<int?>("SELECT DB_ID(@name);", new { name }) is not null)
        {
            return;
        }

        var quoted = "[" + name.Replace("]", "]]") + "]";

        try
        {
            await connection.ExecuteAsync(
                $"CREATE DATABASE {quoted} COLLATE Vietnamese_CI_AS;", commandTimeout: 120);
            await connection.ExecuteAsync(
                $"ALTER DATABASE {quoted} SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;", commandTimeout: 120);
            _logger.LogInformation("Đã tạo database {Database}.", name);
        }
        catch (SqlException ex) when (ex.Number == 1801)
        {
            // Instance khác vừa tạo xong.
        }
    }

    private async Task AcquireSchemaLockAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        var result = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            """
            DECLARE @result INT;

            EXEC @result = sp_getapplock
                 @Resource     = 'MMS.DatabaseInitializer',
                 @LockMode     = 'Exclusive',
                 @LockOwner    = 'Session',
                 @LockTimeout  = 120000;

            SELECT @result;
            """,
            cancellationToken: cancellationToken));

        // 0 = lấy được ngay, 1 = lấy được sau khi chờ. Số âm là hỏng.
        if (result < 0)
        {
            throw new InvalidOperationException(
                $"Không lấy được khóa dựng schema (sp_getapplock trả {result}). " +
                "Có tiến trình khác đang dựng database quá lâu.");
        }
    }

    private static string Checksum(string content) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoSeparator();

    [GeneratedRegex(@"@initializer:\s*skip", RegexOptions.IgnoreCase)]
    private static partial Regex SkipMarker();

    /// <summary>Batch chỉ định nghĩa lại thủ tục, nên phát lại được mà không đụng dữ liệu.</summary>
    [GeneratedRegex(
        @"^\s*CREATE\s+OR\s+ALTER\s+(PROC|PROCEDURE|VIEW|FUNCTION|TRIGGER)\b",
        RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex ProgrammabilityHeader();

    /// <summary>Một script đã đọc sẵn nội dung, bỏ qua các script có @initializer: skip.</summary>
    private readonly record struct Script(string Name, string Content);

    /// <summary>Một dòng dbo.SchemaVersions; Dapper map theo tên cột.</summary>
    private sealed class SchemaVersionRow
    {
        public string ScriptName { get; init; } = string.Empty;
        public string Checksum { get; init; } = string.Empty;
    }
}

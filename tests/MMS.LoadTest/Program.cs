using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

// Thử tải qua Gateway: một nhóm chỉ đọc, một nhóm chạy trọn luồng xuất kho (tạo → duyệt → lấy hàng → hoàn tất).
// Tải xong thì chờ event chạy hết rồi kiểm sổ: nhanh mà sai số liệu thì coi như hỏng.
//
//   dotnet run -c Release --project tests/MMS.LoadTest -- --url http://localhost:5100 --readers 20 --writers 5 --seconds 30
//
// Mật khẩu tài khoản demo lấy từ biến môi trường MMS_LOAD_PASSWORD.

Console.OutputEncoding = System.Text.Encoding.UTF8;

var url      = Arg("url", "http://localhost:5100");
var readers  = int.Parse(Arg("readers", "20"));
var writers  = int.Parse(Arg("writers", "5"));
var seconds  = int.Parse(Arg("seconds", "30"));
var maxP95   = int.Parse(Arg("max-p95", "0"));
var tolerate = double.Parse(Arg("max-error-percent", "0"), System.Globalization.CultureInfo.InvariantCulture);
var password = Environment.GetEnvironmentVariable("MMS_LOAD_PASSWORD")
               ?? throw new InvalidOperationException("Thiếu MMS_LOAD_PASSWORD.");

using var http = new HttpClient(new SocketsHttpHandler { MaxConnectionsPerServer = 500 })
{
    BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(30)
};

var stats   = new ConcurrentDictionary<string, ConcurrentBag<double>>();
var errors  = new ConcurrentDictionary<string, int>();
var lag     = new ConcurrentBag<double>();
var issued  = new ConcurrentDictionary<int, int>();
var done    = new ConcurrentBag<int>();
var unsure  = new ConcurrentBag<(int Id, int Material)>(); // gọi hoàn tất mà mất câu trả lời: có thể đã xuất rồi
var tokens  = new Dictionary<string, string>();

foreach (var user in new[] { "admin", "requester", "leader", "gps", "warehouse" })
{
    using var response = await http.PostAsJsonAsync("/api/auth/login", new { userName = user, password });
    response.EnsureSuccessStatusCode();
    tokens[user] = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
}

// Ba vật tư còn nhiều hàng nhất: mọi luồng ghi dồn vào ba lô này để tranh chấp là thật.
var stock = (await Get("/api/inventory/balances?pageSize=200")).GetProperty("items").EnumerateArray()
    .Where(b => b.GetProperty("warehouseId").GetInt32() == 1)
    .OrderByDescending(b => b.GetProperty("availableQuantity").GetDecimal()).Take(3)
    .ToDictionary(b => b.GetProperty("materialId").GetInt32(), b => b.GetProperty("onHandQuantity").GetDecimal());
var materials = stock.Keys.ToArray();

string[] reads =
[
    "/api/materials?pageSize=20", "/api/inventory/balances?pageSize=20", "/api/issue-requests?pageSize=20", "/api/picking/queue",
    "/api/budgets", "/api/dashboard", "/api/inventory/ledger?pageSize=20", "/api/purchase-orders?pageSize=20", "/api/audit-logs?pageSize=20"
];

var clock = Stopwatch.StartNew();
var stop  = TimeSpan.FromSeconds(seconds);

await Task.WhenAll(
    Enumerable.Range(0, readers).Select(ReadLoop).Concat(Enumerable.Range(0, writers).Select(WriteLoop)));

var elapsed = clock.Elapsed.TotalSeconds;
var total   = stats.Values.Sum(b => b.Count);
Console.WriteLine($"{readers} người đọc, {writers} luồng xuất kho, {elapsed:0}s: {total} request ({total / elapsed:0}/s), {done.Count} phiếu xuất xong");
Console.WriteLine($"{"",-34}{"số lần",8}{"p50",8}{"p95",8}{"p99",8}{"max",8}  (ms)");
foreach (var (name, bag) in stats.OrderByDescending(s => P(s.Value, 95)))
{
    Console.WriteLine($"{name,-34}{bag.Count,8}{P(bag, 50),8:0}{P(bag, 95),8:0}{P(bag, 99),8:0}{bag.Max(),8:0}");
}

Console.WriteLine($"{"duyệt xong → kho thấy phiếu",-34}{lag.Count,8}{P(lag, 50),8:0}{P(lag, 95),8:0}{P(lag, 99),8:0}{lag.DefaultIfEmpty().Max(),8:0}");
foreach (var (name, count) in errors.OrderByDescending(e => e.Value).Take(12))
{
    Console.WriteLine($"  LỖI x{count}: {name}");
}

var failed = await Verify();
var worst  = stats.Values.Select(b => P(b, 95)).DefaultIfEmpty().Max();
var rate   = 100.0 * errors.Values.Sum() / Math.Max(1, total);
Console.WriteLine($"Tỉ lệ lỗi {rate:0.##}%, p95 chậm nhất {worst:0} ms, kiểm sổ {(failed ? "SAI" : "khớp")}");
return failed || rate > tolerate || (maxP95 > 0 && worst > maxP95) || (writers > 0 && done.IsEmpty) ? 1 : 0;

async Task ReadLoop(int n)
{
    for (var i = n; clock.Elapsed < stop; i++)
    {
        var path = reads[i % reads.Length];
        await Call("đọc " + path.Split('?')[0], "admin", HttpMethod.Get, path);
    }
}

async Task WriteLoop(int n)
{
    for (var i = n; clock.Elapsed < stop; i++)
    {
        var material = materials[i % materials.Length];
        var request  = await Call("tạo phiếu", "requester", HttpMethod.Post, "/api/issue-requests",
            new { warehouseId = 1, purpose = "Thử tải", lines = new[] { new { materialId = material, requestedQuantity = 1 } } });
        if (request is not { } r) { continue; }

        var id     = r.GetProperty("id").GetInt32();
        var number = r.GetProperty("requestNumber").GetString();

        if (await Call("gửi duyệt", "requester", HttpMethod.Post, $"/api/issue-requests/{id}/submit", new { }) is null
            || await Call("leader duyệt", "leader", HttpMethod.Post, $"/api/issue-requests/{id}/leader-approve", new { }) is null
            || await Call("gps duyệt", "gps", HttpMethod.Post, $"/api/issue-requests/{id}/gps-approve", new { }) is null)
        {
            continue;
        }

        var wait  = Stopwatch.StartNew();
        var board = default(JsonElement?);
        while (board is null && wait.Elapsed < TimeSpan.FromSeconds(20))
        {
            board = await Call("mở phiếu lấy hàng", "warehouse", HttpMethod.Get, $"/api/picking/{id}", allow404: true);
            if (board is null) { await Task.Delay(100); }
        }

        if (board is null) { Fail("kho không thấy phiếu sau 20 giây"); continue; }
        lag.Add(wait.Elapsed.TotalMilliseconds);

        var line = board.Value.GetProperty("lines")[0].GetProperty("issueRequestDetailId").GetInt32();
        if (await Call("nhận lấy hàng", "warehouse", HttpMethod.Post, "/api/picking/claim", new { requestNumber = number }) is null
            || await Call("nhập số lượng", "warehouse", HttpMethod.Post, $"/api/picking/{id}/lines/{line}/actual-quantity", new { quantity = 1 }) is null)
        {
            continue;
        }

        if (await Call("hoàn tất xuất", "warehouse", HttpMethod.Post, $"/api/picking/{id}/complete", new { closeShort = false }) is null)
        {
            unsure.Add((id, material));
            continue;
        }

        issued.AddOrUpdate(material, 1, (_, c) => c + 1);
        done.Add(id);
    }
}

// Tồn giảm đúng số đã xuất, sổ kho và sổ ngân sách khớp, mọi phiếu về trạng thái hoàn tất ở Requisition.
async Task<bool> Verify()
{
    var bad      = false;

    foreach (var (id, material) in unsure)
    {
        var board = await Call("mở phiếu lấy hàng", "warehouse", HttpMethod.Get, $"/api/picking/{id}");
        if (board?.GetProperty("fulfillmentStatus").GetString() == "Completed")
        {
            issued.AddOrUpdate(material, 1, (_, c) => c + 1);
            done.Add(id);
        }
    }

    Console.WriteLine($"{unsure.Count} lần hoàn tất bị mất câu trả lời; đã đối chiếu lại với kho");
    var deadline = Stopwatch.StartNew();
    var pending  = done.ToHashSet();

    while (pending.Count > 0 && deadline.Elapsed < TimeSpan.FromSeconds(60))
    {
        foreach (var id in pending.ToList())
        {
            if ((await Get($"/api/issue-requests/{id}")).GetProperty("fulfillmentStatus").GetString() == "Completed") { pending.Remove(id); }
        }

        if (pending.Count > 0) { await Task.Delay(300); }
    }

    Console.WriteLine($"Event chạy hết sau {deadline.Elapsed.TotalSeconds:0.0}s; {pending.Count} phiếu chưa đồng bộ");
    bad |= pending.Count > 0;

    var after = (await Get("/api/inventory/balances?pageSize=200")).GetProperty("items").EnumerateArray()
        .Where(b => b.GetProperty("warehouseId").GetInt32() == 1)
        .ToDictionary(b => b.GetProperty("materialId").GetInt32(), b => b.GetProperty("onHandQuantity").GetDecimal());
    foreach (var (material, before) in stock)
    {
        var expected = before - issued.GetValueOrDefault(material);
        if (after[material] != expected) { bad = true; Console.WriteLine($"  SAI TỒN vật tư {material}: {after[material]}, đúng ra {expected}"); }
    }

    foreach (var path in new[] { "/api/inventory/reconciliation", "/api/budgets/reconciliation" })
    {
        var wrong = (await Get(path)).EnumerateArray()
            .Count(r => r.TryGetProperty("isMatched", out var ok) && !ok.GetBoolean());
        if (wrong > 0) { bad = true; Console.WriteLine($"  LỆCH SỔ {path}: {wrong} dòng"); }
    }

    return bad;
}

async Task<JsonElement> Get(string path)
{
    using var request = new HttpRequestMessage(HttpMethod.Get, path);
    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens["admin"]);
    using var response = await http.SendAsync(request);
    response.EnsureSuccessStatusCode();
    return await response.Content.ReadFromJsonAsync<JsonElement>();
}

async Task<JsonElement?> Call(string name, string user, HttpMethod method, string path, object? body = null, bool allow404 = false)
{
    var start = Stopwatch.GetTimestamp();
    try
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens[user]);
        using var response = await http.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();
        stats.GetOrAdd(name, _ => []).Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);

        if (response.IsSuccessStatusCode) { return JsonSerializer.Deserialize<JsonElement>(json); }
        if (!(allow404 && response.StatusCode == HttpStatusCode.NotFound)) { Fail($"{name}: {(int)response.StatusCode} {Detail(json)}"); }
    }
    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
    {
        Fail($"{name}: {ex.GetType().Name}");
        await Task.Delay(100);
    }

    return null;
}

static string Detail(string json)
{
    try
    {
        var problem = JsonSerializer.Deserialize<JsonElement>(json);
        var text    = problem.GetProperty("code").GetString() + " " + problem.GetProperty("detail").GetString();
        return text[..Math.Min(text.Length, 140)].ReplaceLineEndings(" ");
    }
    catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
    {
        return "";
    }
}

void Fail(string what) => errors.AddOrUpdate(what, 1, (_, c) => c + 1);

static double P(IEnumerable<double> values, int percent)
{
    var sorted = values.Order().ToArray();
    return sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, sorted.Length * percent / 100)];
}

string Arg(string name, string fallback)
{
    var i = Array.IndexOf(args, "--" + name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
}

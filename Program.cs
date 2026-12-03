using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using KolayPOS.Data;

var port = args.FirstOrDefault(a => int.TryParse(a, out _)) ?? "5080";
var noBrowser = args.Contains("--no-browser");

var contentRoot = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"))
    ? AppContext.BaseDirectory
    : Directory.GetCurrentDirectory();

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = contentRoot
});
builder.WebHost.UseUrls($"http://*:{port}");

builder.Services.ConfigureHttpJsonOptions(opts =>
{
    opts.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
});

builder.Services.AddCors(opts =>
{
    opts.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

var dataDir = Path.Combine(AppContext.BaseDirectory, "Veri");
Directory.CreateDirectory(dataDir);
var dbPath = Path.Combine(dataDir, "kolaypos.db");

var db = new Database(dbPath);
var broadcaster = new LiveBroadcaster();

builder.Services.AddSingleton(db);
builder.Services.AddSingleton(broadcaster);

var app = builder.Build();
app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/favicon.ico", () => Results.NoContent());

// ---------------- ANLIK BİLDİRİM (SSE) ----------------
app.MapGet("/api/events", async (HttpContext ctx, LiveBroadcaster bus, CancellationToken ct) =>
{
    ctx.Response.Headers.ContentType = "text/event-stream; charset=utf-8";
    ctx.Response.Headers.CacheControl = "no-cache";
    ctx.Response.Headers.Connection = "keep-alive";

    var (id, reader) = bus.Subscribe();
    try
    {
        await ctx.Response.WriteAsync("data: {\"type\":\"connected\"}\n\n", ct);
        await ctx.Response.Body.FlushAsync(ct);

        await foreach (var payload in reader.ReadAllAsync(ct))
        {
            await ctx.Response.WriteAsync($"data: {payload}\n\n", ct);
            await ctx.Response.Body.FlushAsync(ct);
        }
    }
    catch (OperationCanceledException) { }
    finally
    {
        bus.Unsubscribe(id);
    }
});

// ---------------- AĞ & QR BİLGİSİ ----------------
app.MapGet("/api/network-info", () =>
{
    var urls = GetLanAddresses(port);
    return Results.Ok(new
    {
        port,
        primaryUrl = urls.FirstOrDefault() ?? $"http://localhost:{port}",
        urls
    });
});

// ---------------- BAŞLANGIÇ VERİSİ (TEK İSTEKTE HIZLI YÜKLEME) ----------------
app.MapGet("/api/bootstrap", (Database database) =>
{
    return Results.Ok(new
    {
        settings = database.GetSettings(),
        tables = database.GetTablesWithStatus(),
        menu = database.GetMenuItems(includeUnavailable: false),
        openOrders = database.GetOpenOrders(),
        kitchenOrders = database.GetKitchenOrders()
    });
});

// ---------------- MASALAR ----------------
app.MapGet("/api/tables", (Database database) => Results.Ok(database.GetTablesWithStatus()));

app.MapPost("/api/tables", async (TableNameRequest req, Database database, LiveBroadcaster bus) =>
{
    if (string.IsNullOrWhiteSpace(req.Name))
        return Results.BadRequest(new { error = "Masa adı boş olamaz." });

    try
    {
        var created = database.AddTable(req.Name);
        await bus.PublishAsync("tables_updated");
        return Results.Ok(created);
    }
    catch
    {
        return Results.BadRequest(new { error = "Bu isimde bir masa zaten var." });
    }
});

app.MapDelete("/api/tables/{id:long}", async (long id, Database database, LiveBroadcaster bus) =>
{
    if (!database.DeleteTable(id))
        return Results.BadRequest(new { error = "Açık siparişi olan veya bulunamayan masa silinemez." });

    await bus.PublishAsync("tables_updated");
    return Results.Ok(new { ok = true });
});

// ---------------- MENÜ ----------------
app.MapGet("/api/menu", (bool? all, Database database) => Results.Ok(database.GetMenuItems(all == true)));

app.MapPost("/api/menu", async (MenuItemDto item, Database database, LiveBroadcaster bus) =>
{
    if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Category))
        return Results.BadRequest(new { error = "Ürün adı ve kategori zorunludur." });

    var saved = database.UpsertMenuItem(item);
    await bus.PublishAsync("menu_updated");
    return Results.Ok(saved);
});

app.MapDelete("/api/menu/{id:long}", async (long id, Database database, LiveBroadcaster bus) =>
{
    database.DeleteMenuItem(id);
    await bus.PublishAsync("menu_updated");
    return Results.Ok(new { ok = true });
});

app.MapPost("/api/menu/{id:long}/availability", async (long id, AvailabilityRequest req, Database database, LiveBroadcaster bus) =>
{
    database.ToggleMenuItemAvailability(id, req.Available);
    await bus.PublishAsync("menu_updated");
    return Results.Ok(new { ok = true });
});

// ---------------- SİPARİŞ & ADİSYON ----------------
app.MapGet("/api/orders/open", (Database database) => Results.Ok(database.GetOpenOrders()));
app.MapGet("/api/orders/kitchen", (Database database) => Results.Ok(database.GetKitchenOrders()));
app.MapGet("/api/orders/{id:long}", (long id, Database database) =>
{
    var o = database.GetOrderById(id);
    return o == null ? Results.NotFound() : Results.Ok(o);
});

app.MapPost("/api/orders/send", async (SendOrderRequest req, Database database, LiveBroadcaster bus) =>
{
    if (!req.IsQuickSale && string.IsNullOrWhiteSpace(req.TableName))
        return Results.BadRequest(new { error = "Masa seçilmelidir." });

    if (req.Items == null || req.Items.Count == 0)
        return Results.BadRequest(new { error = "Siparişe en az 1 ürün ekleyin." });

    var order = database.SendOrder(req);
    await bus.PublishAsync("order_sent", new { orderId = order.Id, tableName = order.TableName });
    return Results.Ok(order);
});

app.MapPost("/api/orders/{id:long}/self-service", async (long id, SelfServiceToggleRequest req, Database database, LiveBroadcaster bus) =>
{
    var updated = database.ToggleSelfService(id, req);
    if (updated == null) return Results.NotFound();
    await bus.PublishAsync("order_updated", new { orderId = id });
    return Results.Ok(updated);
});

app.MapPost("/api/orders/{id:long}/items/{itemId:long}/adjust", async (long id, long itemId, AdjustItemRequest req, Database database, LiveBroadcaster bus) =>
{
    var updated = database.AdjustOrderItem(id, itemId, req.Delta);
    if (updated == null) return Results.NotFound();
    await bus.PublishAsync("order_updated", new { orderId = id });
    return Results.Ok(updated);
});

app.MapPost("/api/orders/{id:long}/kitchen-status", async (long id, KitchenStatusRequest req, Database database, LiveBroadcaster bus) =>
{
    var updated = database.UpdateKitchenStatus(id, req.Status, req.Station);
    if (updated == null) return Results.NotFound();
    await bus.PublishAsync("kitchen_status", new { orderId = id, tableName = updated.TableName, status = req.Status });
    return Results.Ok(updated);
});

app.MapPost("/api/orders/{id:long}/pay", async (long id, PayOrderRequest req, Database database, LiveBroadcaster bus) =>
{
    var updated = database.PayOrder(id, req);
    if (updated == null) return Results.NotFound();
    await bus.PublishAsync("order_paid", new { orderId = id, tableName = updated.TableName });
    return Results.Ok(updated);
});

app.MapPost("/api/orders/{id:long}/cancel", async (long id, Database database, LiveBroadcaster bus) =>
{
    var updated = database.CancelOrder(id);
    if (updated == null) return Results.NotFound();
    await bus.PublishAsync("order_cancelled", new { orderId = id });
    return Results.Ok(updated);
});

app.MapPost("/api/orders/{id:long}/move", async (long id, MoveTableRequest req, Database database, LiveBroadcaster bus) =>
{
    if (string.IsNullOrWhiteSpace(req.TargetTable))
        return Results.BadRequest(new { error = "Hedef masa seçilmelidir." });

    var updated = database.MoveOrderToTable(id, req.TargetTable);
    if (updated == null)
        return Results.BadRequest(new { error = "Hedef masa dolu veya taşınamadı." });

    await bus.PublishAsync("order_updated", new { orderId = id, tableName = updated.TableName });
    return Results.Ok(updated);
});

app.MapPost("/api/tables/{tableName}/waiter-call", async (string tableName, WaiterCallRequest req, Database database, LiveBroadcaster bus) =>
{
    var updated = database.CallWaiter(Uri.UnescapeDataString(tableName), req.Active);
    await bus.PublishAsync("waiter_call", new { tableName = Uri.UnescapeDataString(tableName), active = req.Active });
    return Results.Ok(new { ok = true, order = updated });
});

// ---------------- AYARLAR & GÜNLÜK ÖZET ----------------
app.MapGet("/api/settings", (Database database) => Results.Ok(database.GetSettings()));

app.MapPost("/api/settings", async (Dictionary<string, string> updates, Database database, LiveBroadcaster bus) =>
{
    database.SaveSettings(updates);
    await bus.PublishAsync("settings_updated");
    return Results.Ok(database.GetSettings());
});

app.MapGet("/api/summary", (Database database) => Results.Ok(database.GetDailySummary()));

// ---------------- BAŞLATMA & LAN BİLGİSİ ----------------
var lanUrls = GetLanAddresses(port);
var mainUrl = $"http://localhost:{port}";

app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.ForegroundColor = ConsoleColor.Green;
    Console.WriteLine("=======================================================");
    Console.WriteLine("  KolayPOS Baslatildi - Telefon, Tablet & PC Hazir!");
    Console.WriteLine("=======================================================");
    Console.ResetColor();
    Console.WriteLine($"  Bilgisayar Tarayicisi : {mainUrl}");
    foreach (var u in lanUrls)
    {
        Console.WriteLine($"  Telefon / Tablet Wi-Fi: {u}");
    }
    Console.WriteLine($"  Veritabani (SQLite)   : {dbPath}");
    Console.WriteLine("  Kapatmak icin bu pencereyi kapatabilirsiniz.");
    Console.WriteLine("=======================================================");

    if (!noBrowser)
    {
        try
        {
            Process.Start(new ProcessStartInfo(mainUrl) { UseShellExecute = true });
        }
        catch { }
    }
});

app.Run();

static List<string> GetLanAddresses(string port)
{
    var candidates = new List<(int Priority, string Url)>();
    var blockedKeywords = new[]
    {
        "virtual", "vmware", "hyper-v", "vethernet", "vbox", "wsl",
        "tailscale", "zerotier", "tap", "tun", "bluetooth", "npcap", "docker"
    };

    try
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            var combined = (ni.Name + " " + ni.Description).ToLowerInvariant();
            if (blockedKeywords.Any(k => combined.Contains(k))) continue;

            foreach (var addr in ni.GetIPProperties().UnicastAddresses)
            {
                if (addr.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(addr.Address))
                    continue;

                var ip = addr.Address.ToString();
                if (ip.StartsWith("169.254.")) continue; // APIPA link-local

                int priority = ip.StartsWith("192.168.") ? 0 : (ip.StartsWith("10.") ? 1 : 2);
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) priority -= 1;

                candidates.Add((priority, $"http://{ip}:{port}"));
            }
        }
    }
    catch { }

    var list = candidates.OrderBy(c => c.Priority).Select(c => c.Url).Distinct().ToList();
    if (list.Count == 0)
        list.Add($"http://localhost:{port}");

    return list;
}

public record TableNameRequest(string Name);
public record AdjustItemRequest(decimal Delta);
public record KitchenStatusRequest(string Status, string? Station);
public record WaiterCallRequest(bool Active);
public record MoveTableRequest(string TargetTable);
public record AvailabilityRequest(bool Available);

public class LiveBroadcaster
{
    private readonly ConcurrentDictionary<Guid, Channel<string>> _clients = new();

    public (Guid Id, ChannelReader<string> Reader) Subscribe()
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(32)
        {
            FullMode = BoundedChannelFullMode.DropOldest
        });
        _clients[id] = channel;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_clients.TryRemove(id, out var ch))
        {
            ch.Writer.TryComplete();
        }
    }

    public Task PublishAsync(string type, object? data = null)
    {
        var json = JsonSerializer.Serialize(new { type, data, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        foreach (var kv in _clients)
        {
            kv.Value.Writer.TryWrite(json);
        }
        return Task.CompletedTask;
    }
}

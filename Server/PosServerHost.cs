using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using KolayPOS.Data;
using MySqlConnector;

namespace KolayPOS.Server;

public enum ServerRunState
{
    Stopped,
    Starting,
    Running,
    Stopping,
    Error
}

public class ServerConfigUpdateRequest
{
    public int HttpPort { get; set; }
    public int DbPort { get; set; }
    public string? DbPassword { get; set; }
    public bool ClearDbPassword { get; set; }
    public bool AllowRemoteDb { get; set; }
    public string BufferPoolSize { get; set; } = "128M";
    public bool? OpenBrowserOnStart { get; set; }
    public bool? AutoStartServer { get; set; }
    public bool? MinimizeToTrayOnClose { get; set; }
}

public class ServerStatusDto
{
    public string State { get; set; } = "Stopped";
    public string? LastError { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public int HttpPort { get; set; }
    public int DbPort { get; set; }
    public string DbHost { get; set; } = "127.0.0.1";
    public string DbUser { get; set; } = "root";
    public bool HasDbPassword { get; set; }
    public bool AllowRemoteDb { get; set; }
    public string BufferPoolSize { get; set; } = "128M";
    public string StorageEngine { get; set; } = "InnoDB";
    public int FlushLogAtTrxCommit { get; set; } = 1;
    public bool OpenBrowserOnStart { get; set; }
    public bool AutoStartServer { get; set; }
    public bool MinimizeToTrayOnClose { get; set; }
    public string PrimaryUrl { get; set; } = "";
    public List<string> Urls { get; set; } = new();
    public string MariaDataDir { get; set; } = "";
    public string BackupsDir { get; set; } = "";
    public int BackupsCount { get; set; }
    public List<string> Logs { get; set; } = new();
}

public sealed class PosServerHost : IAsyncDisposable
{
    private readonly string _contentRoot;
    private readonly string _dataDir;
    private readonly string _mariaBaseDir;
    private readonly string _mariaDataDir;
    private readonly string _backupsDir;
    private readonly string _receiptsDir;
    private readonly ReceiptPrinter _receiptPrinter;
    private readonly ServerConfigStore _configStore;
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly object _logLock = new();
    private readonly LinkedList<string> _logs = new();

    private MariaDbManager? _mariaDb;
    private WebApplication? _webApp;
    private Database? _database;
    private int? _cliHttpPortOverride;
    private int? _cliDbPortOverride;

    public ServerRunState State { get; private set; } = ServerRunState.Stopped;
    public string? LastError { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public ServerConfig Config { get; private set; }
    public List<string> LanUrls { get; private set; } = new();
    public string PrimaryUrl { get; private set; } = "http://localhost:5080";

    public string ContentRoot => _contentRoot;
    public string DataDir => _dataDir;
    public string MariaDataDir => _mariaDataDir;
    public string BackupsDir => _backupsDir;

    public event Action? StateChanged;
    public event Action<string>? LogAdded;

    public PosServerHost(string[] args)
    {
        _contentRoot = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "wwwroot"))
            ? AppContext.BaseDirectory
            : Directory.GetCurrentDirectory();

        _dataDir = Path.Combine(_contentRoot, "Veri");
        Directory.CreateDirectory(_dataDir);

        _mariaBaseDir = Directory.Exists(Path.Combine(AppContext.BaseDirectory, "MariaDB"))
            ? Path.Combine(AppContext.BaseDirectory, "MariaDB")
            : Path.Combine(_contentRoot, "MariaDB");

        _mariaDataDir = Path.Combine(_dataDir, "mariadb");
        _backupsDir = Path.Combine(_dataDir, "Yedekler");
        _receiptsDir = Path.Combine(_dataDir, "Fisler");
        _receiptPrinter = new ReceiptPrinter(_receiptsDir, AddLog);

        _configStore = new ServerConfigStore(_dataDir);
        Config = _configStore.Load();

        // Allow optional CLI/env overrides without clobbering stored config unless modified via panel
        if (int.TryParse(args.FirstOrDefault(a => int.TryParse(a, out _)), out var cliPort) && cliPort is >= 80 and <= 65535)
            _cliHttpPortOverride = cliPort;

        var dbPortArg = args.FirstOrDefault(a => a.StartsWith("--db-port=", StringComparison.OrdinalIgnoreCase));
        if (dbPortArg != null && int.TryParse(dbPortArg["--db-port=".Length..], out var cliDbPort) && cliDbPort is >= 1024 and <= 65535)
            _cliDbPortOverride = cliDbPort;
        else if (int.TryParse(Environment.GetEnvironmentVariable("KOLAYPOS_DB_PORT"), out var envDbPort) && envDbPort is >= 1024 and <= 65535)
            _cliDbPortOverride = envDbPort;

        Config = LoadEffectiveConfig();
        RefreshNetworkUrls();
    }

    private ServerConfig LoadEffectiveConfig()
    {
        var cfg = _configStore.Load();
        if (_cliHttpPortOverride.HasValue) cfg.HttpPort = _cliHttpPortOverride.Value;
        if (_cliDbPortOverride.HasValue) cfg.DbPort = _cliDbPortOverride.Value;
        if (cfg.HttpPort == cfg.DbPort)
            cfg.DbPort = cfg.HttpPort == 3307 ? 3308 : 3307;
        return cfg;
    }

    public IReadOnlyList<string> GetLogs()
    {
        lock (_logLock)
            return _logs.ToList();
    }

    public void AddLog(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (_logLock)
        {
            _logs.AddLast(line);
            while (_logs.Count > 250)
                _logs.RemoveFirst();
        }
        LogAdded?.Invoke(line);
    }

    private void SetState(ServerRunState state, string? error = null)
    {
        State = state;
        LastError = error;
        StateChanged?.Invoke();
    }

    public void RefreshNetworkUrls()
    {
        LanUrls = GetLanAddresses(Config.HttpPort);
        PrimaryUrl = LanUrls.FirstOrDefault() ?? $"http://localhost:{Config.HttpPort}";
    }

    public async Task StartAsync(bool allowOpenBrowser = false)
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            if (State == ServerRunState.Running)
                return;

            SetState(ServerRunState.Starting);
            Config = LoadEffectiveConfig();
            RefreshNetworkUrls();

            AddLog($"KolayPOS baslatiliyor (HTTP:{Config.HttpPort}, MariaDB:{Config.DbPort})...");

            var maria = new MariaDbManager(
                _mariaBaseDir,
                _mariaDataDir,
                Config.DbPort,
                Config.DbPassword,
                Config.AllowRemoteDb,
                Config.PendingOldDbPassword,
                Config.BufferPoolSize,
                AddLog);

            await Task.Run(() => maria.EnsureStarted());
            _mariaDb = maria;

            if (Config.PendingOldDbPassword != null)
            {
                Config.PendingOldDbPassword = null;
                _configStore.Save(Config);
            }

            var db = new Database(maria.ServerConnectionString, maria.DatabaseConnectionString);
            _database = db;

            var webApp = BuildWebApp(db, maria);
            await webApp.StartAsync();
            _webApp = webApp;

            StartedAt = DateTimeOffset.Now;
            SetState(ServerRunState.Running);
            AddLog($"Web sunucusu aktif: http://localhost:{Config.HttpPort} | LAN: {PrimaryUrl}");

            if (allowOpenBrowser && Config.OpenBrowserOnStart)
            {
                OpenInBrowser();
            }
        }
        catch (Exception ex)
        {
            AddLog($"HATA: {ex.Message}");
            await CleanupFailedStartAsync();
            SetState(ServerRunState.Error, ex.Message);
            throw;
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task StopAsync()
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            await StopInternalAsync();
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    public async Task RestartAsync(bool allowOpenBrowser = false)
    {
        await _lifecycleLock.WaitAsync();
        try
        {
            AddLog("Sunucu yeniden baslatiliyor...");
            await StopInternalAsync();
        }
        finally
        {
            _lifecycleLock.Release();
        }

        await StartAsync(allowOpenBrowser);
    }

    private async Task StopInternalAsync()
    {
        if (State == ServerRunState.Stopped && _webApp == null && _mariaDb == null)
            return;

        SetState(ServerRunState.Stopping);
        AddLog("Sunucu durduruluyor...");

        if (_webApp != null)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _webApp.StopAsync(cts.Token);
            }
            catch { }

            try
            {
                await _webApp.DisposeAsync();
            }
            catch { }

            _webApp = null;
        }

        _database = null;

        if (_mariaDb != null)
        {
            try
            {
                await Task.Run(() => _mariaDb.Dispose());
            }
            catch { }
            _mariaDb = null;
        }

        StartedAt = null;
        SetState(ServerRunState.Stopped);
        AddLog("Sunucu durduruldu.");
    }

    private async Task CleanupFailedStartAsync()
    {
        if (_webApp != null)
        {
            try { await _webApp.DisposeAsync(); } catch { }
            _webApp = null;
        }
        _database = null;
        if (_mariaDb != null)
        {
            try { _mariaDb.Dispose(); } catch { }
            _mariaDb = null;
        }
        StartedAt = null;
    }

    public async Task<(bool Restarting, ServerStatusDto Status)> ApplyConfigAsync(
        ServerConfigUpdateRequest req,
        bool fromWebRequest)
    {
        if (req.HttpPort is < 80 or > 65535)
            throw new ArgumentException("Web (HTTP) portu 80 ile 65535 arasinda olmalidir.");
        if (req.DbPort is < 1024 or > 65535)
            throw new ArgumentException("MariaDB portu 1024 ile 65535 arasinda olmalidir.");
        if (req.HttpPort == req.DbPort)
            throw new ArgumentException("Web portu ile MariaDB portu ayni olamaz.");

        bool needRestart = false;

        await _lifecycleLock.WaitAsync();
        try
        {
            var prev = Config.Clone();
            var next = Config.Clone();

            next.HttpPort = req.HttpPort;
            next.DbPort = req.DbPort;
            next.AllowRemoteDb = req.AllowRemoteDb;
            if (!string.IsNullOrWhiteSpace(req.BufferPoolSize))
            {
                var normPool = req.BufferPoolSize.Trim().ToUpperInvariant();
                if (normPool is "128M" or "256M" or "512M")
                    next.BufferPoolSize = normPool;
            }

            if (req.OpenBrowserOnStart.HasValue)
                next.OpenBrowserOnStart = req.OpenBrowserOnStart.Value;
            if (req.AutoStartServer.HasValue)
                next.AutoStartServer = req.AutoStartServer.Value;
            if (req.MinimizeToTrayOnClose.HasValue)
                next.MinimizeToTrayOnClose = req.MinimizeToTrayOnClose.Value;

            string newPassword;
            if (req.ClearDbPassword)
            {
                newPassword = "";
            }
            else if (fromWebRequest)
            {
                // Empty string in Web UI means keep existing unless ClearDbPassword is checked
                newPassword = string.IsNullOrEmpty(req.DbPassword) ? prev.DbPassword : req.DbPassword;
            }
            else
            {
                newPassword = req.DbPassword ?? "";
            }

            bool passwordChanged = newPassword != prev.DbPassword;
            bool portOrBindChanged = next.HttpPort != prev.HttpPort ||
                                     next.DbPort != prev.DbPort ||
                                     next.AllowRemoteDb != prev.AllowRemoteDb ||
                                     next.BufferPoolSize != prev.BufferPoolSize;

            next.DbPassword = newPassword;

            if (State == ServerRunState.Running && _mariaDb != null)
            {
                if (passwordChanged || next.AllowRemoteDb != prev.AllowRemoteDb)
                {
                    _mariaDb.ApplyAuthAndGrants(newPassword, next.AllowRemoteDb);
                }

                needRestart = portOrBindChanged || passwordChanged;
                next.PendingOldDbPassword = null;
            }
            else
            {
                if (passwordChanged && next.PendingOldDbPassword == null)
                    next.PendingOldDbPassword = prev.DbPassword;
            }

            _cliHttpPortOverride = null;
            _cliDbPortOverride = null;
            _configStore.Save(next);
            Config = next;
            RefreshNetworkUrls();
            AddLog($"Sunucu ayarlari kaydedildi (HTTP:{next.HttpPort}, DB:{next.DbPort}, Dis Ag:{(next.AllowRemoteDb ? "Acik" : "Kapali")}).");
            StateChanged?.Invoke();
        }
        finally
        {
            _lifecycleLock.Release();
        }

        if (needRestart)
        {
            if (fromWebRequest)
            {
                // Let the HTTP response flush before stopping Kestrel.
                _ = Task.Run(async () =>
                {
                    await Task.Delay(350);
                    try { await RestartAsync(allowOpenBrowser: false); } catch { }
                });
            }
            else
            {
                await RestartAsync(allowOpenBrowser: false);
            }
        }

        return (needRestart, GetStatusSnapshot());
    }

    public async Task<string> CreateBackupAsync()
    {
        if (_mariaDb == null || State != ServerRunState.Running)
            throw new InvalidOperationException("Yedek almak icin sunucunun calisiyor olmasi gerekir.");

        return await _mariaDb.CreateBackupAsync(_backupsDir);
    }

    public void OpenInBrowser()
    {
        try
        {
            Process.Start(new ProcessStartInfo($"http://localhost:{Config.HttpPort}") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AddLog($"Tarayici acilamadi: {ex.Message}");
        }
    }

    public ServerStatusDto GetStatusSnapshot()
    {
        int backupsCount = 0;
        try
        {
            if (Directory.Exists(_backupsDir))
                backupsCount = Directory.GetFiles(_backupsDir, "*.sql").Length;
        }
        catch { }

        return new ServerStatusDto
        {
            State = State.ToString(),
            LastError = LastError,
            StartedAt = StartedAt,
            HttpPort = Config.HttpPort,
            DbPort = Config.DbPort,
            DbHost = Config.AllowRemoteDb ? "0.0.0.0" : "127.0.0.1",
            DbUser = "root",
            HasDbPassword = !string.IsNullOrEmpty(Config.DbPassword),
            AllowRemoteDb = Config.AllowRemoteDb,
            BufferPoolSize = Config.BufferPoolSize,
            StorageEngine = "InnoDB",
            FlushLogAtTrxCommit = 1,
            OpenBrowserOnStart = Config.OpenBrowserOnStart,
            AutoStartServer = Config.AutoStartServer,
            MinimizeToTrayOnClose = Config.MinimizeToTrayOnClose,
            PrimaryUrl = PrimaryUrl,
            Urls = LanUrls.ToList(),
            MariaDataDir = _mariaDataDir,
            BackupsDir = _backupsDir,
            BackupsCount = backupsCount,
            Logs = GetLogs().TakeLast(80).ToList()
        };
    }

    private WebApplication BuildWebApp(Database db, MariaDbManager maria)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = _contentRoot
        });
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls($"http://*:{Config.HttpPort}");

        builder.Services.ConfigureHttpJsonOptions(opts =>
        {
            opts.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        });

        builder.Services.AddCors(opts =>
        {
            opts.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
        });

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
            RefreshNetworkUrls();
            return Results.Ok(new
            {
                port = Config.HttpPort.ToString(),
                primaryUrl = PrimaryUrl,
                urls = LanUrls
            });
        });

        // ---------------- BAŞLANGIÇ VERİSİ ----------------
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
            catch (MySqlException ex) when (ex.Number == 1062)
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
            var settings = database.GetSettings();
            if (order.Items.Count > 0 && IsWindowsAutoPrintMode(settings) && settings.GetValueOrDefault("auto_print_on_send", "1") == "1")
            {
                var sentBatch = order.Items.Max(i => i.BatchNo);
                var printRes = _receiptPrinter.PrintKitchenTicket(order, sentBatch, settings);
                order.PrintStatus = printRes.Message;
            }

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

            var settings = database.GetSettings();
            if (IsWindowsAutoPrintMode(settings) && settings.GetValueOrDefault("auto_print_on_pay", "1") == "1")
            {
                var printRes = _receiptPrinter.PrintCustomerReceipt(updated, settings);
                updated.PrintStatus = printRes.Message;
            }

            await bus.PublishAsync("order_paid", new { orderId = id, tableName = updated.TableName });
            return Results.Ok(updated);
        });

        app.MapPost("/api/orders/{id:long}/print", (long id, string? type, Database database) =>
        {
            var order = database.GetOrderById(id);
            if (order == null) return Results.NotFound();

            var settings = database.GetSettings();
            PrintExecutionResult res;
            if (string.Equals(type, "kitchen", StringComparison.OrdinalIgnoreCase) && order.Items.Count > 0)
            {
                var latestBatch = order.Items.Max(i => i.BatchNo);
                res = _receiptPrinter.PrintKitchenTicket(order, latestBatch, settings);
            }
            else
            {
                res = _receiptPrinter.PrintCustomerReceipt(order, settings);
            }

            return Results.Ok(new { ok = res.Printed, message = res.Message, outputFilePath = res.OutputFilePath });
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
            var decoded = Uri.UnescapeDataString(tableName);
            var updated = database.CallWaiter(decoded, req.Active);
            await bus.PublishAsync("waiter_call", new { tableName = decoded, active = req.Active });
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

        // ---------------- YAZICI & OTOMATİK FİŞ ----------------
        app.MapGet("/api/printers", () =>
        {
            var (defPrinter, printers) = ReceiptPrinter.GetInstalledPrinters();
            return Results.Ok(new { defaultPrinter = defPrinter, printers });
        });

        app.MapPost("/api/printers/test", (HttpContext ctx, TestPrintRequest? req, Database database) =>
        {
            if (!IsAdminAuthorized(ctx, database))
                return Results.Json(new { error = "Yönetici PIN kodu gerekli." }, statusCode: 401);

            var settings = new Dictionary<string, string>(database.GetSettings());
            if (req != null)
            {
                if (req.PrinterName != null) settings["printer_name"] = req.PrinterName;
                if (!string.IsNullOrWhiteSpace(req.PaperWidth)) settings["printer_paper_width"] = req.PaperWidth;
            }

            var res = _receiptPrinter.PrintTestReceipt(settings);
            return Results.Ok(new { ok = res.Printed, message = res.Message, outputFilePath = res.OutputFilePath });
        });

        // ---------------- SERVER PANEL API ----------------
        app.MapGet("/api/server/status", (HttpContext ctx, Database database) =>
        {
            if (!IsAdminAuthorized(ctx, database))
                return Results.Json(new { error = "Yönetici PIN kodu gerekli." }, statusCode: 401);
            return Results.Ok(GetStatusSnapshot());
        });

        app.MapGet("/api/server/logs", (HttpContext ctx, Database database) =>
        {
            if (!IsAdminAuthorized(ctx, database))
                return Results.Json(new { error = "Yönetici PIN kodu gerekli." }, statusCode: 401);
            return Results.Ok(new { logs = GetLogs().TakeLast(120).ToList() });
        });

        app.MapPost("/api/server/config", async (HttpContext ctx, ServerConfigUpdateRequest req, Database database) =>
        {
            if (!IsAdminAuthorized(ctx, database))
                return Results.Json(new { error = "Yönetici PIN kodu gerekli." }, statusCode: 401);

            try
            {
                var (restarting, status) = await ApplyConfigAsync(req, fromWebRequest: true);
                return Results.Ok(new { ok = true, restarting, status });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        app.MapPost("/api/server/restart", (HttpContext ctx, Database database) =>
        {
            if (!IsAdminAuthorized(ctx, database))
                return Results.Json(new { error = "Yönetici PIN kodu gerekli." }, statusCode: 401);

            _ = Task.Run(async () =>
            {
                await Task.Delay(350);
                try { await RestartAsync(allowOpenBrowser: false); } catch { }
            });
            return Results.Ok(new { ok = true, restarting = true });
        });

        app.MapGet("/api/server/backup", async (HttpContext ctx, Database database) =>
        {
            if (!IsAdminAuthorized(ctx, database))
                return Results.Json(new { error = "Yönetici PIN kodu gerekli." }, statusCode: 401);

            var path = await CreateBackupAsync();
            var bytes = await File.ReadAllBytesAsync(path);
            return Results.File(bytes, "application/sql", Path.GetFileName(path));
        });

        return app;
    }

    private static bool IsWindowsAutoPrintMode(Dictionary<string, string> settings)
    {
        var mode = settings.GetValueOrDefault("auto_print_mode", "windows").Trim().ToLowerInvariant();
        return mode is "windows" or "both";
    }

    private static bool IsAdminAuthorized(HttpContext ctx, Database database)
    {
        var settings = database.GetSettings();
        var pin = settings.GetValueOrDefault("admin_pin", "").Trim();
        if (string.IsNullOrEmpty(pin)) return true;

        var provided = ctx.Request.Headers["X-Admin-Pin"].FirstOrDefault()?.Trim();
        return string.Equals(provided, pin, StringComparison.Ordinal);
    }

    public static List<string> GetLanAddresses(int port)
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
                    if (ip.StartsWith("169.254.")) continue;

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

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
        _lifecycleLock.Dispose();
    }
}

public record TableNameRequest(string Name);
public record AdjustItemRequest(decimal Delta);
public record KitchenStatusRequest(string Status, string? Station);
public record WaiterCallRequest(bool Active);
public record MoveTableRequest(string TargetTable);
public record AvailabilityRequest(bool Available);
public record TestPrintRequest(string? PrinterName, string? PaperWidth);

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

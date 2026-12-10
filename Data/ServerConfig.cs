using System.Text.Json;

namespace KolayPOS.Data;

public class ServerConfig
{
    public int HttpPort { get; set; } = 5080;
    public int DbPort { get; set; } = 3307;
    public string DbPassword { get; set; } = "";
    public string? PendingOldDbPassword { get; set; }
    public bool AllowRemoteDb { get; set; } = false;
    public string BufferPoolSize { get; set; } = "128M";
    public bool AutoStartServer { get; set; } = true;
    public bool OpenBrowserOnStart { get; set; } = true;
    public bool MinimizeToTrayOnClose { get; set; } = true;

    public ServerConfig Clone() => new()
    {
        HttpPort = HttpPort,
        DbPort = DbPort,
        DbPassword = DbPassword,
        PendingOldDbPassword = PendingOldDbPassword,
        AllowRemoteDb = AllowRemoteDb,
        BufferPoolSize = BufferPoolSize,
        AutoStartServer = AutoStartServer,
        OpenBrowserOnStart = OpenBrowserOnStart,
        MinimizeToTrayOnClose = MinimizeToTrayOnClose
    };
}

public class ServerConfigStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _configPath;
    private readonly object _gate = new();

    public string ConfigPath => _configPath;

    public ServerConfigStore(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        _configPath = Path.Combine(dataDir, "server-config.json");
    }

    public ServerConfig Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_configPath))
            {
                var def = new ServerConfig();
                SaveInternal(def);
                return def;
            }

            try
            {
                var json = File.ReadAllText(_configPath);
                var cfg = JsonSerializer.Deserialize<ServerConfig>(json, JsonOpts) ?? new ServerConfig();
                Normalize(cfg);
                return cfg;
            }
            catch
            {
                var def = new ServerConfig();
                SaveInternal(def);
                return def;
            }
        }
    }

    public void Save(ServerConfig config)
    {
        lock (_gate)
        {
            Normalize(config);
            SaveInternal(config);
        }
    }

    private void SaveInternal(ServerConfig config)
    {
        var json = JsonSerializer.Serialize(config, JsonOpts);
        var tmp = _configPath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, _configPath, overwrite: true);
    }

    private static void Normalize(ServerConfig cfg)
    {
        if (cfg.HttpPort is < 80 or > 65535) cfg.HttpPort = 5080;
        if (cfg.DbPort is < 1024 or > 65535) cfg.DbPort = 3307;
        if (cfg.HttpPort == cfg.DbPort)
        {
            cfg.DbPort = cfg.HttpPort == 3307 ? 3308 : 3307;
        }
        cfg.DbPassword ??= "";
        cfg.BufferPoolSize = cfg.BufferPoolSize?.Trim().ToUpperInvariant() switch
        {
            "128M" => "128M",
            "256M" => "256M",
            "512M" => "512M",
            _ => "128M"
        };
    }
}

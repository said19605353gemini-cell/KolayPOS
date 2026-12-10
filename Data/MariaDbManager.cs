using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using MySqlConnector;

namespace KolayPOS.Data;

/// <summary>
/// Manages the lifecycle of the bundled portable MariaDB server instance.
/// Initializes the data directory on first run, starts mariadbd.exe without installing
/// a Windows Service, synchronizes root password / LAN bind settings, supports SQL backups,
/// and performs a clean shutdown when KolayPOS stops or exits.
/// </summary>
public sealed class MariaDbManager : IDisposable
{
    private readonly string _mariaBaseDir;
    private readonly string _mariaDataDir;
    private readonly int _port;
    private readonly Action<string>? _log;

    private string _activePassword;
    private readonly string _targetPassword;
    private bool _allowRemote;
    private readonly string _bufferPoolSize;
    private Process? _process;
    private IntPtr _jobHandle = IntPtr.Zero;
    private bool _startedByUs;
    private int _disposed;

    public int Port => _port;
    public string DataDir => _mariaDataDir;
    public string BaseDir => _mariaBaseDir;
    public string ActivePassword => _activePassword;
    public bool AllowRemote => _allowRemote;
    public string BufferPoolSize => _bufferPoolSize;

    public string ServerConnectionString => BuildConnectionString(database: null, password: _activePassword, pooling: false);
    public string DatabaseConnectionString => BuildConnectionString(database: "kolaypos", password: _activePassword, pooling: true);

    public MariaDbManager(
        string mariaBaseDir,
        string mariaDataDir,
        int port = 3307,
        string targetPassword = "",
        bool allowRemote = false,
        string? previousPassword = null,
        string bufferPoolSize = "128M",
        Action<string>? onLog = null)
    {
        _mariaBaseDir = Path.GetFullPath(mariaBaseDir);
        _mariaDataDir = Path.GetFullPath(mariaDataDir);
        _port = port;
        _targetPassword = targetPassword ?? "";
        _activePassword = previousPassword ?? _targetPassword;
        _allowRemote = allowRemote;
        _bufferPoolSize = bufferPoolSize is "128M" or "256M" or "512M" ? bufferPoolSize : "128M";
        _log = onLog;
    }

    private string BuildConnectionString(string? database, string password, bool pooling)
    {
        var builder = new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1",
            Port = (uint)_port,
            UserID = "root",
            Password = password,
            CharacterSet = "utf8mb4",
            ConnectionTimeout = 5,
            Pooling = pooling
        };
        if (!string.IsNullOrEmpty(database))
            builder.Database = database;
        return builder.ConnectionString;
    }

    public void EnsureStarted()
    {
        var mariadbdExe = Path.Combine(_mariaBaseDir, "bin", "mariadbd.exe");
        var installDbExe = Path.Combine(_mariaBaseDir, "bin", "mariadb-install-db.exe");

        if (!File.Exists(mariadbdExe) || !File.Exists(installDbExe))
        {
            throw new FileNotFoundException(
                $"Portable MariaDB dosyalari bulunamadi: '{_mariaBaseDir}\\bin\\mariadbd.exe'.");
        }

        if (IsTcpPortListening("127.0.0.1", _port))
        {
            if (IsExistingInstanceOurs(out var matchedPassword))
            {
                _startedByUs = false;
                _activePassword = matchedPassword;
                _log?.Invoke($"Mevcut MariaDB oturumu algilandi (127.0.0.1:{_port}).");
                ApplyAuthAndGrants(_targetPassword, _allowRemote);
                return;
            }

            throw new InvalidOperationException(
                $"MariaDB icin secilen {_port} portu baska bir program (veya yanlis sifre/veri dizini) tarafindan kullaniliyor.");
        }

        bool freshlyInitialized = InitializeDataDirIfNeeded(installDbExe);
        StartServerProcess(mariadbdExe);
        _activePassword = WaitUntilReady(freshlyInitialized ? "" : _activePassword);
        ApplyAuthAndGrants(_targetPassword, _allowRemote);
    }

    private bool IsExistingInstanceOurs(out string matchedPassword)
    {
        matchedPassword = _activePassword;
        var candidates = new[] { _activePassword, _targetPassword, "" }.Distinct().ToList();

        foreach (var pw in candidates.Distinct())
        {
            try
            {
                using var conn = new MySqlConnection(BuildConnectionString(null, pw, pooling: false));
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT @@datadir;";
                var runningDir = cmd.ExecuteScalar()?.ToString();
                if (string.IsNullOrWhiteSpace(runningDir)) continue;

                var normalizedRunning = Path.GetFullPath(runningDir).TrimEnd('\\', '/');
                var normalizedOurs = _mariaDataDir.TrimEnd('\\', '/');
                if (string.Equals(normalizedRunning, normalizedOurs, StringComparison.OrdinalIgnoreCase))
                {
                    matchedPassword = pw;
                    return true;
                }
            }
            catch
            {
                // Try next candidate password
            }
        }
        return false;
    }

    private bool InitializeDataDirIfNeeded(string installDbExe)
    {
        var mysqlSystemDir = Path.Combine(_mariaDataDir, "mysql");
        if (Directory.Exists(mysqlSystemDir))
            return false;

        if (Directory.Exists(_mariaDataDir))
        {
            foreach (var entry in Directory.GetFileSystemEntries(_mariaDataDir))
            {
                if (Directory.Exists(entry))
                    Directory.Delete(entry, recursive: true);
                else
                    File.Delete(entry);
            }
        }
        else
        {
            Directory.CreateDirectory(_mariaDataDir);
        }

        _log?.Invoke($"MariaDB ilk kurulum yapiliyor: {_mariaDataDir}");

        var psi = new ProcessStartInfo
        {
            FileName = installDbExe,
            Arguments = $"--datadir=\"{_mariaDataDir}\" --port={_port} --silent",
            WorkingDirectory = Path.Combine(_mariaBaseDir, "bin"),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("mariadb-install-db.exe baslatilamadi.");

        var stdout = proc.StandardOutput.ReadToEnd();
        var stderr = proc.StandardError.ReadToEnd();
        proc.WaitForExit();

        if (proc.ExitCode != 0 || !Directory.Exists(mysqlSystemDir))
        {
            throw new InvalidOperationException(
                $"MariaDB veri dizini olusturulamadi (Exit={proc.ExitCode}).\n{stdout}\n{stderr}");
        }

        _log?.Invoke("MariaDB sistem veritabani olusturuldu.");
        return true;
    }

    private string WritePortableMyIni()
    {
        var iniPath = Path.Combine(_mariaDataDir, "my.ini");
        var pluginDir = Path.Combine(_mariaBaseDir, "lib", "plugin");
        var errLog = Path.Combine(_mariaDataDir, "mariadb.err");
        var pidFile = Path.Combine(_mariaDataDir, "mariadbd.pid");
        var bindAddr = _allowRemote ? "0.0.0.0" : "127.0.0.1";

        static string ToIniPath(string p) => p.Replace('\\', '/');

        var iniContent = $"""
            [mysqld]
            basedir={ToIniPath(_mariaBaseDir)}
            datadir={ToIniPath(_mariaDataDir)}
            plugin-dir={ToIniPath(pluginDir)}
            port={_port}
            bind-address={bindAddr}
            default-storage-engine=InnoDB
            innodb_flush_log_at_trx_commit=1
            innodb_buffer_pool_size={_bufferPoolSize}
            character-set-server=utf8mb4
            collation-server=utf8mb4_unicode_ci
            skip-name-resolve
            log-error={ToIniPath(errLog)}
            pid-file={ToIniPath(pidFile)}

            [client]
            port={_port}
            plugin-dir={ToIniPath(pluginDir)}
            """;

        // UTF-8 without BOM is required by MariaDB's INI parser.
        File.WriteAllText(iniPath, iniContent + Environment.NewLine, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return iniPath;
    }

    private void StartServerProcess(string mariadbdExe)
    {
        var myIniPath = WritePortableMyIni();
        var bindAddr = _allowRemote ? "0.0.0.0" : "127.0.0.1";

        _log?.Invoke($"MariaDB baslatiliyor ({bindAddr}:{_port}, InnoDB, Flush=1, RAM={_bufferPoolSize})...");

        var psi = new ProcessStartInfo
        {
            FileName = mariadbdExe,
            Arguments = $"--defaults-file=\"{myIniPath}\"",
            WorkingDirectory = Path.Combine(_mariaBaseDir, "bin"),
            UseShellExecute = false,
            CreateNoWindow = true
        };

        _process = Process.Start(psi)
            ?? throw new InvalidOperationException("mariadbd.exe baslatilamadi.");
        _startedByUs = true;

        AttachKillOnCloseJob(_process);
    }

    private string WaitUntilReady(string primaryPassword)
    {
        var deadline = DateTime.UtcNow.AddSeconds(25);
        Exception? lastErr = null;
        var pwCandidates = new[] { primaryPassword, _targetPassword, _activePassword, "" }.Distinct().ToArray();

        while (DateTime.UtcNow < deadline)
        {
            if (_process != null && _process.HasExited)
            {
                var errTail = ReadErrorLogTail();
                throw new InvalidOperationException(
                    $"MariaDB sunucusu beklenmedik sekilde kapandi (Exit={_process.ExitCode}).\n{errTail}");
            }

            foreach (var pw in pwCandidates)
            {
                try
                {
                    using var conn = new MySqlConnection(BuildConnectionString(null, pw, pooling: false));
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SELECT 1;";
                    cmd.ExecuteScalar();
                    _log?.Invoke($"MariaDB hazir (127.0.0.1:{_port}).");
                    return pw;
                }
                catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.AccessDenied)
                {
                    lastErr = ex;
                }
                catch (Exception ex)
                {
                    lastErr = ex;
                    break;
                }
            }

            Thread.Sleep(250);
        }

        var logTail = ReadErrorLogTail();
        throw new TimeoutException(
            $"MariaDB sunucusuna zamaninda baglanilamadi: {lastErr?.Message}\n{logTail}");
    }

    /// <summary>
    /// Synchronizes local root passwords and optional LAN root@% account cleanly.
    /// </summary>
    public void ApplyAuthAndGrants(string newPassword, bool allowRemote)
    {
        newPassword ??= "";
        using var conn = new MySqlConnection(BuildConnectionString(null, _activePassword, pooling: false));
        conn.Open();

        var localHosts = new List<string>();
        using (var hostCmd = conn.CreateCommand())
        {
            hostCmd.CommandText = "SELECT Host FROM mysql.user WHERE User = 'root' AND Host IN ('127.0.0.1', 'localhost', '::1');";
            using var reader = hostCmd.ExecuteReader();
            while (reader.Read())
                localHosts.Add(reader.GetString(0));
        }

        foreach (var host in localHosts)
        {
            using var pwCmd = conn.CreateCommand();
            pwCmd.CommandText = $"SET PASSWORD FOR 'root'@'{host}' = PASSWORD(@pw);";
            pwCmd.Parameters.AddWithValue("@pw", newPassword);
            pwCmd.ExecuteNonQuery();
        }

        if (allowRemote)
        {
            using (var createCmd = conn.CreateCommand())
            {
                createCmd.CommandText = "CREATE USER IF NOT EXISTS 'root'@'%';";
                createCmd.ExecuteNonQuery();
            }
            using (var pwCmd = conn.CreateCommand())
            {
                pwCmd.CommandText = "SET PASSWORD FOR 'root'@'%' = PASSWORD(@pw);";
                pwCmd.Parameters.AddWithValue("@pw", newPassword);
                pwCmd.ExecuteNonQuery();
            }
            using (var grantCmd = conn.CreateCommand())
            {
                grantCmd.CommandText = "GRANT ALL PRIVILEGES ON *.* TO 'root'@'%' WITH GRANT OPTION;";
                grantCmd.ExecuteNonQuery();
            }
        }
        else
        {
            using var dropCmd = conn.CreateCommand();
            dropCmd.CommandText = "DROP USER IF EXISTS 'root'@'%';";
            dropCmd.ExecuteNonQuery();
        }

        using (var flushCmd = conn.CreateCommand())
        {
            flushCmd.CommandText = "FLUSH PRIVILEGES;";
            flushCmd.ExecuteNonQuery();
        }

        _activePassword = newPassword;
        _allowRemote = allowRemote;
        _log?.Invoke($"MariaDB erisim ayarlari guncellendi (Sifre: {(string.IsNullOrEmpty(newPassword) ? "Yok" : "Ayarli")}, Dis Ag: {(allowRemote ? "Acik" : "Kapali")}).");
    }

    public async Task<string> CreateBackupAsync(string backupsDir)
    {
        Directory.CreateDirectory(backupsDir);
        var dumpExe = Path.Combine(_mariaBaseDir, "bin", "mariadb-dump.exe");
        if (!File.Exists(dumpExe))
            throw new FileNotFoundException($"mariadb-dump.exe bulunamadi: {dumpExe}");

        var fileName = $"kolaypos_{DateTime.Now:yyyyMMdd_HHmmss}.sql";
        var outputPath = Path.Combine(backupsDir, fileName);

        var psi = new ProcessStartInfo
        {
            FileName = dumpExe,
            Arguments = $"--no-defaults --host=127.0.0.1 --port={_port} --user=root --databases kolaypos --routines --events --single-transaction",
            WorkingDirectory = Path.Combine(_mariaBaseDir, "bin"),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (!string.IsNullOrEmpty(_activePassword))
            psi.Environment["MYSQL_PWD"] = _activePassword;

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("mariadb-dump.exe baslatilamadi.");

        var sqlOut = await proc.StandardOutput.ReadToEndAsync();
        var errOut = await proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();

        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"Yedek alma basarisiz (Exit={proc.ExitCode}): {errOut}");

        await File.WriteAllTextAsync(outputPath, sqlOut);
        _log?.Invoke($"Veritabani yedegi alindi: {fileName}");
        return outputPath;
    }

    private string ReadErrorLogTail()
    {
        try
        {
            var errLog = Path.Combine(_mariaDataDir, "mariadb.err");
            if (!File.Exists(errLog)) return "";
            var lines = File.ReadAllLines(errLog);
            return string.Join(Environment.NewLine, lines.TakeLast(20));
        }
        catch
        {
            return "";
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        try
        {
            if (_startedByUs && _process != null && !_process.HasExited)
            {
                _log?.Invoke("MariaDB durduruluyor...");
                try
                {
                    using var conn = new MySqlConnection(ServerConnectionString);
                    conn.Open();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "SHUTDOWN;";
                    cmd.ExecuteNonQuery();
                }
                catch
                {
                    // Fallback to process termination below if SQL SHUTDOWN fails.
                }

                if (!_process.WaitForExit(8000))
                {
                    try { _process.Kill(entireProcessTree: true); } catch { }
                }
                _log?.Invoke("MariaDB durduruldu.");
            }
        }
        catch { }
        finally
        {
            try { _process?.Dispose(); } catch { }
            _process = null;

            if (_jobHandle != IntPtr.Zero)
            {
                CloseHandle(_jobHandle);
                _jobHandle = IntPtr.Zero;
            }
        }
    }

    private static bool IsTcpPortListening(string host, int port)
    {
        try
        {
            using var client = new TcpClient();
            var task = client.ConnectAsync(host, port);
            return task.Wait(300) && client.Connected;
        }
        catch
        {
            return false;
        }
    }

    private void AttachKillOnCloseJob(Process proc)
    {
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            var job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) return;

            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            {
                BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
                {
                    LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
                }
            };

            int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                if (SetInformationJobObject(job, JobObjectExtendedLimitInformation, ptr, (uint)size) &&
                    AssignProcessToJobObject(job, proc.Handle))
                {
                    _jobHandle = job;
                    job = IntPtr.Zero;
                }
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
                if (job != IntPtr.Zero) CloseHandle(job);
            }
        }
        catch
        {
            // Non-fatal: graceful shutdown hooks remain active.
        }
    }

    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpInfo, uint cbInfoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }
}

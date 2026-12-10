using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using KolayPOS.Server;

namespace KolayPOS.UI;

public sealed class ServerPanelForm : Form
{
    private readonly PosServerHost _host;
    private readonly System.Windows.Forms.Timer _uptimeTimer;
    private readonly NotifyIcon _trayIcon;
    private readonly Icon _appIcon;

    private Label _lblStatusBadge = null!;
    private Label _lblUptime = null!;
    private Button _btnStart = null!;
    private Button _btnStop = null!;
    private Button _btnRestart = null!;
    private Button _btnOpenBrowser = null!;
    private Button _btnBackup = null!;
    private Button _btnOpenData = null!;

    private NumericUpDown _numHttpPort = null!;
    private NumericUpDown _numDbPort = null!;
    private TextBox _txtDbUser = null!;
    private TextBox _txtDbPassword = null!;
    private Button _btnTogglePw = null!;
    private Button _btnClearPw = null!;
    private ComboBox _cmbBufferPool = null!;
    private CheckBox _chkAllowRemoteDb = null!;
    private Label _lblSecurityWarn = null!;
    private CheckBox _chkAutoStart = null!;
    private CheckBox _chkOpenBrowser = null!;
    private CheckBox _chkMinToTray = null!;
    private Button _btnSaveConfig = null!;

    private LinkLabel _lnkLocalUrl = null!;
    private TextBox _txtLanUrl = null!;
    private TextBox _txtDbEndpoint = null!;
    private Label _lblDataDir = null!;
    private Label _lblBackupInfo = null!;
    private TextBox _txtLogs = null!;

    private ToolStripMenuItem _trayToggleItem = null!;
    private bool _allowRealExit;
    private bool _isBusyAction;
    private bool _pwVisible;

    public ServerPanelForm(PosServerHost host)
    {
        _host = host;
        _appIcon = CreateAppIcon();

        Text = "KolayPOS — Sunucu & MariaDB Kontrol Paneli";
        Icon = _appIcon;
        Size = new Size(920, 720);
        MinimumSize = new Size(820, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(241, 245, 249);
        Font = new Font("Segoe UI", 9.5f);

        BuildLayout();

        _trayIcon = new NotifyIcon
        {
            Icon = _appIcon,
            Text = "KolayPOS Sunucu",
            Visible = true,
            ContextMenuStrip = BuildTrayMenu()
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();

        _uptimeTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _uptimeTimer.Tick += (_, _) => UpdateUptimeLabel();
        _uptimeTimer.Start();

        _host.StateChanged += OnHostStateChanged;
        _host.LogAdded += OnHostLogAdded;

        LoadConfigToControls();
        RefreshLogBox();
        SyncUiState();

        Shown += async (_, _) =>
        {
            if (_host.Config.AutoStartServer)
            {
                await RunLifecycleActionAsync(() => _host.StartAsync(allowOpenBrowser: true));
            }
        };

        FormClosing += OnFormClosingHandler;
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(14),
            BackColor = BackColor
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Header
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Toolbar
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // Config + Connection Cards
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Logs
        Controls.Add(root);

        // 1. Header Card
        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 72,
            BackColor = Color.FromArgb(15, 23, 42),
            Padding = new Padding(16, 12, 16, 12),
            Margin = new Padding(0, 0, 0, 10)
        };
        var titleLbl = new Label
        {
            Text = "KolayPOS Sunucu & MariaDB Paneli",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(16, 12)
        };
        var subLbl = new Label
        {
            Text = "ASP.NET Core Web Sunucusu + MariaDB 11.8 Portable",
            ForeColor = Color.FromArgb(148, 163, 184),
            Font = new Font("Segoe UI", 9f),
            AutoSize = true,
            Location = new Point(18, 40)
        };

        var rightHeader = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 2, 0, 0)
        };
        _lblStatusBadge = new Label
        {
            Text = "● DURDURULDU",
            ForeColor = Color.White,
            BackColor = Color.FromArgb(71, 85, 105),
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Padding = new Padding(10, 4, 10, 4),
            AutoSize = true,
            TextAlign = ContentAlignment.MiddleCenter
        };
        _lblUptime = new Label
        {
            Text = "Süre: —",
            ForeColor = Color.FromArgb(148, 163, 184),
            Font = new Font("Segoe UI", 8.5f),
            AutoSize = true,
            Margin = new Padding(2, 4, 0, 0)
        };
        rightHeader.Controls.Add(_lblStatusBadge);
        rightHeader.Controls.Add(_lblUptime);
        header.Controls.Add(titleLbl);
        header.Controls.Add(subLbl);
        header.Controls.Add(rightHeader);
        root.Controls.Add(header, 0, 0);

        // 2. Action Toolbar
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 10)
        };
        _btnStart = CreateActionButton("▶ Başlat", Color.FromArgb(16, 185, 129), Color.White);
        _btnStop = CreateActionButton("⏹ Durdur", Color.FromArgb(239, 68, 68), Color.White);
        _btnRestart = CreateActionButton("🔄 Yeniden Başlat", Color.FromArgb(245, 158, 11), Color.FromArgb(17, 24, 39));
        _btnOpenBrowser = CreateActionButton("🌐 Tarayıcıda Aç", Color.FromArgb(37, 99, 235), Color.White);
        _btnBackup = CreateActionButton("💾 SQL Yedeği Al", Color.White, Color.FromArgb(15, 23, 42));
        _btnOpenData = CreateActionButton("📂 Veri Klasörü", Color.White, Color.FromArgb(15, 23, 42));

        _btnStart.Click += async (_, _) => await RunLifecycleActionAsync(() => _host.StartAsync(allowOpenBrowser: false));
        _btnStop.Click += async (_, _) => await RunLifecycleActionAsync(() => _host.StopAsync());
        _btnRestart.Click += async (_, _) => await RunLifecycleActionAsync(() => _host.RestartAsync(allowOpenBrowser: false));
        _btnOpenBrowser.Click += (_, _) => _host.OpenInBrowser();
        _btnBackup.Click += async (_, _) => await TakeBackupWithUiFeedbackAsync();
        _btnOpenData.Click += (_, _) => OpenFolder(_host.DataDir);

        toolbar.Controls.AddRange(new Control[] { _btnStart, _btnStop, _btnRestart, _btnOpenBrowser, _btnBackup, _btnOpenData });
        root.Controls.Add(toolbar, 0, 1);

        // 3. Two-Column Cards (Settings + Info)
        var cardsRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 10)
        };
        cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
        cardsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));

        cardsRow.Controls.Add(BuildConfigCard(), 0, 0);
        cardsRow.Controls.Add(BuildInfoCard(), 1, 0);
        root.Controls.Add(cardsRow, 0, 2);

        // 4. Logs Card
        root.Controls.Add(BuildLogCard(), 0, 3);
    }

    private Control BuildConfigCard()
    {
        var card = CreateCard("⚙️ Sunucu & MariaDB Ayarları", new Padding(0, 0, 8, 0));

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 2,
            Padding = new Padding(0, 6, 0, 0)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        int r = 0;

        // HTTP Port
        form.Controls.Add(CreateFieldLabel("Web / POS Portu (HTTP):"), 0, r);
        _numHttpPort = new NumericUpDown { Minimum = 80, Maximum = 65535, Value = 5080, Width = 120 };
        form.Controls.Add(_numHttpPort, 1, r++);

        // MariaDB Port
        form.Controls.Add(CreateFieldLabel("MariaDB Portu:"), 0, r);
        _numDbPort = new NumericUpDown { Minimum = 1024, Maximum = 65535, Value = 3307, Width = 120 };
        form.Controls.Add(_numDbPort, 1, r++);

        // MariaDB User
        form.Controls.Add(CreateFieldLabel("MariaDB Kullanıcısı:"), 0, r);
        _txtDbUser = new TextBox { Text = "root", ReadOnly = true, Width = 160, BackColor = Color.FromArgb(241, 245, 249) };
        form.Controls.Add(_txtDbUser, 1, r++);

        // MariaDB Password
        form.Controls.Add(CreateFieldLabel("MariaDB Şifresi:"), 0, r);
        var pwRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 4) };
        _txtDbPassword = new TextBox { UseSystemPasswordChar = true, Width = 170, PlaceholderText = "(Şifresiz)" };
        _txtDbPassword.TextChanged += (_, _) => UpdateSecurityWarning();
        _btnTogglePw = new Button { Text = "👁", Width = 34, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(241, 245, 249) };
        _btnTogglePw.Click += (_, _) =>
        {
            _pwVisible = !_pwVisible;
            _txtDbPassword.UseSystemPasswordChar = !_pwVisible;
        };
        _btnClearPw = new Button { Text = "Temizle", Width = 66, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(241, 245, 249) };
        _btnClearPw.Click += (_, _) => _txtDbPassword.Text = "";
        pwRow.Controls.Add(_txtDbPassword);
        pwRow.Controls.Add(_btnTogglePw);
        pwRow.Controls.Add(_btnClearPw);
        form.Controls.Add(pwRow, 1, r++);

        // InnoDB RAM Limit (innodb_buffer_pool_size)
        form.Controls.Add(CreateFieldLabel("InnoDB RAM Limiti:"), 0, r);
        _cmbBufferPool = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
        _cmbBufferPool.Items.AddRange(new object[] { "128M", "256M", "512M" });
        _cmbBufferPool.SelectedIndex = 0;
        form.Controls.Add(_cmbBufferPool, 1, r++);

        // Remote DB Checkbox
        _chkAllowRemoteDb = new CheckBox
        {
            Text = "Ağdaki diğer bilgisayarlardan MariaDB erişimine izin ver (0.0.0.0)",
            AutoSize = true,
            Margin = new Padding(3, 6, 3, 2)
        };
        _chkAllowRemoteDb.CheckedChanged += (_, _) => UpdateSecurityWarning();
        form.Controls.Add(_chkAllowRemoteDb, 0, r);
        form.SetColumnSpan(_chkAllowRemoteDb, 2);
        r++;

        _lblSecurityWarn = new Label
        {
            Text = "⚠ Uyarı: Dış ağ erişimi açıkken MariaDB şifresi belirlemeniz önerilir!",
            ForeColor = Color.FromArgb(180, 83, 9),
            BackColor = Color.FromArgb(254, 243, 199),
            Padding = new Padding(6, 4, 6, 4),
            AutoSize = true,
            Visible = false,
            Margin = new Padding(3, 2, 3, 4)
        };
        form.Controls.Add(_lblSecurityWarn, 0, r);
        form.SetColumnSpan(_lblSecurityWarn, 2);
        r++;

        _chkAutoStart = new CheckBox { Text = "Panel açılınca sunucuyu otomatik başlat", AutoSize = true, Margin = new Padding(3, 4, 3, 2) };
        form.Controls.Add(_chkAutoStart, 0, r);
        form.SetColumnSpan(_chkAutoStart, 2);
        r++;

        _chkOpenBrowser = new CheckBox { Text = "Sunucu başlayınca tarayıcıyı otomatik aç", AutoSize = true, Margin = new Padding(3, 2, 3, 2) };
        form.Controls.Add(_chkOpenBrowser, 0, r);
        form.SetColumnSpan(_chkOpenBrowser, 2);
        r++;

        _chkMinToTray = new CheckBox { Text = "Pencere kapatılınca sistem tepsisine (Tray) küçült", AutoSize = true, Margin = new Padding(3, 2, 3, 8) };
        form.Controls.Add(_chkMinToTray, 0, r);
        form.SetColumnSpan(_chkMinToTray, 2);
        r++;

        _btnSaveConfig = CreateActionButton("💾 Ayarları Kaydet & Uygula", Color.FromArgb(16, 185, 129), Color.White);
        _btnSaveConfig.Width = 240;
        _btnSaveConfig.Height = 36;
        _btnSaveConfig.Click += async (_, _) => await SaveAndApplyConfigAsync();
        form.Controls.Add(_btnSaveConfig, 0, r);
        form.SetColumnSpan(_btnSaveConfig, 2);

        card.Controls.Add(form);
        form.BringToFront();
        return card;
    }

    private Control BuildInfoCard()
    {
        var card = CreateCard("📡 Bağlantı Bilgileri", new Padding(8, 0, 0, 0));

        var info = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            Padding = new Padding(0, 6, 0, 0)
        };

        info.Controls.Add(CreateMutedTitle("Bilgisayar Tarayıcısı (Localhost)"));
        var localRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 8) };
        _lnkLocalUrl = new LinkLabel { Text = "http://localhost:5080", AutoSize = true, Font = new Font("Segoe UI", 10f, FontStyle.Bold), Margin = new Padding(0, 4, 8, 0) };
        _lnkLocalUrl.LinkClicked += (_, _) => _host.OpenInBrowser();
        var btnCopyLocal = new Button { Text = "Kopyala", Width = 68, Height = 26, FlatStyle = FlatStyle.Flat };
        btnCopyLocal.Click += (_, _) => CopyToClipboard(_lnkLocalUrl.Text);
        localRow.Controls.Add(_lnkLocalUrl);
        localRow.Controls.Add(btnCopyLocal);
        info.Controls.Add(localRow);

        info.Controls.Add(CreateMutedTitle("Telefon & Tablet Wi-Fi Adresi"));
        var lanRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 8) };
        _txtLanUrl = new TextBox { ReadOnly = true, Width = 235, BackColor = Color.FromArgb(241, 245, 249) };
        var btnCopyLan = new Button { Text = "Kopyala", Width = 68, Height = 26, FlatStyle = FlatStyle.Flat };
        btnCopyLan.Click += (_, _) => CopyToClipboard(_txtLanUrl.Text);
        lanRow.Controls.Add(_txtLanUrl);
        lanRow.Controls.Add(btnCopyLan);
        info.Controls.Add(lanRow);

        info.Controls.Add(CreateMutedTitle("MariaDB Bağlantı Adresi (Veritabanı: kolaypos)"));
        var dbRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 8) };
        _txtDbEndpoint = new TextBox { ReadOnly = true, Width = 235, BackColor = Color.FromArgb(241, 245, 249) };
        var btnCopyDb = new Button { Text = "Kopyala", Width = 68, Height = 26, FlatStyle = FlatStyle.Flat };
        btnCopyDb.Click += (_, _) => CopyToClipboard(_txtDbEndpoint.Text);
        dbRow.Controls.Add(_txtDbEndpoint);
        dbRow.Controls.Add(btnCopyDb);
        info.Controls.Add(dbRow);

        info.Controls.Add(CreateMutedTitle("Veri Dizini"));
        _lblDataDir = new Label { Text = _host.MariaDataDir, AutoSize = true, MaximumSize = new Size(340, 0), Margin = new Padding(0, 2, 0, 8) };
        info.Controls.Add(_lblDataDir);

        info.Controls.Add(CreateMutedTitle("Yedekler"));
        _lblBackupInfo = new Label { Text = "0 SQL yedeği", AutoSize = true, Margin = new Padding(0, 2, 0, 8) };
        info.Controls.Add(_lblBackupInfo);

        info.Controls.Add(CreateMutedTitle("Kurumsal POS Veritabanı Koruması (my.ini)"));
        var lblPosGuard = new Label
        {
            Text = "Motor: InnoDB • Kesinti Koruması: Flush=1 (Anlık Disk)",
            AutoSize = true,
            ForeColor = Color.FromArgb(5, 150, 105),
            Font = new Font("Segoe UI", 8.5f, FontStyle.Bold),
            Margin = new Padding(0, 2, 0, 0)
        };
        info.Controls.Add(lblPosGuard);

        card.Controls.Add(info);
        info.BringToFront();
        return card;
    }

    private Control BuildLogCard()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Padding = new Padding(12),
            BorderStyle = BorderStyle.FixedSingle
        };

        var head = new Panel { Dock = DockStyle.Top, Height = 30 };
        var title = new Label
        {
            Text = "📋 Canlı Sunucu & MariaDB Günlüğü",
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            AutoSize = true,
            Location = new Point(0, 4)
        };
        var btnClear = new Button
        {
            Text = "Temizle",
            Dock = DockStyle.Right,
            Width = 76,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(241, 245, 249)
        };
        btnClear.Click += (_, _) => _txtLogs.Clear();
        head.Controls.Add(title);
        head.Controls.Add(btnClear);

        _txtLogs = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(15, 23, 42),
            ForeColor = Color.FromArgb(226, 232, 240),
            Font = new Font("Consolas", 9f),
            BorderStyle = BorderStyle.None
        };

        panel.Controls.Add(_txtLogs);
        panel.Controls.Add(head);
        return panel;
    }

    private ContextMenuStrip BuildTrayMenu()
    {
        var menu = new ContextMenuStrip();
        var showItem = new ToolStripMenuItem("Paneli Göster");
        showItem.Click += (_, _) => RestoreFromTray();
        var openItem = new ToolStripMenuItem("Tarayıcıda Aç");
        openItem.Click += (_, _) => _host.OpenInBrowser();
        var restartItem = new ToolStripMenuItem("Yeniden Başlat");
        restartItem.Click += async (_, _) => await RunLifecycleActionAsync(() => _host.RestartAsync(false));
        _trayToggleItem = new ToolStripMenuItem("Durdur");
        _trayToggleItem.Click += async (_, _) =>
        {
            if (_host.State == ServerRunState.Running)
                await RunLifecycleActionAsync(() => _host.StopAsync());
            else
                await RunLifecycleActionAsync(() => _host.StartAsync(false));
        };
        var exitItem = new ToolStripMenuItem("Çıkış (Sunucuyu Kapat)");
        exitItem.Click += async (_, _) => await ExitApplicationCleanlyAsync();

        menu.Items.AddRange(new ToolStripItem[] { showItem, openItem, new ToolStripSeparator(), _trayToggleItem, restartItem, new ToolStripSeparator(), exitItem });
        return menu;
    }

    private void LoadConfigToControls()
    {
        var cfg = _host.Config;
        _numHttpPort.Value = Math.Clamp(cfg.HttpPort, 80, 65535);
        _numDbPort.Value = Math.Clamp(cfg.DbPort, 1024, 65535);
        _txtDbPassword.Text = cfg.DbPassword;
        _cmbBufferPool.SelectedItem = cfg.BufferPoolSize;
        if (_cmbBufferPool.SelectedIndex < 0) _cmbBufferPool.SelectedIndex = 0;
        _chkAllowRemoteDb.Checked = cfg.AllowRemoteDb;
        _chkAutoStart.Checked = cfg.AutoStartServer;
        _chkOpenBrowser.Checked = cfg.OpenBrowserOnStart;
        _chkMinToTray.Checked = cfg.MinimizeToTrayOnClose;
        UpdateSecurityWarning();
    }

    private void UpdateSecurityWarning()
    {
        _lblSecurityWarn.Visible = _chkAllowRemoteDb.Checked && string.IsNullOrEmpty(_txtDbPassword.Text);
    }

    private async Task SaveAndApplyConfigAsync()
    {
        var req = new ServerConfigUpdateRequest
        {
            HttpPort = (int)_numHttpPort.Value,
            DbPort = (int)_numDbPort.Value,
            DbPassword = _txtDbPassword.Text,
            ClearDbPassword = string.IsNullOrEmpty(_txtDbPassword.Text),
            AllowRemoteDb = _chkAllowRemoteDb.Checked,
            BufferPoolSize = _cmbBufferPool.SelectedItem?.ToString() ?? "128M",
            AutoStartServer = _chkAutoStart.Checked,
            OpenBrowserOnStart = _chkOpenBrowser.Checked,
            MinimizeToTrayOnClose = _chkMinToTray.Checked
        };

        await RunLifecycleActionAsync(async () =>
        {
            await _host.ApplyConfigAsync(req, fromWebRequest: false);
            MessageBox.Show(
                this,
                "Sunucu ve MariaDB ayarları kaydedildi ve uygulandı.",
                "KolayPOS",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        });
    }

    private async Task TakeBackupWithUiFeedbackAsync()
    {
        await RunLifecycleActionAsync(async () =>
        {
            var path = await _host.CreateBackupAsync();
            SyncUiState();
            MessageBox.Show(
                this,
                $"SQL yedeği başarıyla alındı:\n{path}",
                "Veritabanı Yedeği",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        });
    }

    private async Task RunLifecycleActionAsync(Func<Task> action)
    {
        if (_isBusyAction) return;
        _isBusyAction = true;
        SyncUiState();
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "KolayPOS Sunucu Hatası", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _isBusyAction = false;
            LoadConfigToControls();
            SyncUiState();
        }
    }

    private void OnHostStateChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(SyncUiState); } catch { }
            return;
        }
        SyncUiState();
    }

    private void OnHostLogAdded(string line)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(() => AppendLogLine(line)); } catch { }
            return;
        }
        AppendLogLine(line);
    }

    private void RefreshLogBox()
    {
        _txtLogs.Text = string.Join(Environment.NewLine, _host.GetLogs());
        if (_txtLogs.TextLength > 0)
        {
            _txtLogs.SelectionStart = _txtLogs.TextLength;
            _txtLogs.ScrollToCaret();
        }
    }

    private void AppendLogLine(string line)
    {
        if (_txtLogs.TextLength > 24000)
        {
            RefreshLogBox();
            return;
        }
        _txtLogs.AppendText((_txtLogs.TextLength > 0 ? Environment.NewLine : "") + line);
    }

    private void SyncUiState()
    {
        var snap = _host.GetStatusSnapshot();
        var running = _host.State == ServerRunState.Running;
        var stopped = _host.State == ServerRunState.Stopped || _host.State == ServerRunState.Error;

        switch (_host.State)
        {
            case ServerRunState.Running:
                _lblStatusBadge.Text = "● ÇALIŞIYOR";
                _lblStatusBadge.BackColor = Color.FromArgb(16, 185, 129);
                break;
            case ServerRunState.Starting:
                _lblStatusBadge.Text = "● BAŞLATILIYOR";
                _lblStatusBadge.BackColor = Color.FromArgb(245, 158, 11);
                break;
            case ServerRunState.Stopping:
                _lblStatusBadge.Text = "● DURDURULUYOR";
                _lblStatusBadge.BackColor = Color.FromArgb(245, 158, 11);
                break;
            case ServerRunState.Error:
                _lblStatusBadge.Text = "● HATA";
                _lblStatusBadge.BackColor = Color.FromArgb(239, 68, 68);
                break;
            default:
                _lblStatusBadge.Text = "● DURDURULDU";
                _lblStatusBadge.BackColor = Color.FromArgb(71, 85, 105);
                break;
        }

        _btnStart.Enabled = !_isBusyAction && stopped;
        _btnStop.Enabled = !_isBusyAction && running;
        _btnRestart.Enabled = !_isBusyAction && running;
        _btnOpenBrowser.Enabled = running;
        _btnBackup.Enabled = !_isBusyAction && running;
        _btnSaveConfig.Enabled = !_isBusyAction;

        _lnkLocalUrl.Text = $"http://localhost:{snap.HttpPort}";
        _txtLanUrl.Text = snap.PrimaryUrl;

        var lanHost = snap.PrimaryUrl.Replace("http://", "").Split(':')[0];
        _txtDbEndpoint.Text = snap.AllowRemoteDb
            ? $"{lanHost}:{snap.DbPort} (ve 127.0.0.1:{snap.DbPort})"
            : $"127.0.0.1:{snap.DbPort} (Sadece Yerel)";

        _lblDataDir.Text = snap.MariaDataDir;
        _lblBackupInfo.Text = $"{snap.BackupsCount} adet SQL yedeği ({snap.BackupsDir})";

        if (_trayToggleItem != null)
            _trayToggleItem.Text = running ? "Durdur" : "Başlat";

        _trayIcon.Text = $"KolayPOS ({(running ? $"Aktif :{snap.HttpPort}" : "Durduruldu")})";
        UpdateUptimeLabel();
    }

    private void UpdateUptimeLabel()
    {
        if (_host.State == ServerRunState.Running && _host.StartedAt.HasValue)
        {
            var elapsed = DateTimeOffset.Now - _host.StartedAt.Value;
            _lblUptime.Text = $"Süre: {(int)elapsed.TotalHours:00}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        }
        else
        {
            _lblUptime.Text = "Süre: —";
        }
    }

    private void RestoreFromTray()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private async void OnFormClosingHandler(object? sender, FormClosingEventArgs e)
    {
        if (e.CloseReason is CloseReason.WindowsShutDown or CloseReason.TaskManagerClosing)
        {
            _allowRealExit = true;
            try { Task.Run(() => _host.StopAsync()).Wait(4000); } catch { }
            _trayIcon.Visible = false;
            return;
        }

        if (!_allowRealExit && _chkMinToTray.Checked && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            _trayIcon.ShowBalloonTip(2000, "KolayPOS", "Sunucu sistem tepsisinde çalışmaya devam ediyor.", ToolTipIcon.Info);
            return;
        }

        if (!_allowRealExit)
        {
            e.Cancel = true;
            await ExitApplicationCleanlyAsync();
        }
    }

    private async Task ExitApplicationCleanlyAsync()
    {
        _allowRealExit = true;
        _uptimeTimer.Stop();
        Enabled = false;
        try
        {
            await _host.StopAsync();
        }
        catch { }
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        Application.Exit();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _host.StateChanged -= OnHostStateChanged;
            _host.LogAdded -= OnHostLogAdded;
            _uptimeTimer.Dispose();
            _trayIcon.Dispose();
            _appIcon.Dispose();
        }
        base.Dispose(disposing);
    }

    private static Panel CreateCard(string titleText, Padding outerMargin)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            BackColor = Color.White,
            Padding = new Padding(12),
            Margin = outerMargin,
            BorderStyle = BorderStyle.FixedSingle
        };
        var head = new Label
        {
            Text = titleText,
            Dock = DockStyle.Top,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = Color.FromArgb(15, 23, 42),
            Height = 26
        };
        card.Controls.Add(head);
        return card;
    }

    private static Label CreateFieldLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Color.FromArgb(51, 65, 85),
        Font = new Font("Segoe UI", 9f, FontStyle.Bold),
        Margin = new Padding(0, 6, 8, 4)
    };

    private static Label CreateMutedTitle(string text) => new()
    {
        Text = text,
        AutoSize = true,
        ForeColor = Color.FromArgb(100, 116, 139),
        Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
    };

    private static Button CreateActionButton(string text, Color back, Color fore) => new()
    {
        Text = text,
        BackColor = back,
        ForeColor = fore,
        FlatStyle = FlatStyle.Flat,
        Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
        AutoSize = true,
        MinimumSize = new Size(105, 34),
        Padding = new Padding(8, 4, 8, 4),
        Margin = new Padding(0, 0, 8, 4),
        Cursor = Cursors.Hand
    };

    private void CopyToClipboard(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        try
        {
            Clipboard.SetText(text);
            _host.AddLog($"Panoya kopyalandi: {text}");
        }
        catch { }
    }

    private static void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { }
    }

    private static Icon CreateAppIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new LinearGradientBrush(new Rectangle(0, 0, 32, 32),
                Color.FromArgb(37, 99, 235), Color.FromArgb(16, 185, 129), 45f);
            g.FillEllipse(brush, 1, 1, 30, 30);
            using var font = new Font("Segoe UI", 14f, FontStyle.Bold);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("K", font, Brushes.White, new RectangleF(0, 1, 32, 31), sf);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}

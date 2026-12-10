using System.Security.Cryptography;
using System.Text;
using KolayPOS.Server;
using KolayPOS.UI;

namespace KolayPOS;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var headless = args.Contains("--headless", StringComparer.OrdinalIgnoreCase)
            || args.Contains("--no-gui", StringComparer.OrdinalIgnoreCase);

        if (headless)
        {
            RunHeadlessAsync(args).GetAwaiter().GetResult();
            return;
        }

        ApplicationConfiguration.Initialize();

        var host = new PosServerHost(args);
        var mutexName = "Local\\KolayPOS_Panel_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(host.DataDir.ToLowerInvariant())))[..12];
        using var singleInstance = new Mutex(true, mutexName, out var isNewInstance);
        if (!isNewInstance)
        {
            MessageBox.Show(
                "KolayPOS Sunucu Paneli zaten çalışıyor (sağ alt sistem tepsisini kontrol edin).",
                "KolayPOS",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        Application.Run(new ServerPanelForm(host));
        host.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private static async Task RunHeadlessAsync(string[] args)
    {
        var noBrowser = args.Contains("--no-browser", StringComparer.OrdinalIgnoreCase);
        await using var host = new PosServerHost(args);

        using var stopSignal = new ManualResetEventSlim(false);
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stopSignal.Set();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => stopSignal.Set();

        await host.StartAsync(allowOpenBrowser: !noBrowser);
        stopSignal.Wait();
        await host.StopAsync();
    }
}

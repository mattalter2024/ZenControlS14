using System.Windows.Forms;
using ZenControlS14.App.UI;

namespace ZenControlS14.App;

internal static class Program
{
    private const string SingleInstanceMutexName = "Global\\ZenControlS14_UX5406AA_SingleInstance";

    [STAThread]
    private static int Main(string[] args)
    {
        bool selfTest = args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase));
        if (selfTest)
            return RunSelfTest();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => LogAndReportFatal("UI Thread Error", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
                LogAndReportFatal("Unhandled Startup Error", ex);
        };

        bool isRestarting = args.Any(a => a.Equals("--restarting", StringComparison.OrdinalIgnoreCase));
        bool acquired = false;

        using var mutex = new Mutex(initiallyOwned: false, SingleInstanceMutexName);
        try
        {
            acquired = mutex.WaitOne(isRestarting ? 5000 : 0, exitContext: false);
        }
        catch (AbandonedMutexException)
        {
            acquired = true;
        }

        if (!acquired)
        {
            MessageBox.Show(
                "ZenControl S14 is already running in the system tray.",
                "ZenControl S14",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return 0;
        }

        try
        {
            ApplicationConfiguration.Initialize();
            bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
            using var form = new MainForm(startMinimized);
            Application.Run(form);
            return 0;
        }
        catch (Exception ex)
        {
            LogAndReportFatal("Startup Error", ex);
            return 1;
        }
        finally
        {
            try { mutex.ReleaseMutex(); } catch { }
        }
    }

    private static int RunSelfTest()
    {
        try
        {
            ApplicationConfiguration.Initialize();
            // Touch all Theme fonts & build full MainForm to verify zero GDI+/WinForms startup faults
            _ = Theme.FontBrand;
            _ = Theme.FontHeading;
            _ = Theme.FontMetric;
            _ = Theme.FontBody;
            _ = Theme.FontMonoBold;
            using var form = new MainForm(startMinimizedArg: true);
            form.CreateControl();
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("SELF-TEST FAILED: " + ex);
            WriteCrashLog("Self-Test Failed", ex);
            return 1;
        }
    }

    private static void LogAndReportFatal(string title, Exception ex)
    {
        string logPath = WriteCrashLog(title, ex);
        try
        {
            MessageBox.Show(
                $"ZenControl S14 encountered an unexpected error:\n\n{ex.GetType().Name}: {ex.Message}\n\nDetails saved to:\n{logPath}",
                $"ZenControl S14 — {title}",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch { }
    }

    private static string WriteCrashLog(string context, Exception ex)
    {
        string dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZenControlS14");
        string path = Path.Combine(dir, "crash.log");
        try
        {
            Directory.CreateDirectory(dir);
            File.AppendAllText(path,
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}\n{ex}\n----------------------------------------\n");
        }
        catch { }
        return path;
    }
}

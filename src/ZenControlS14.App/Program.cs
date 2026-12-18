using System.Windows.Forms;
using ZenControlS14.App.UI;

namespace ZenControlS14.App;

internal static class Program
{
    private const string SingleInstanceMutexName = "Global\\ZenControlS14_UX5406AA_SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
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
            return;
        }

        try
        {
            ApplicationConfiguration.Initialize();
            bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
            Application.Run(new MainForm(startMinimized));
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }
}

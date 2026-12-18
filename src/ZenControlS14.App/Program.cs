using System.Windows.Forms;
using ZenControlS14.App.UI;

namespace ZenControlS14.App;

internal static class Program
{
    private const string SingleInstanceMutexName = "Global\\ZenControlS14_UX5406AA_SingleInstance";

    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "ZenControl S14 is already running in the system tray.",
                "ZenControl S14",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        bool startMinimized = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        Application.Run(new MainForm(startMinimized));
    }
}

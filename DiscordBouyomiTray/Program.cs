using DiscordBouyomiTray.UI;

namespace DiscordBouyomiTray;

internal static class Program
{
    private const string MutexName = "Global\\DiscordBouyomiTray_SingleInstance_Mutex";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, name: MutexName, createdNew: out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Discord → 棒読みちゃん 連携ツールはすでに起動しています。\nタスクトレイをご確認ください。",
                "二重起動防止",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
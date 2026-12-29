using System;
using System.Linq;
using System.Windows.Forms;
using ResolveHub.Config;
using ResolveHub.Data;
using ResolveHub.UI.Forms;

namespace ResolveHub;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        AppSettings.LoadNetworkConfig();

        bool forceServer = args.Any(a => a.Equals("--server", StringComparison.OrdinalIgnoreCase));
        bool forceClient = args.Any(a => a.Equals("--client", StringComparison.OrdinalIgnoreCase));

        if (forceServer)
        {
            using var db = new DatabaseService();
            Application.Run(new ServerHostForm(db));
            return;
        }

        if (forceClient)
        {
            using var db = DatabaseService.CreateRemote(AppSettings.ServerHost, AppSettings.ServerPort);
            Application.Run(new LoginForm(db));
            return;
        }

        using var selector = new ModeSelectorForm();
        if (selector.ShowDialog() != DialogResult.OK)
            return;

        switch (selector.SelectedMode)
        {
            case LaunchMode.ServerHost:
            {
                using var db = new DatabaseService();
                Application.Run(new ServerHostForm(db));
                break;
            }
            case LaunchMode.RemoteClient:
            {
                using var db = DatabaseService.CreateRemote(selector.ServerHost, selector.ServerPort);
                Application.Run(new LoginForm(db));
                break;
            }
            case LaunchMode.StandaloneLocal:
            {
                using var db = new DatabaseService();
                Application.Run(new LoginForm(db));
                break;
            }
        }
    }
}

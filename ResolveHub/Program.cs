using System;
using ResolveHub.Data;
using ResolveHub.UI.Forms;

namespace ResolveHub;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        using var db = new DatabaseService();

        Application.Run(new LoginForm(db));
    }
}

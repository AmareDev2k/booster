using System;
using System.Reflection;
using System.Threading;
using System.Windows;

namespace Amare
{
    [Obfuscation(Feature = "renaming", Exclude = true, ApplyToMembers = true)]
    public partial class App : Application
    {
        private Mutex instanceMutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool first;
            instanceMutex = new Mutex(true, @"Local\AmareBooster.Session.v1", out first);
            if (!first)
            {
                instanceMutex.Dispose();
                instanceMutex = null;
                DialogWindow.ShowMessage(
                    null,
                    "Amare-Booster",
                    "Amare-Booster is already open in this Windows session.",
                    false,
                    false);
                Shutdown(0);
                return;
            }

            var window = new MainWindow();
            MainWindow = window;
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (instanceMutex != null)
            {
                instanceMutex.Dispose();
                instanceMutex = null;
            }
            base.OnExit(e);
        }
    }
}

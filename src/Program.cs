using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Amare-Booster")]
[assembly: AssemblyProduct("Amare-Booster")]
[assembly: AssemblyDescription("Windows emulator session controls for BlueStacks and MSI App Player")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace Amare
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (var mutex = new Mutex(true, @"Local\AmareBooster.Session.v1", out first))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                if (!first)
                {
                    MessageBox.Show("Amare-Booster is already open in this Windows session.", "Amare-Booster");
                    return;
                }
                using (var form = new MainForm())
                    Application.Run(form);
            }
        }
    }
}

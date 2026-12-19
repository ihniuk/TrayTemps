using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace TrayTemps
{
    internal static class Program
    {
        private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new IntPtr(-4);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetProcessDPIAware();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterApplicationRestart(string pwzCommandLine, int dwFlags);

        [STAThread]
        private static void Main(string[] args)
        {
            EnableDpiAwareness();

            bool isElevatedRestart = args != null && args.Length > 0 && args[0] == "--elevated";
            bool createdNew;
            using (var mutex = new Mutex(true, @"Global\TrayTemps_SingleInstance_Mutex", out createdNew))
            {
                // Wait briefly if restarting elevated so previous instance can release the mutex
                if (!createdNew && isElevatedRestart)
                {
                    try { createdNew = mutex.WaitOne(3000, false); } catch (AbandonedMutexException) { createdNew = true; }
                }

                if (!createdNew)
                    return;

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try { RegisterApplicationRestart("", 0); } catch { }
                Application.Run(new TrayAppContext());
            }
        }

        private static void EnableDpiAwareness()
        {
            try
            {
                if (!SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                    SetProcessDPIAware();
            }
            catch
            {
                try { SetProcessDPIAware(); } catch { }
            }
        }
    }
}

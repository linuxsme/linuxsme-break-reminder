using System;
using System.Threading;
using System.Windows.Forms;

namespace BreakReminder
{
    internal static class Program
    {
        private const string SingleInstanceMutexName = "Local\\LinuxSME.BreakReminder.SingleInstance";

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (SelfTest.IsTestInvocation(args))
            {
                return SelfTest.Run(args);
            }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, SingleInstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    // A second launch simply exits; the existing tray instance
                    // keeps running.
                    return 0;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    try
                    {
                        MessageBox.Show(
                            "Break Reminder hit an unexpected error:\r\n\r\n" + e.Exception.Message,
                            "Break Reminder",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                    }
                    catch
                    {
                    }
                };

                try
                {
                    using (TrayAppContext context = new TrayAppContext())
                    {
                        Application.Run(context);
                    }
                }
                finally
                {
                    try
                    {
                        mutex.ReleaseMutex();
                    }
                    catch
                    {
                    }
                }
            }
            return 0;
        }
    }
}

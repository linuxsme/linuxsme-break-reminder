using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using BreakReminder;

namespace ScreenshotHarness
{
    // Renders the real production OverlayForm with default 57/17 durations and
    // a 5 minute snooze to a PNG for documentation. It does not modify the app.
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length < 3)
            {
                return 2;
            }
            string path = args[0];
            int width = int.Parse(args[1]);
            int height = int.Parse(args[2]);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);

            BreakEngine engine = new BreakEngine(TimeSpan.FromMinutes(57), TimeSpan.FromMinutes(17));
            engine.TakeBreakNow();
            using (OverlayForm form = new OverlayForm(engine, new Rectangle(0, 0, width, height), true, TimeSpan.FromMinutes(5)))
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(0, 0);
                form.Show();
                Application.DoEvents();
                System.Threading.Thread.Sleep(200);
                Application.DoEvents();
                int w = form.Width;
                int h = form.Height;
                using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    form.DrawToBitmap(bmp, new Rectangle(0, 0, w, h));
                    bmp.Save(path, ImageFormat.Png);
                    Console.WriteLine("SAVED " + path + " " + w + "x" + h);
                }
                form.AllowClose = true;
                form.Close();
            }
            return 0;
        }
    }
}

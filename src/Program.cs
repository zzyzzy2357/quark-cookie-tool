using System;
using System.IO;
using System.Windows.Forms;

namespace QuarkCookie
{
    public static class Program
    {
        private static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "QuarkCookieApp", "app.log");

        internal static void Log(string msg)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
            }
            catch { }
        }

        [STAThread]
        static void Main()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                Log("UNHANDLED: " + e.ExceptionObject);
            Application.ThreadException += (s, e) =>
                Log("THREAD: " + e.Exception);

            bool topmost = Environment.GetCommandLineArgs().Length > 1 &&
                           Array.IndexOf(Environment.GetCommandLineArgs(), "--topmost") >= 0;
            Log("=== start ===");
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(topmost));
                Log("=== exit normal ===");
            }
            catch (Exception ex)
            {
                Log("FATAL: " + ex);
                MessageBox.Show(ex.ToString(), "启动失败");
            }
        }
    }
}

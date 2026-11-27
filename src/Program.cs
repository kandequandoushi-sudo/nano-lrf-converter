using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("DJI NANO LRF 转换器")]
[assembly: AssemblyDescription("MP4 → DJI Osmo Nano LRF 转换器（GPU 加速 / 半透明壁纸）")]
[assembly: AssemblyProduct("DJI NANO LRF 转换器 v2.2")]
[assembly: AssemblyVersion("2.2.0.0")]
[assembly: AssemblyFileVersion("2.2.0.0")]

namespace NanoLrfTool
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
            {
                try
                {
                    File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "错误日志.txt"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + e.ExceptionObject + "\r\n\r\n");
                }
                catch { }
            };

            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                try
                {
                    File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "错误日志.txt"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + e.Exception + "\r\n\r\n");
                }
                catch { }
                MessageBox.Show("程序遇到一个错误：\r\n" + e.Exception.Message + "\r\n\r\n详细信息已写入 错误日志.txt", "DJI NANO LRF 转换器",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            MainForm form = new MainForm();
            if (args != null && args.Length > 0)
            {
                string outDir = null;
                bool auto = false;
                System.Collections.Generic.List<string> files = new System.Collections.Generic.List<string>();
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "--auto", StringComparison.OrdinalIgnoreCase)) { auto = true; continue; }
                    if (string.Equals(a, "--out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        outDir = args[++i];
                        continue;
                    }
                    if (File.Exists(a) || Directory.Exists(a)) files.Add(a);
                }
                if (files.Count > 0)
                {
                    form.Shown += delegate { form.AddExternalFiles(files.ToArray(), auto, outDir); };
                }
            }
            Application.Run(form);
        }
    }
}

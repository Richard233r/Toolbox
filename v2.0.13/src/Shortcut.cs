using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Toolbox
{
    // 在当前用户的开始菜单「程序」目录创建实用工具箱快捷方式（.lnk）。
    // Create 返回真实成败：COM 失败、目标解析失败或文件未落盘都会返回 false，便于调用方给出准确提示。
    public static class Shortcut
    {
        public static string LnkPath
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Windows", "Start Menu", "Programs");
                return Path.Combine(dir, "实用工具箱.lnk");
            }
        }

        public static bool Exists { get { return File.Exists(LnkPath); } }

        // 解析当前运行成品的真实 exe 路径；Location 为空时用 BaseDirectory 兜底。
        private static string ResolveExePath()
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string name = Path.GetFileNameWithoutExtension(Process.GetCurrentProcess().MainModule.FileName) + ".exe";
                exe = Path.Combine(baseDir, name);
            }
            return File.Exists(exe) ? exe : null;
        }

        private static void LogDiag(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Toolbox");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "shortcut-diag.txt"),
                    "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        // 指向当前运行的 exe；已存在则覆盖重建。返回是否真正落盘成功。
        public static bool Create()
        {
            try
            {
                string exe = ResolveExePath();
                if (string.IsNullOrWhiteSpace(exe))
                {
                    LogDiag("失败：无法解析当前 exe 路径（Location 与 BaseDirectory 兜底均无效）。");
                    return false;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(LnkPath));

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    LogDiag("失败：无法获取 WScript.Shell COM 类型。");
                    return false;
                }

                object shell = Activator.CreateInstance(shellType);
                object lnk = null;
                try
                {
                    lnk = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { LnkPath });
                    lnk.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exe });
                    lnk.GetType().InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(exe) });
                    lnk.GetType().InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { exe + ",0" });
                    lnk.GetType().InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "实用工具箱" });
                    lnk.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
                }
                finally
                {
                    if (lnk != null) Marshal.ReleaseComObject(lnk);
                    Marshal.ReleaseComObject(shell);
                }

                // 校验快捷方式真正落盘且非空。
                if (!File.Exists(LnkPath) || new FileInfo(LnkPath).Length <= 0)
                {
                    LogDiag("失败：Save 后未检测到快捷方式文件：" + LnkPath);
                    return false;
                }

                LogDiag("成功：已创建快捷方式 -> " + exe);
                return true;
            }
            catch (Exception ex)
            {
                LogDiag("异常：" + ex);
                return false;
            }
        }
    }
}

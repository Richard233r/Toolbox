using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Toolbox
{
    // 在当前用户的开始菜单「程序」目录创建实用工具箱快捷方式（.lnk）。
    // 使用 Shell32 的 ShellLink COM（IShellLink / IPersistFile）创建，与资源管理器
    // 右键「创建快捷方式」走同一底层对象，由 Shell 解析目标并补全 PIDL/本地路径。
    // Create 返回真实成败：COM 失败、目标解析失败或文件未落盘都会返回 false。
    public static class Shortcut
    {
        private const string ClsidShellLink = "00021401-0000-0000-C000-000000000046";
        private const string IidShellLink = "000214F9-0000-0000-C000-000000000046";
        private const string IidPersistFile = "0000010B-0000-0000-C000-000000000046";

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid(IidShellLink)]
        private interface IShellLink
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, int fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, int dwReserved);
            void Resolve(IntPtr hwnd, int fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [ComImport, Guid(IidPersistFile), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPersistFile
        {
            void GetClassID(out Guid pClassID);
            void IsDirty();
            void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
            void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, bool fRemember);
            void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        }

        [ComImport, Guid(ClsidShellLink)]
        private class ShellLinkClass { }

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
            IShellLink link = null;
            IPersistFile persist = null;
            try
            {
                string exe = ResolveExePath();
                if (string.IsNullOrWhiteSpace(exe))
                {
                    LogDiag("失败：无法解析当前 exe 路径（Location 与 BaseDirectory 兜底均无效）。");
                    return false;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(LnkPath));

                link = (IShellLink)(new ShellLinkClass());
                link.SetPath(exe);
                link.SetWorkingDirectory(Path.GetDirectoryName(exe));
                link.SetDescription("实用工具箱");
                link.SetIconLocation(exe, 0);
                link.SetShowCmd(1); // SW_SHOWNORMAL

                persist = (IPersistFile)link;
                persist.Save(LnkPath, true);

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
            finally
            {
                if (persist != null) Marshal.ReleaseComObject(persist);
                if (link != null) Marshal.ReleaseComObject(link);
            }
        }
    }
}

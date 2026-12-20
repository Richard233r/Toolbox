using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Toolbox
{
    // 在当前用户的开始菜单「程序」目录创建实用工具箱快捷方式（.lnk）。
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

        // 指向当前运行的 exe；已存在则覆盖重建。
        public static void Create()
        {
            string exe = Assembly.GetExecutingAssembly().Location;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(LnkPath));

            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            object lnk = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { LnkPath });
            try
            {
                lnk.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, lnk, new object[] { exe });
                lnk.GetType().InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, lnk, new object[] { Path.GetDirectoryName(exe) });
                lnk.GetType().InvokeMember("IconLocation", BindingFlags.SetProperty, null, lnk, new object[] { exe + ",0" });
                lnk.GetType().InvokeMember("Description", BindingFlags.SetProperty, null, lnk, new object[] { "实用工具箱" });
                lnk.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, lnk, null);
            }
            finally
            {
                Marshal.ReleaseComObject(lnk);
                Marshal.ReleaseComObject(shell);
            }
        }
    }
}

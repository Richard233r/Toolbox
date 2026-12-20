using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;

namespace Toolbox
{
    // 启动自检结果：本地发现的版本号更高的实用工具箱成品。
    public sealed class SelfUpdateResult
    {
        public string ExePath;
        public string Version;
    }

    // 启动时在本机扫描是否存在版本号更高的实用工具箱成品；
    // 最新版可能未发布到仓库、只留在本地，因此优先按本地成品文件名版本号判断。
    public static class SelfUpdateChecker
    {
        private static readonly HashSet<string> NoiseDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "appdata", "work", "bin", "obj", "src", "源码", "staging", "_build_staging",
            "temp", "verify", "verification", "debug", "style", ".git", "node_modules",
            "packages", "roslyn", "tools", ".vs", ".idea"
        };

        public static SelfUpdateResult FindNewerBuild()
        {
            string currentExe = Assembly.GetExecutingAssembly().Location;
            int[] current = ParseVersion(AppVersion.Number);

            var roots = new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
            const string projectRoot = @"D:\实用工具箱";
            if (Directory.Exists(projectRoot)) roots.Add(projectRoot);

            string best = null;
            int[] bestVer = null;
            foreach (string root in roots)
            {
                foreach (string file in Enumerate(root))
                {
                    if (string.Equals(file, currentExe, StringComparison.OrdinalIgnoreCase)) continue;
                    string name = Path.GetFileName(file);
                    if (name.IndexOf("实用工具箱", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
                    int[] ver = ParseVersion(name);
                    if (CompareVer(ver, current) <= 0) continue;
                    if (best == null || CompareVer(ver, bestVer) > 0) { best = file; bestVer = ver; }
                }
            }
            if (best == null) return null;
            return new SelfUpdateResult { ExePath = best, Version = bestVer[0] + "." + bestVer[1] + "." + bestVer[2] };
        }

        // 手动剪枝递归：跳过系统缓存与开发中间目录，避免把编译产物当作候选成品。
        private static IEnumerable<string> Enumerate(string root)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string dir = stack.Pop();
                string[] files, subs;
                try { files = Directory.GetFiles(dir, "*.exe"); } catch { files = Array.Empty<string>(); }
                try { subs = Directory.GetDirectories(dir); } catch { subs = Array.Empty<string>(); }
                foreach (string f in files) yield return f;
                foreach (string d in subs)
                {
                    if (NoiseDirs.Contains(Path.GetFileName(d))) continue;
                    try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                    stack.Push(d);
                }
            }
        }

        // 从文件名提取 vXX / vX.Y.Z / X.Y.Z 版本号，解析为三段整数；无版本号按 0.0.0。
        private static int[] ParseVersion(string fileName)
        {
            var m = Regex.Match(fileName, @"[vV]?(\d+)(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return new[] { 0, 0, 0 };
            int a = int.TryParse(m.Groups[1].Value, out var g1) ? g1 : 0;
            int b = m.Groups[2].Success && int.TryParse(m.Groups[2].Value, out var g2) ? g2 : 0;
            int c = m.Groups[3].Success && int.TryParse(m.Groups[3].Value, out var g3) ? g3 : 0;
            return new[] { a, b, c };
        }

        private static int CompareVer(int[] x, int[] y)
        {
            if (y == null) return 1;
            for (int i = 0; i < 3; i++) { if (x[i] != y[i]) return x[i].CompareTo(y[i]); }
            return 0;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Toolbox
{
    // 启动自检结果：本地发现的更高版本成品，以及云端 Release 上的更高版本信息。
    public sealed class SelfUpdateResult
    {
        public string ExePath;          // 本地扫描到的更高版本成品路径
        public string Version;          // 本地更高版本号
        public string RemoteTag;        // 云端最新 Release tag
        public string RemoteAssetUrl;   // 云端附件网页直链
        public long RemoteAssetId;      // 云端附件资源 id（私有鉴权下载用）
        public string RemoteAssetName;  // 云端附件文件名
    }

    public static class SelfUpdateChecker
    {
        // 工具箱自身的云端仓库（公开），启动自检据此比对云端最新版本。
        private const string SelfRepo = "Richard233r/Toolbox";

        private static readonly HashSet<string> NoiseDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "appdata", "work", "bin", "obj", "src", "源码", "staging", "_build_staging",
            "temp", "verify", "verification", "debug", "style", ".git", "node_modules",
            "packages", "roslyn", "tools", ".vs", ".idea"
        };

        // 本地扫描：是否存在版本号更高的实用工具箱成品。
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

        // 查询工具箱自身云端 Release 的最新版本与附件；拉不到时返回 null。
        public static SelfUpdateResult FetchRemote(bool guest)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            try
            {
                var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + SelfRepo + "/releases/latest");
                request.UserAgent = "toolbox";
                request.Timeout = 15000;
                request.ReadWriteTimeout = 15000;
                if (!guest)
                {
                    string token = ToolCatalog.ReadCredentialToken();
                    if (!string.IsNullOrEmpty(token)) request.Headers["Authorization"] = "token " + token;
                }
                string json;
                using (WebResponse response = request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    json = reader.ReadToEnd();
                }
                var serializer = new JavaScriptSerializer();
                var root = serializer.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return null;

                var result = new SelfUpdateResult();
                object tag;
                if (root.TryGetValue("tag_name", out tag) && tag != null) result.RemoteTag = Convert.ToString(tag).Trim();

                object assets;
                if (root.TryGetValue("assets", out assets) && assets is System.Collections.IEnumerable assetList)
                {
                    foreach (object item in assetList)
                    {
                        var asset = item as Dictionary<string, object>;
                        if (asset == null) continue;
                        object name, url, id;
                        asset.TryGetValue("name", out name);
                        asset.TryGetValue("browser_download_url", out url);
                        asset.TryGetValue("id", out id);
                        if (name != null && Convert.ToString(name).EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            result.RemoteAssetName = Convert.ToString(name);
                            result.RemoteAssetUrl = Convert.ToString(url);
                            result.RemoteAssetId = id != null && long.TryParse(Convert.ToString(id), out var aid) ? aid : 0;
                            break;
                        }
                    }
                }
                return result;
            }
            catch
            {
                return null;
            }
        }

        // 云端版本号是否高于当前版本。
        public static bool IsRemoteNewer(SelfUpdateResult remote)
        {
            if (remote == null || string.IsNullOrWhiteSpace(remote.RemoteTag)) return false;
            return CompareVer(ParseVersion(remote.RemoteTag), ParseVersion(AppVersion.Number)) > 0;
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

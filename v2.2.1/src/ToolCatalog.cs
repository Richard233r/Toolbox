using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

namespace Toolbox
{
    // 主页上的一个工具入口：自带 ico、可选云端仓库、默认本地 exe 路径，
    // 以及启动后拉取的远端最新 Release 信息。
    public sealed class ToolInfo
    {
        public string Key;
        public string Name;
        public string IconFile;
        public string Repo;            // owner/name，空字符串表示暂无云端仓库
        public bool IsPrivate;         // 私有仓库：游客（无本机凭据）无法访问
        public string DefaultExe;
        public string CustomExe = "";   // 设置里覆盖的本地 exe 路径

        public string LatestTag = "";
        public string DownloadUrl = "";
        public string AssetName = "";   // Release 附件原始文件名
        public long AssetId;            // Release 附件在 GitHub 上的资源 id（私有仓库鉴权下载用）
        public bool LocalExists;
        public bool IsDownloading;
        public volatile bool CancelRequested; // 下载中请求取消，后台循环协作式检查
        public double DownloadProgress; // 0–100
        public int[] LocalVersion;      // 本地成品文件名解析出的三段版本号
        public bool UpdateAvailable;    // 本地已装且云端版本更高，可更新
        public bool PendingRestart;     // 附件刚下载完成，待点击「重启」刷新后再识别本地
        public bool SessionDownloaded;  // 本次会话内已下载完成：游客视图据此显示「打开」，不读取历史包/本机预装

        // 活跃下载请求追踪：取消时主动 Abort，中断阻塞在 GetResponse/Read 的网络 IO，避免等待超时。
        private readonly object _reqGate = new object();
        private readonly System.Collections.Generic.List<HttpWebRequest> _activeRequests = new System.Collections.Generic.List<HttpWebRequest>();

        internal void RegisterRequest(HttpWebRequest request)
        {
            if (request == null) return;
            lock (_reqGate) { _activeRequests.Add(request); }
        }

        internal void UnregisterRequest(HttpWebRequest request)
        {
            if (request == null) return;
            lock (_reqGate) { _activeRequests.Remove(request); }
        }

        internal void AbortRequests()
        {
            lock (_reqGate)
            {
                foreach (var r in _activeRequests)
                {
                    try { r.Abort(); } catch { }
                }
                _activeRequests.Clear();
            }
        }

        // 方式2：方式1（自定义/默认/Downloads 附件名路径）未命中时，本机全局搜索得到的最新成品路径。
        public string ScannedExe = "";
        // 持久化记录的上次下载成品路径：下载成功后写入设置，重启后据此优先识别已下载版本。
        public string PersistedExe = "";
        // 家族匹配：文件名需包含 IncludeKeywords 中任一词，且不含 ExcludeKeywords 中任一词。
        public string[] IncludeKeywords;
        public string[] ExcludeKeywords;
        // 额外扫描根目录：默认只扫描用户主目录，位于其他磁盘的工程输出（如 D:\ 下的工具箱 dist）需显式加入。
        public string[] SearchRoots;

        // 内置下载统一落到用户 Downloads 目录，附件名沿用 Release 原名。
        public string LocalExePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", AssetName); }
        }

        public string EffectiveExe
        {
            get
            {
                // 1. 用户在设置里显式覆盖的路径最高优先，不被其他候选顶替。
                if (!string.IsNullOrWhiteSpace(CustomExe) && File.Exists(CustomExe)) return CustomExe;
                // 2. 默认路径、Downloads 下载区与全局扫描候选一并按文件名版本号取最新；
                //    版本相同取修改时间最新，避免硬编码的旧默认路径锁死本机更新版。
                string best = null;
                int[] bestVer = null;
                DateTime bestTime = DateTime.MinValue;
                foreach (var cand in new[] { DefaultExe, PersistedExe, LocalExePath, DownloadedFamilyExe(), ScannedExe })
                {
                    if (string.IsNullOrWhiteSpace(cand) || !File.Exists(cand)) continue;
                    var ver = ToolCatalog.ParseVersion(Path.GetFileName(cand));
                    DateTime time;
                    try { time = File.GetLastWriteTime(cand); } catch { time = DateTime.MinValue; }
                    if (best == null || ToolCatalog.CompareVer(ver, bestVer) > 0
                        || (ToolCatalog.CompareVer(ver, bestVer) == 0 && time > bestTime))
                    { best = cand; bestVer = ver; bestTime = time; }
                }
                return best ?? "";
            }
        }

        // 游客视图只采信 Downloads 内已下载的成品（持久化记录 / 附件名路径 / Downloads 家族扫描），
        // 不采信本机预装的默认路径、设置覆盖路径与全局递归扫描，模拟一台只下载过公开包的新电脑。
        public string GuestExe
        {
            get
            {
                string best = null;
                int[] bestVer = null;
                foreach (var cand in new[] { PersistedExe, LocalExePath, DownloadedFamilyExe() })
                {
                    if (string.IsNullOrWhiteSpace(cand) || !File.Exists(cand)) continue;
                    var ver = ToolCatalog.ParseVersion(Path.GetFileName(cand));
                    if (best == null || ToolCatalog.CompareVer(ver, bestVer) > 0) { best = cand; bestVer = ver; }
                }
                return best ?? "";
            }
        }

        // 点击「打开」时使用的成品路径：游客视图只认本次会话下载落盘的包，不采信本机预装与设置覆盖。
        public string OpenExe(bool guest)
        {
            if (guest)
            {
                if (!string.IsNullOrWhiteSpace(LocalExePath) && File.Exists(LocalExePath)) return LocalExePath;
                return GuestExe;
            }
            return EffectiveExe;
        }

        // 扫描 Downloads 目录顶层中属于本工具家族的 exe（兼容中英文附件名），按版本号取最高。
        private string DownloadedFamilyExe()
        {
            try
            {
                string dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                dir = Path.Combine(dir, "Downloads");
                if (!Directory.Exists(dir)) return "";
                string best = null; int[] bestVer = null;
                foreach (string file in Directory.GetFiles(dir, "*.exe"))
                {
                    if (!ToolCatalog.Matches(this, Path.GetFileName(file))) continue;
                    var ver = ToolCatalog.ParseVersion(Path.GetFileName(file));
                    if (best == null || ToolCatalog.CompareVer(ver, bestVer) > 0) { best = file; bestVer = ver; }
                }
                return best ?? "";
            }
            catch { return ""; }
        }
        public bool HasRemoteRelease { get { return LatestTag.Length > 0; } }
    }

    public static class ToolCatalog
    {
        public static List<ToolInfo> Build()
        {
            return new List<ToolInfo>
            {
                new ToolInfo
                {
                    Key = "translate",
                    Name = "翻译工具箱",
                    IconFile = "translate.ico",
                    Repo = "Richard233r/TranslateModBox",
                    IsPrivate = true,
                    DefaultExe = @"C:\Users\liang\Doubao\chats\2026-12-04\new-chat-1\翻译工具箱-v36.exe",
                    IncludeKeywords = new[] { "翻译工具箱", "TranslationToolbox" },
                    ExcludeKeywords = new[] { "辅助" }
                },
                new ToolInfo
                {
                    Key = "enshrouded",
                    Name = "雾锁王国工具箱",
                    IconFile = "enshrouded.ico",
                    Repo = "Richard233r/EnshroudedToolbox",
                    DefaultExe = @"C:\Users\liang\Doubao\chats\2026-12-05\new-chat-3\UI模板-v2-src\dist\雾锁王国工具箱 1.0.5\雾锁王国工具箱 1.0.5.exe",
                    IncludeKeywords = new[] { "雾锁王国工具箱", "EnshroudedToolbox" },
                    ExcludeKeywords = Array.Empty<string>()
                },
                new ToolInfo
                {
                    Key = "factory",
                    Name = "万物工厂工具箱",
                    IconFile = "factory.ico",
                    Repo = "Richard233r/FakutoriTools",
                    DefaultExe = @"C:\Users\liang\Doubao\chats\2026-12-14\new-chat-6\UI-Template\dist\万物工厂工具箱 v10\万物工厂工具箱 v10.exe",
                    IncludeKeywords = new[] { "万物工厂工具箱", "FakutoriTools" },
                    ExcludeKeywords = Array.Empty<string>()
                },
                new ToolInfo
                {
                    Key = "items",
                    Name = "物品查看器",
                    IconFile = "items.ico",
                    Repo = "Richard233r/SOTFItemsItools",
                    DefaultExe = @"C:\Users\liang\Documents\Codex\2026-11-12\new-chat\outputs\打包输出\物品查看器-v23-独立版\物品查看器-v23.exe",
                    IncludeKeywords = new[] { "物品查看器", "ItemViewer" },
                    ExcludeKeywords = Array.Empty<string>()
                },
                new ToolInfo
                {
                    Key = "uitemplate",
                    Name = "UI模板",
                    IconFile = "uitemplate.ico",
                    Repo = "Richard233r/UI-Template",
                    DefaultExe = @"D:\UI模板项目\exe\UI模板-v2.0.1.exe",
                    IncludeKeywords = new[] { "UI-Template", "UI模板" },
                    ExcludeKeywords = new[] { "BetterGI" }
                },
                new ToolInfo
                {
                    Key = "savemanager",
                    Name = "万物工厂存档管理器",
                    IconFile = "savemanager.ico",
                    Repo = "Richard233r/FakutoriSaveManager",
                    DefaultExe = @"D:\万物工厂\FakutoriSaveManager\dist\万物工厂存档管理器-v1.0.0-独立版\万物工厂存档管理器.exe",
                    IncludeKeywords = new[] { "存档管理器", "FakutoriSaveManager" },
                    ExcludeKeywords = Array.Empty<string>()
                },
                new ToolInfo
                {
                    Key = "ldoe",
                    Name = "地球末日存档工具箱",
                    IconFile = "ldoe.ico",
                    Repo = "Richard233r/LdoeSaveToolbox",
                    IsPrivate = true,
                    DefaultExe = @"D:\地球末日存档工具箱\dist\地球末日存档工具箱-22.4-独立版\地球末日存档工具箱-22.4.exe",
                    IncludeKeywords = new[] { "地球末日存档工具箱", "LdoeSaveToolbox" },
                    ExcludeKeywords = Array.Empty<string>(),
                    SearchRoots = new[] { @"D:\地球末日存档工具箱" }
                }
            };
        }

        public static BitmapFrame LoadIcon(string iconFile)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Tools." + iconFile))
            {
                if (stream == null) return null;
                // ico 内含多套尺寸帧；直接取首帧会拿到 16×16 小图，拉伸到卡片头像就发虚。
                // 解码后选取面积最大的高清帧，OnLoad 把像素读入内存，关闭流后仍可使用。
                var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                if (decoder.Frames.Count == 0) return null;
                BitmapFrame best = decoder.Frames[0];
                int bestArea = best.PixelWidth * best.PixelHeight;
                foreach (BitmapFrame frame in decoder.Frames)
                {
                    int area = frame.PixelWidth * frame.PixelHeight;
                    if (area > bestArea) { best = frame; bestArea = area; }
                }
                return best;
            }
        }

        public static void RefreshLocal(ToolInfo tool, bool guest)
        {
            if (guest)
            {
                // 游客视图不读取历史包与本机预装：仅当本次会话内下载完成才视为已装。
                tool.LocalExists = tool.SessionDownloaded;
                string eff = tool.GuestExe;
                tool.LocalVersion = tool.LocalExists && File.Exists(eff) ? ParseVersion(Path.GetFileName(eff)) : new[] { 0, 0, 0 };
                return;
            }
            string effAll = tool.EffectiveExe;
            tool.LocalExists = File.Exists(effAll);
            tool.LocalVersion = tool.LocalExists ? ParseVersion(Path.GetFileName(effAll)) : new[] { 0, 0, 0 };
        }

        // 本地已装且云端 Release 版本更高时判定为可更新；文件名解析不到版本号时保守视为一致。
        public static void EvaluateUpdate(ToolInfo tool, bool guest)
        {
            tool.UpdateAvailable = false;
            // 远端附件名、持久化下载路径在 CheckRemote 之后才确定；用最新候选重算本地版本号，
            // 避免沿用远端解析前按旧默认路径算出来的 LocalVersion，导致刚下载的新包仍被误判可更新。
            // LocalExists 由 RefreshLocal/SearchLocal 设定，这里不覆盖（自检模拟状态也依赖它）。
            string eff = guest ? tool.GuestExe : tool.EffectiveExe;
            tool.LocalVersion = File.Exists(eff) ? ParseVersion(Path.GetFileName(eff)) : new[] { 0, 0, 0 };
            if (!tool.LocalExists || !tool.HasRemoteRelease) return;
            if (tool.LocalVersion == null) tool.LocalVersion = new[] { 0, 0, 0 };
            bool localParsed = !(tool.LocalVersion[0] == 0 && tool.LocalVersion[1] == 0 && tool.LocalVersion[2] == 0);
            if (!localParsed) return;
            int[] remote = ParseVersion(tool.LatestTag);
            if (CompareVer(tool.LocalVersion, remote) < 0) tool.UpdateAvailable = true;
        }

        // 方式2：方式1（自定义/默认/Downloads 附件名路径）未命中时，递归用户主目录找家族同名 exe，
        // 取文件名版本号最新的成品；扫描跳过 AppData、源码 bin、work 临时验证等开发中间目录。
        public static void SearchLocal(ToolInfo tool, bool guest)
        {
            tool.ScannedExe = "";
            // 游客视图不递归扫描本机；仅采信本次会话内已下载完成的成品。
            if (guest) { tool.LocalExists = tool.SessionDownloaded; return; }
            // 无论方式1（默认/覆盖/Downloads）是否命中都跑扫描：扫描结果参与版本号比较，
            // 避免硬编码的旧默认路径锁死本机更新版。扫描跳过开发中间目录。
            try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "search-diag.txt"), "ENTER " + tool.Key + "\r\n"); } catch { }
            try
            {
                string root = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                var roots = new List<string>();
                if (!string.IsNullOrWhiteSpace(root) && Directory.Exists(root)) roots.Add(root);
                if (tool.SearchRoots != null)
                {
                    foreach (string extra in tool.SearchRoots)
                    {
                        if (string.IsNullOrWhiteSpace(extra) || !Directory.Exists(extra)) continue;
                        if (!roots.Exists(r => string.Equals(r, extra, StringComparison.OrdinalIgnoreCase))) roots.Add(extra);
                    }
                }
                string best = null;
                int[] bestVer = null;
                DateTime bestTime = DateTime.MinValue;
                // 与远端最新 Release 版本一致的本地包优先；没有命中时再按版本号取最新兜底。
                string bestMatch = null;
                int[] bestMatchVer = null;
                DateTime bestMatchTime = DateTime.MinValue;
                bool hasTag = !string.IsNullOrWhiteSpace(tool.LatestTag);
                int[] tagVer = hasTag ? ParseVersion(tool.LatestTag) : null;
                int total = 0; var hits = new List<string>();
                foreach (string scanRoot in roots)
                foreach (string file in EnumerateExes(scanRoot))
                {
                    total++;
                    string name = Path.GetFileName(file);
                    if (!Matches(tool, name)) continue;
                    hits.Add(file);
                    int[] ver = ParseVersion(name);
                    DateTime time;
                    try { time = File.GetLastWriteTime(file); } catch { time = DateTime.MinValue; }
                    bool matchesTag = hasTag && CompareVer(ver, tagVer) == 0;
                    if (matchesTag)
                    {
                        if (bestMatch == null || CompareVer(ver, bestMatchVer) > 0 || (CompareVer(ver, bestMatchVer) == 0 && time > bestMatchTime))
                        {
                            bestMatch = file; bestMatchVer = ver; bestMatchTime = time;
                        }
                    }
                    else if (best == null || CompareVer(ver, bestVer) > 0 || (CompareVer(ver, bestVer) == 0 && time > bestTime))
                    {
                        best = file; bestVer = ver; bestTime = time;
                    }
                }
                tool.ScannedExe = bestMatch ?? best ?? "";
                tool.LocalExists = File.Exists(tool.EffectiveExe);
                try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "search-diag.txt"), tool.Key + " root=" + string.Join(";", roots) + " total=" + total + " hits=" + hits.Count + " best=[" + best + "]\r\n" + string.Join("\r\n", hits) + "\r\n"); } catch { }
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "search-diag.txt"), tool.Key + " EX " + ex.GetType().Name + ": " + ex.Message + "\r\n" + ex.StackTrace + "\r\n"); } catch { }
            }
        }

        // 手动剪枝递归：跳过噪声目录，避免遍历系统缓存与开发中间产物。
        private static IEnumerable<string> EnumerateExes(string root)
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
                    if (IsNoiseDir(Path.GetFileName(d))) continue;
                    // 跳过 junction/符号链接等重分析点，避免沿联接目录形成递归环。
                    try { if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                    stack.Push(d);
                }
            }
        }

        private static readonly HashSet<string> NoiseDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "appdata", "work", "bin", "obj", "_build_staging", "staging", "源码", "src",
            "临时", "temp", "verify", "verification", "debug", "style", ".git", "node_modules", "packages"
        };
        private static bool IsNoiseDir(string segment)
        {
            if (NoiseDirs.Contains(segment)) return true;
            return segment.IndexOf("verify", StringComparison.OrdinalIgnoreCase) >= 0
                || segment.IndexOf("check", StringComparison.OrdinalIgnoreCase) >= 0
                || segment.IndexOf("debug", StringComparison.OrdinalIgnoreCase) >= 0
                || segment.IndexOf("style", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal static bool Matches(ToolInfo tool, string fileName)
        {
            if (!fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return false;
            bool include = tool.IncludeKeywords == null || tool.IncludeKeywords.Length == 0
                || Array.Exists(tool.IncludeKeywords, k => fileName.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
            if (!include) return false;
            if (tool.ExcludeKeywords != null && Array.Exists(tool.ExcludeKeywords, k => fileName.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)) return false;
            return true;
        }

        // 从文件名提取 vXX / vX.Y.Z / X.Y.Z 版本号，解析为三段整数；无版本号按 0.0.0。
        public static int[] ParseVersion(string fileName)
        {
            var m = Regex.Match(fileName, @"[vV]?(\d+)(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return new[] { 0, 0, 0 };
            int a = int.TryParse(m.Groups[1].Value, out var g1) ? g1 : 0;
            int b = m.Groups[2].Success && int.TryParse(m.Groups[2].Value, out var g2) ? g2 : 0;
            int c = m.Groups[3].Success && int.TryParse(m.Groups[3].Value, out var g3) ? g3 : 0;
            return new[] { a, b, c };
        }

        public static int CompareVer(int[] x, int[] y)
        {
            if (y == null) return 1;
            for (int i = 0; i < 3; i++) { if (x[i] != y[i]) return x[i].CompareTo(y[i]); }
            return 0;
        }

        // 后台把 Release 附件下载到 Downloads 目录；先写 .part 临时文件，完成后改名。
        // 支持 Range 的 CDN 走多段并行叠加带宽，每段失败自动重试；不支持时退化为单连接流式。
        // onProgress 回调 0–100 百分比，在后台线程触发，调用方需自行封送到 UI 线程。
        public static void Download(ToolInfo tool, bool guest, Action<double> onProgress)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            string target = tool.LocalExePath;
            string part = target + ".part";
            Directory.CreateDirectory(Path.GetDirectoryName(target));

            string url = ResolveUrl(tool, guest);
            long total;
            bool rangeOk;
            if (tool.CancelRequested) throw new OperationCanceledException();
            total = ProbeLength(url, tool, guest, out rangeOk);

            try
            {
                if (total > 0 && rangeOk)
                    DownloadParallel(tool, guest, url, part, total, onProgress);
                else
                    DownloadSingle(tool, guest, url, part, total, onProgress);
            }
            catch (OperationCanceledException)
            {
                // 取消：清理半成品临时文件，不改名落盘，异常冒泡给调用方。
                try { if (File.Exists(part)) File.Delete(part); } catch { }
                throw;
            }
            catch (Exception)
            {
                // 非取消的下载失败：清理半成品临时文件，避免残留损坏包。
                try { if (File.Exists(part)) File.Delete(part); } catch { }
                // 取消导致的 Abort/网络中断在探测或各段阶段都会走到这里，按取消处理，不报网络错误。
                if (tool.CancelRequested) throw new OperationCanceledException();
                throw;
            }

            if (File.Exists(target)) File.Delete(target);
            File.Move(part, target);
        }

        // 私有仓库的网页直链（releases/download）不接受 token 换取签名 CDN 地址，
        // 必须走官方 releases/assets/{id} API 端点并带鉴权；公开仓库沿用网页直链匿名下载。
        private static string ResolveUrl(ToolInfo tool, bool guest)
        {
            // 公开与私有统一走 assets API 端点：首跳落在可达的 api.github.com，绕开被阻断的 github.com 下载直链首跳。
            if (tool.AssetId > 0)
                return "https://api.github.com/repos/" + tool.Repo + "/releases/assets/" + tool.AssetId;
            return tool.DownloadUrl;
        }

        private static HttpWebRequest CreateRequest(string url, ToolInfo tool, bool guest)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "toolbox";
            // 显式跟随系统代理（含 Clash 等系统级代理），不绕过代理。
            request.Proxy = WebRequest.DefaultWebProxy;
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            request.KeepAlive = true;
            // assets 端点：附带本机凭据（对公开仓库无害，且避开匿名 API 限额），并以二进制流接受附件。
            if (url.Contains("/releases/assets/"))
            {
                string token = ReadCredentialToken();
                if (!string.IsNullOrEmpty(token)) request.Headers["Authorization"] = "token " + token;
                request.Accept = "application/octet-stream";
            }
            return request;
        }

        // 发一个 bytes=0-0 的探测请求，从 Content-Range 解析总长度，并确认服务端是否返回 206（支持分段）。
        private static long ProbeLength(string url, ToolInfo tool, bool guest, out bool rangeOk)
        {
            rangeOk = false;
            if (tool.CancelRequested) throw new OperationCanceledException();
            var request = CreateRequest(url, tool, guest);
            request.AddRange(0, 0);
            tool.RegisterRequest(request);
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.StatusCode == HttpStatusCode.PartialContent)
                    {
                        string contentRange = response.Headers["Content-Range"];
                        if (!string.IsNullOrEmpty(contentRange))
                        {
                            int slash = contentRange.LastIndexOf('/');
                            if (slash >= 0)
                            {
                                long total;
                                if (long.TryParse(contentRange.Substring(slash + 1).Trim(), out total) && total > 0)
                                {
                                    rangeOk = true;
                                    return total;
                                }
                            }
                        }
                    }
                    return response.ContentLength;
                }
            }
            finally { tool.UnregisterRequest(request); }
        }

        // 多段并行：按每段约 2MB 切分，段数上限 8；预分配文件后各段写入各自偏移区间。
        private static void DownloadParallel(ToolInfo tool, bool guest, string url, string part, long total, Action<double> onProgress)
        {
            if (tool.CancelRequested) throw new OperationCanceledException();
            int segments = (int)Math.Min(8, Math.Max(1, (long)Math.Ceiling(total / (2.0 * 1024 * 1024))));
            long segSize = total / segments;
            var downloaded = new long[1];
            var gate = new object();
            Exception error = null;

            var tasks = new System.Threading.Tasks.Task[segments];
            for (int i = 0; i < segments; i++)
            {
                long start = i * segSize;
                long end = (i == segments - 1) ? total - 1 : (start + segSize - 1);
                long segStart = start;
                long segEnd = end;
                tasks[i] = System.Threading.Tasks.Task.Run(delegate
                {
                    try { DownloadSegment(tool, guest, url, segStart, segEnd, part, gate, downloaded, total, onProgress); }
                    catch (OperationCanceledException) { lock (gate) { tool.CancelRequested = true; } }
                    catch (Exception ex) { lock (gate) { if (error == null) error = ex; } }
                });
            }
            System.Threading.Tasks.Task.WaitAll(tasks);
            if (tool.CancelRequested) throw new OperationCanceledException();
            if (error != null) throw error;
            onProgress(100);
        }

        // 单个分段下载，失败重试 3 次；通过共享文件句柄定位写入对应偏移。
        private static void DownloadSegment(ToolInfo tool, bool guest, string url, long start, long end, string part, object gate, long[] downloaded, long total, Action<double> onProgress)
        {
            const int maxAttempts = 3;
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                if (tool.CancelRequested) throw new OperationCanceledException();
                var request = CreateRequest(url, tool, guest);
                request.AddRange(start, end);
                tool.RegisterRequest(request);
                try
                {
                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var source = response.GetResponseStream())
                    using (var file = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite))
                    {
                        file.SetLength(total);
                        var buffer = new byte[262144];
                        long written = 0;
                        int n;
                        while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if (tool.CancelRequested) throw new OperationCanceledException();
                            lock (gate)
                            {
                                file.Seek(start + written, SeekOrigin.Begin);
                                file.Write(buffer, 0, n);
                            }
                            written += n;
                            long done = System.Threading.Interlocked.Add(ref downloaded[0], n);
                            onProgress(total > 0 ? Math.Round((double)done / total * 100, 1) : 0);
                        }
                    }
                    return;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception)
                {
                    // 取消导致的 Abort/网络中断：直接按取消退出，不再重试。
                    if (tool.CancelRequested) throw new OperationCanceledException();
                    if (attempt == maxAttempts - 1) throw;
                    System.Threading.Thread.Sleep(300 * (attempt + 1));
                }
                finally { tool.UnregisterRequest(request); }
            }
        }

        // 兜底：服务端不支持 Range 时，单连接流式下载整文件。
        private static void DownloadSingle(ToolInfo tool, bool guest, string url, string part, long total, Action<double> onProgress)
        {
            if (tool.CancelRequested) throw new OperationCanceledException();
            var request = CreateRequest(url, tool, guest);
            tool.RegisterRequest(request);
            try
            {
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var source = response.GetResponseStream())
                using (var dest = new FileStream(part, FileMode.Create, FileAccess.Write))
                {
                    var buffer = new byte[262144];
                    long read = 0;
                    int n;
                    while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (tool.CancelRequested) throw new OperationCanceledException();
                        dest.Write(buffer, 0, n);
                        read += n;
                        onProgress(total > 0 ? Math.Round((double)read / total * 100, 1) : 0);
                    }
                }
                onProgress(100);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                if (tool.CancelRequested) throw new OperationCanceledException();
                throw;
            }
            finally { tool.UnregisterRequest(request); }
        }

        // 后台拉取该仓库最新 Release；私有仓库用本机凭据管理器里的 GitHub token。
        // 拉不到（无 Release / 网络失败 / 无凭据）时保持空状态，按钮按本地是否存在判断。
        public static void CheckRemote(ToolInfo tool, bool guest)
        {
            tool.LatestTag = "";
            tool.DownloadUrl = "";
            if (string.IsNullOrEmpty(tool.Repo)) return;
            // 游客视图下私有仓库匿名访问必然失败，直接按无 Release 处理，不发起请求。
            if (guest && tool.IsPrivate) return;
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + tool.Repo + "/releases/latest");
                request.UserAgent = "toolbox";
                request.Timeout = 15000;
                request.ReadWriteTimeout = 15000;
                // 公开仓库在游客视图也附带本机凭据：鉴权对公开仓库无害，且可避开匿名 API 限额；
                // 私有仓库的游客视图已在上方直接返回，不会走到这里。
                string token = ReadCredentialToken();
                if (!string.IsNullOrEmpty(token)) request.Headers["Authorization"] = "token " + token;
                using (WebResponse response = request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    string json = reader.ReadToEnd();
                    ParseLatest(json, tool);
                }
            }
            catch
            {
                // 无 Release、网络不可达或鉴权失败：保留空状态。
            }
        }

        private static void ParseLatest(string json, ToolInfo tool)
        {
            if (string.IsNullOrWhiteSpace(json)) return;
            try
            {
                var serializer = new JavaScriptSerializer();
                var root = serializer.Deserialize<Dictionary<string, object>>(json);
                if (root == null) return;
                object tag;
                if (root.TryGetValue("tag_name", out tag) && tag != null) tool.LatestTag = Convert.ToString(tag).Trim();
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
                        if (url != null && name != null && Convert.ToString(name).EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            tool.DownloadUrl = Convert.ToString(url);
                            tool.AssetName = Convert.ToString(name);
                            tool.AssetId = id != null && long.TryParse(Convert.ToString(id), out var aid) ? aid : 0;
                            break;
                        }
                    }
                    // 兜底：没有按扩展名挑中，取第一个附件的下载地址。
                    if (string.IsNullOrEmpty(tool.DownloadUrl))
                    {
                        foreach (object item in assetList)
                        {
                            var asset = item as Dictionary<string, object>;
                            object url, name, id;
                            if (asset != null && asset.TryGetValue("browser_download_url", out url) && url != null)
                            {
                                tool.DownloadUrl = Convert.ToString(url);
                                if (asset.TryGetValue("name", out name) && name != null) tool.AssetName = Convert.ToString(name);
                                if (asset.TryGetValue("id", out id) && id != null && long.TryParse(Convert.ToString(id), out var aid)) tool.AssetId = aid;
                                break;
                            }
                        }
                    }
                }
            }
            catch
            {
                tool.LatestTag = "";
                tool.DownloadUrl = "";
                tool.AssetId = 0;
            }
        }

        // 从 Windows 凭据管理器读取 git 保存的 GitHub 凭据（target: git:https://github.com），
        // 凭据串格式为 "user:token"。读取不到时返回空串，不抛异常。
        public static string ReadCredentialToken()
        {
            IntPtr cred = IntPtr.Zero;
            try
            {
                if (!CredReadW("git:https://github.com", 1, 0, out cred)) return "";
                var data = (CREDENTIAL)Marshal.PtrToStructure(cred, typeof(CREDENTIAL));
                if (data.CredentialBlob == IntPtr.Zero || data.CredentialBlobSize == 0) return "";
                int bytes = (int)data.CredentialBlobSize;
                byte[] blob = new byte[bytes];
                Marshal.Copy(data.CredentialBlob, blob, 0, bytes);
                string secret = Encoding.Unicode.GetString(blob).TrimEnd('\0');
                int colon = secret.IndexOf(':');
                return colon >= 0 ? secret.Substring(colon + 1) : secret;
            }
            catch
            {
                return "";
            }
            finally
            {
                if (cred != IntPtr.Zero) CredFree(cred);
            }
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CredReadW(string target, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll")]
        private static extern void CredFree(IntPtr credential);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CREDENTIAL
        {
            public uint Flags;
            public uint Type;
            public string TargetName;
            public string Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }
    }
}


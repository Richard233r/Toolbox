using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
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
        public string DefaultExe;
        public string CustomExe = "";   // 设置里覆盖的本地 exe 路径

        public string LatestTag = "";
        public string DownloadUrl = "";
        public string AssetName = "";   // Release 附件原始文件名
        public bool LocalExists;
        public bool IsDownloading;
        public double DownloadProgress; // 0–100

        // 内置下载统一落到用户 Downloads 目录，附件名沿用 Release 原名。
        public string LocalExePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", AssetName); }
        }

        public string EffectiveExe
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(CustomExe)) return CustomExe;
                if (!string.IsNullOrWhiteSpace(DefaultExe)) return DefaultExe;
                return LocalExePath;
            }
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
                    DefaultExe = @"C:\Users\liang\Doubao\chats\2026-12-04\new-chat-1\翻译工具箱-v36.exe"
                },
                new ToolInfo
                {
                    Key = "enshrouded",
                    Name = "雾锁王国工具箱",
                    IconFile = "enshrouded.ico",
                    Repo = "Richard233r/EnshroudedToolbox",
                    DefaultExe = @"C:\Users\liang\Doubao\chats\2026-12-05\new-chat-3\UI模板-v2-src\dist\雾锁王国工具箱 1.0.5\雾锁王国工具箱 1.0.5.exe"
                },
                new ToolInfo
                {
                    Key = "factory",
                    Name = "万物工厂工具箱",
                    IconFile = "factory.ico",
                    Repo = "",
                    DefaultExe = @"C:\Users\liang\Doubao\chats\2026-12-14\new-chat-6\UI-Template\dist\万物工厂工具箱 v10\万物工厂工具箱 v10.exe"
                },
                new ToolInfo
                {
                    Key = "items",
                    Name = "物品查看器",
                    IconFile = "items.ico",
                    Repo = "Richard233r/SOTFItemsItools",
                    DefaultExe = @"C:\Users\liang\Documents\Codex\2026-11-12\new-chat\outputs\打包输出\物品查看器-v22-独立版\物品查看器.exe"
                },
                new ToolInfo
                {
                    Key = "uitemplate",
                    Name = "UI模板",
                    IconFile = "uitemplate.ico",
                    Repo = "Richard233r/UI-Template",
                    DefaultExe = @"D:\UI模板项目\exe\UI模板-v2.0.0.exe"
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

        public static void RefreshLocal(ToolInfo tool)
        {
            tool.LocalExists = File.Exists(tool.EffectiveExe);
        }

        // 后台把 Release 附件流式下载到 Downloads 目录；先写 .part 临时文件，完成后改名。
        // onProgress 回调 0–100 百分比，在后台线程触发，调用方需自行封送到 UI 线程。
        public static void Download(ToolInfo tool, Action<double> onProgress)
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            var request = (HttpWebRequest)WebRequest.Create(tool.DownloadUrl);
            request.UserAgent = "toolbox";
            request.Timeout = 30000;
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var source = response.GetResponseStream())
            {
                long total = response.ContentLength;
                string target = tool.LocalExePath;
                string part = target + ".part";
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                using (var dest = new FileStream(part, FileMode.Create, FileAccess.Write))
                {
                    var buffer = new byte[81920];
                    long read = 0;
                    int n;
                    while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        dest.Write(buffer, 0, n);
                        read += n;
                        onProgress(total > 0 ? Math.Round((double)read / total * 100, 1) : 0);
                    }
                }
                if (File.Exists(target)) File.Delete(target);
                File.Move(part, target);
            }
        }

        // 后台拉取该仓库最新 Release；私有仓库用本机凭据管理器里的 GitHub token。
        // 拉不到（无 Release / 网络失败 / 无凭据）时保持空状态，按钮按本地是否存在判断。
        public static void CheckRemote(ToolInfo tool)
        {
            tool.LatestTag = "";
            tool.DownloadUrl = "";
            if (string.IsNullOrEmpty(tool.Repo)) return;
            try
            {
                ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
                var request = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + tool.Repo + "/releases/latest");
                request.UserAgent = "toolbox";
                request.Timeout = 15000;
                request.ReadWriteTimeout = 15000;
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
                        object name, url;
                        asset.TryGetValue("name", out name);
                        asset.TryGetValue("browser_download_url", out url);
                        if (url != null && name != null && Convert.ToString(name).EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            tool.DownloadUrl = Convert.ToString(url);
                            tool.AssetName = Convert.ToString(name);
                            break;
                        }
                    }
                    // 兜底：没有按扩展名挑中，取第一个附件的下载地址。
                    if (string.IsNullOrEmpty(tool.DownloadUrl))
                    {
                        foreach (object item in assetList)
                        {
                            var asset = item as Dictionary<string, object>;
                            object url, name;
                            if (asset != null && asset.TryGetValue("browser_download_url", out url) && url != null)
                            {
                                tool.DownloadUrl = Convert.ToString(url);
                                if (asset.TryGetValue("name", out name) && name != null) tool.AssetName = Convert.ToString(name);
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
            }
        }

        // 从 Windows 凭据管理器读取 git 保存的 GitHub 凭据（target: git:https://github.com），
        // 凭据串格式为 "user:token"。读取不到时返回空串，不抛异常。
        private static string ReadCredentialToken()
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

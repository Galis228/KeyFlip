// KeyFlip — обновление через GitHub Releases.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace KeyFlip
{
    class ReleaseInfo
    {
        public Version Version;
        public string Tag, Notes, DownloadUrl, PageUrl;
    }

    static class Updater
    {
        public const string Repo = "Galis228/KeyFlip";
        public const string AssetName = "KeyFlip.exe";
        public static string RepoUrl { get { return "https://github.com/" + Repo; } }

        public static Version Current { get { return Assembly.GetExecutingAssembly().GetName().Version; } }
        public static string CurrentText { get { var v = Current; return v.Major + "." + v.Minor + "." + v.Build; } }

        static Updater()
        {
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288; }
            catch { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; }
        }

        static Version ParseTag(string tag)
        {
            string t = tag.Trim().TrimStart('v', 'V');
            int dash = t.IndexOf('-');
            if (dash > 0) t = t.Substring(0, dash);
            Version v;
            if (!Version.TryParse(t, out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(v.Build, 0), 0);
        }

        /// <summary>
        /// Последний релиз на GitHub (бросает исключение при ошибке сети).
        /// Версию узнаём по редиректу github.com/…/releases/latest — у него нет лимита
        /// в 60 запросов в час, как у api.github.com. API нужен только для описания изменений.
        /// </summary>
        public static ReleaseInfo Latest()
        {
            var req = (HttpWebRequest)WebRequest.Create(RepoUrl + "/releases/latest");
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) KeyFlip-Updater";
            req.AllowAutoRedirect = false;
            req.Method = "HEAD";
            req.Timeout = 15000;
            string location;
            using (var resp = GetResponse(req)) location = resp.Headers["Location"] ?? "";
            int i = location.IndexOf("/releases/tag/", StringComparison.OrdinalIgnoreCase);
            if (i < 0) throw new Exception("на GitHub пока нет релизов");
            var r = new ReleaseInfo();
            r.Tag = Uri.UnescapeDataString(location.Substring(i + "/releases/tag/".Length).Trim('/'));
            r.Version = ParseTag(r.Tag);
            r.PageUrl = RepoUrl + "/releases/tag/" + r.Tag;
            r.DownloadUrl = RepoUrl + "/releases/download/" + r.Tag + "/" + AssetName;
            r.Notes = "";
            if (IsNewer(r))
            {
                try { r.Notes = Notes(r.Tag); } catch { }   // необязательно: при лимите API просто без описания
            }
            return r;
        }

        static string Notes(string tag)
        {
            var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + Repo + "/releases/tags/" + Uri.EscapeDataString(tag));
            req.UserAgent = "KeyFlip-Updater";
            req.Accept = "application/vnd.github+json";
            req.Timeout = 10000;
            using (var resp = req.GetResponse())
            using (var rd = new StreamReader(resp.GetResponseStream()))
            {
                var d = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(rd.ReadToEnd());
                return d.ContainsKey("body") ? Convert.ToString(d["body"]) : "";
            }
        }

        /// <summary>GetResponse, который не считает редирект 3xx ошибкой.</summary>
        static HttpWebResponse GetResponse(HttpWebRequest req)
        {
            try { return (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                var resp = ex.Response as HttpWebResponse;
                if (resp != null && (int)resp.StatusCode >= 300 && (int)resp.StatusCode < 400) return resp;
                if (resp != null) throw new Exception("GitHub ответил " + (int)resp.StatusCode + " " + resp.StatusDescription);
                throw;
            }
        }

        public static bool IsNewer(ReleaseInfo r)
        {
            var c = Current;
            return r != null && r.Version != null && r.Version > new Version(c.Major, c.Minor, Math.Max(c.Build, 0), 0);
        }

        /// <summary>Скачивает новую версию, подменяет exe и перезапускает программу.</summary>
        public static void Install(ReleaseInfo r, Action<int> progress)
        {
            if (string.IsNullOrEmpty(r.DownloadUrl)) throw new Exception("В релизе нет файла " + AssetName);
            string exe = Application.ExecutablePath;
            string tmp = exe + ".new", old = exe + ".old";
            if (File.Exists(tmp)) File.Delete(tmp);

            var req = (HttpWebRequest)WebRequest.Create(r.DownloadUrl);
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) KeyFlip-Updater";
            req.Timeout = 30000;
            using (var resp = req.GetResponse())
            using (var src = resp.GetResponseStream())
            using (var dst = File.Create(tmp))
            {
                long total = resp.ContentLength, done = 0;
                var buf = new byte[65536]; int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    dst.Write(buf, 0, n); done += n;
                    if (progress != null && total > 0) progress((int)(done * 100 / total));
                }
            }

            var head = new byte[2];
            using (var f = File.OpenRead(tmp)) f.Read(head, 0, 2);
            if (new FileInfo(tmp).Length < 20000 || head[0] != 'M' || head[1] != 'Z')
            { File.Delete(tmp); throw new Exception("Скачанный файл повреждён"); }

            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);           // запущенный exe можно переименовать
            try { File.Move(tmp, exe); }
            catch { File.Move(old, exe); throw; }

            Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = false });
        }

        /// <summary>Удаляет exe предыдущей версии после обновления.</summary>
        public static void Cleanup()
        {
            string old = Application.ExecutablePath + ".old";
            for (int i = 0; i < 20 && File.Exists(old); i++)
            {
                try { File.Delete(old); } catch { System.Threading.Thread.Sleep(250); }
            }
        }
    }
}

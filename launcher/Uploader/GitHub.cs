// GitHub-Zugriff des Upload-Werkzeugs: letztes Release lesen, neues Release anlegen, Dateien hochladen.
// Der Schlüssel (Fine-grained Token, nur Repo CompleteCompany, Recht "Contents: Read and write") wird mit
// Windows-DPAPI verschlüsselt nur für den angemeldeten Windows-Benutzer gespeichert.

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LethalFlowLauncher
{
    public sealed class GitHub
    {
        public const string Owner = "dasGrueneD";
        public const string Repo = "CompleteCompany";
        public static string ReleaseDownloadBase(string tag) => $"https://github.com/{Owner}/{Repo}/releases/download/{tag}/";

        private static readonly string TokenFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LethalFlow-Upload", "token.bin");
        private readonly HttpClient http;

        static GitHub() { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }

        public GitHub(string token)
        {
            http = new HttpClient { Timeout = TimeSpan.FromHours(2) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("LethalFlowUploader/0.1");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            http.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
            if (token != null) http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        // ---------- Token ----------

        public static void SaveToken(string token)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TokenFile));
            File.WriteAllBytes(TokenFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(token.Trim()), null, DataProtectionScope.CurrentUser));
        }

        public static string LoadToken()
        {
            try { return File.Exists(TokenFile) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(TokenFile), null, DataProtectionScope.CurrentUser)) : null; }
            catch { return null; }
        }

        // ---------- Feedback-Kanal (Discord-Webhook), gleich geschützt wie der Token ----------

        private static readonly string HookFile = Path.Combine(Path.GetDirectoryName(TokenFile), "feedback.bin");

        /// <summary>Leer = Feedback ausgeschaltet.</summary>
        public static void SaveHook(string url)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(HookFile));
            File.WriteAllBytes(HookFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(url), null, DataProtectionScope.CurrentUser));
        }

        /// <summary>null = auf diesem PC noch nie eingetragen, "" = ausgeschaltet.</summary>
        public static string LoadHook()
        {
            try { return File.Exists(HookFile) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(HookFile), null, DataProtectionScope.CurrentUser)) : null; }
            catch { return null; }
        }

        // ---------- Lesen ----------

        /// <summary>version.json des neuesten (nicht Test-)Releases, null wenn es noch keins gibt.</summary>
        public async Task<ReleaseManifest> LatestManifestAsync(CancellationToken ct)
        {
            using (var r = await http.GetAsync($"https://github.com/{Owner}/{Repo}/releases/latest/download/version.json", ct))
            {
                if (r.StatusCode == HttpStatusCode.NotFound) return null;
                r.EnsureSuccessStatusCode();
                return ReleaseManifest.Parse(await r.Content.ReadAsStringAsync());
            }
        }

        public async Task CheckTokenAsync(CancellationToken ct)
        {
            using (var r = await http.GetAsync($"https://api.github.com/repos/{Owner}/{Repo}", ct))
            {
                string body = await r.Content.ReadAsStringAsync();
                if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"GitHub lehnt den Schlüssel ab ({(int)r.StatusCode}).");
            }
            // Bei Fine-grained Tokens zeigt "permissions.push" die Rolle des Kontos, nicht das Recht des Tokens.
            // Darum ein absichtlich unvollständiger Release-Aufruf: 422 = Recht vorhanden (nur Angaben fehlen), 403 = Recht fehlt.
            using (var r = await http.PostAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases", new StringContent("{}", Encoding.UTF8, "application/json"), ct))
            {
                if (r.StatusCode == (HttpStatusCode)403 || r.StatusCode == HttpStatusCode.NotFound)
                    throw new InvalidOperationException("Der Schlüssel darf in CompleteCompany keine Releases anlegen. Bitte beim Token unter „Repository permissions“ „Contents“ auf „Read and write“ stellen.");
                if (r.IsSuccessStatusCode)
                    throw new InvalidOperationException("Unerwartet wurde ein leeres Release angelegt. Bitte auf GitHub unter Releases löschen.");
            }
        }

        /// <summary>Gibt es schon ein Release mit diesem Tag (z. B. v1.2.2 bei einem reinen Launcher-Update)?</summary>
        public async Task<bool> TagExistsAsync(string tag, CancellationToken ct)
        {
            using (var r = await http.GetAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases/tags/{Uri.EscapeDataString(tag)}", ct))
                return r.IsSuccessStatusCode;
        }

        /// <summary>Alle Releases, neueste zuerst (mit Schlüssel, also auch Entwürfe).</summary>
        public Task<System.Collections.Generic.List<GhRelease>> ListReleasesAsync(CancellationToken ct) => Releases.FetchAsync(http, ct);

        // ---------- Zurückziehen / Wiederherstellen ----------
        // Zurückgezogen = als Pre-release markiert und mit Vermerk im Namen. Die Dateien bleiben liegen, denn spätere
        // Releases verweisen evtl. auf sie und ältere Launcher dürfen die Version weiter festhalten.

        public async Task SetWithdrawnAsync(GhRelease r, bool withdraw, CancellationToken ct)
        {
            string name = withdraw ? GhRelease.WithdrawnMark + r.CleanName : r.CleanName;
            await PatchAsync(r.id, $"{{\"prerelease\":{(withdraw ? "true" : "false")},\"name\":{Q(name)}}}", ct);
            Log.Info((withdraw ? "Zurückgezogen: " : "Wiederhergestellt: ") + r.tag_name);
        }

        /// <summary>Danach das neueste aktive Release ausdrücklich als „Latest“ markieren, damit alle Launcher es bekommen.</summary>
        public async Task<GhRelease> FixLatestAsync(CancellationToken ct)
        {
            var newest = (await ListReleasesAsync(ct)).Where(x => x.IsActive).OrderByDescending(x => x.When).FirstOrDefault();
            if (newest != null) await PatchAsync(newest.id, "{\"make_latest\":\"true\"}", ct);
            return newest;
        }

        private async Task PatchAsync(long id, string json, CancellationToken ct)
        {
            var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"https://api.github.com/repos/{Owner}/{Repo}/releases/{id}")
            { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            using (var r = await http.SendAsync(req, ct))
                if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"Release ändern fehlgeschlagen ({(int)r.StatusCode}): {Short(await r.Content.ReadAsStringAsync())}");
        }

        // ---------- Schreiben ----------

        public async Task<long> CreateReleaseAsync(string tag, string name, string body, bool prerelease, CancellationToken ct)
        {
            string json = "{" +
                $"\"tag_name\":{Q(tag)},\"name\":{Q(name)},\"body\":{Q(body)},\"target_commitish\":\"main\"," +
                $"\"draft\":true,\"prerelease\":{(prerelease ? "true" : "false")}" + "}";
            using (var r = await http.PostAsync($"https://api.github.com/repos/{Owner}/{Repo}/releases", new StringContent(json, Encoding.UTF8, "application/json"), ct))
            {
                string resp = await r.Content.ReadAsStringAsync();
                if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"Release anlegen fehlgeschlagen ({(int)r.StatusCode}): {Short(resp)}");
                return long.Parse(Regex.Match(resp, "\"id\"\\s*:\\s*(\\d+)").Groups[1].Value);
            }
        }

        /// <summary>Entwurf veröffentlichen, erst wenn alle Dateien oben sind (sonst sähen Launcher ein halbes Release).</summary>
        public async Task PublishReleaseAsync(long id, CancellationToken ct)
        {
            var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"https://api.github.com/repos/{Owner}/{Repo}/releases/{id}")
            { Content = new StringContent("{\"draft\":false}", Encoding.UTF8, "application/json") };
            using (var r = await http.SendAsync(req, ct))
                if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"Release veröffentlichen fehlgeschlagen ({(int)r.StatusCode}): {Short(await r.Content.ReadAsStringAsync())}");
        }

        public async Task UploadAssetAsync(long releaseId, string file, IProgress<string> progress, CancellationToken ct)
        {
            string name = Path.GetFileName(file);
            progress?.Report($"Lade hoch: {name} ({new FileInfo(file).Length / 1048576.0:0.0} MB) ...");
            using (var fs = File.OpenRead(file))
            {
                var content = new StreamContent(fs, 1 << 16);
                content.Headers.ContentType = new MediaTypeHeaderValue(name.EndsWith(".json") ? "application/json" : "application/octet-stream");
                using (var r = await http.PostAsync($"https://uploads.github.com/repos/{Owner}/{Repo}/releases/{releaseId}/assets?name={Uri.EscapeDataString(name)}", content, ct))
                    if (!r.IsSuccessStatusCode) throw new InvalidOperationException($"Hochladen von {name} fehlgeschlagen ({(int)r.StatusCode}): {Short(await r.Content.ReadAsStringAsync())}");
            }
        }

        private static string Q(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': break;
                    case '\t': sb.Append("\\t"); break;
                    default: if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4")); else sb.Append(c); break;
                }
            }
            return sb.Append('"').ToString();
        }

        private static string Short(string s) => s == null ? "" : (s.Length > 300 ? s.Substring(0, 300) + " ..." : s);
    }

    /// <summary>Meldet, wenn die Ersteller neue Versionen der Bibliotheken veröffentlicht haben (kein automatisches Update).</summary>
    public static class LibraryCheck
    {
        /// <summary>Neueste Version laut Thunderstore (von dort stammen unsere geprüften Kopien). null bei Fehler.</summary>
        public static async Task<string> LatestAsync(string author, string name, CancellationToken ct)
        {
            try
            {
                using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
                {
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("LethalFlowUploader/0.1");
                    string json = await http.GetStringAsync($"https://thunderstore.io/api/experimental/package/{author}/{name}/");
                    var m = Regex.Match(json, "\"latest\"\\s*:\\s*\\{[^}]*?\"version_number\"\\s*:\\s*\"([^\"]+)\"");
                    return m.Success ? m.Groups[1].Value : null;
                }
            }
            catch { return null; }
        }
    }
}

// Liste der Releases auf GitHub (für die Versionsauswahl im Launcher und das Zurückziehen im Upload-Werkzeug).
// Test-Releases und zurückgezogene Updates sind auf GitHub als "Pre-release" markiert. So zeigt
// releases/latest automatisch auf das neueste normale Release, und alle Launcher folgen ihm.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace LethalFlowLauncher
{
    [DataContract]
    public sealed class GhRelease
    {
        [DataMember] public long id { get; set; }
        [DataMember] public string tag_name { get; set; }
        [DataMember] public string name { get; set; }
        [DataMember] public bool prerelease { get; set; }
        [DataMember] public bool draft { get; set; }
        [DataMember] public string published_at { get; set; }
        [DataMember] public string created_at { get; set; }
        [DataMember] public List<GhAsset> assets { get; set; }   // nur fürs Upload-Werkzeug (Statistik)

        public const string WithdrawnMark = "[Zurückgezogen] ";
        public bool IsTest => (tag_name ?? "").StartsWith("test-", StringComparison.OrdinalIgnoreCase);
        public bool IsWithdrawn => prerelease && !IsTest && (name ?? "").StartsWith(WithdrawnMark, StringComparison.Ordinal);
        /// <summary>Normales, veröffentlichtes Release, das Freunde bekommen können.</summary>
        public bool IsActive => !draft && !prerelease;
        public string CleanName => IsWithdrawn ? name.Substring(WithdrawnMark.Length) : (name ?? tag_name);

        public DateTime When
        {
            get
            {
                DateTime d;
                return DateTime.TryParse(published_at ?? created_at, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d)
                    ? d.ToLocalTime() : DateTime.MinValue;
            }
        }

        public string ManifestUrl => $"https://github.com/{Releases.Owner}/{Releases.Repo}/releases/download/{Uri.EscapeDataString(tag_name)}/version.json";
    }

    [DataContract]
    public sealed class GhAsset
    {
        [DataMember] public string name { get; set; }
        [DataMember] public long download_count { get; set; }
    }

    public static class Releases
    {
        public const string Owner = "dasGrueneD";
        public const string Repo = "CompleteCompany";
        public static string ApiList => $"https://api.github.com/repos/{Owner}/{Repo}/releases?per_page=50";
        public static string TagManifestUrl(string tag) => $"https://github.com/{Owner}/{Repo}/releases/download/{Uri.EscapeDataString(tag)}/version.json";

        public static List<GhRelease> Parse(string json) =>
            (Json.Read<List<GhRelease>>(json) ?? new List<GhRelease>()).OrderByDescending(r => r.When).ToList();

        /// <summary>Ein Release über seinen Tag. null = gibt es nicht (mehr).</summary>
        public static async Task<GhRelease> GetByTagAsync(HttpClient http, string tag, CancellationToken ct)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Owner}/{Repo}/releases/tags/{Uri.EscapeDataString(tag)}"))
            {
                req.Headers.Accept.ParseAdd("application/vnd.github+json");
                using (var r = await http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    if (r.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
                    r.EnsureSuccessStatusCode();
                    return Json.Read<GhRelease>(await r.Content.ReadAsStringAsync().ConfigureAwait(false));
                }
            }
        }

        /// <summary>Lädt die Liste (ohne Anmeldung reicht bei öffentlichem Repo; GitHub erlaubt 60 Abrufe pro Stunde).</summary>
        public static async Task<List<GhRelease>> FetchAsync(HttpClient http, CancellationToken ct)
        {
            using (var req = new HttpRequestMessage(HttpMethod.Get, ApiList))
            {
                req.Headers.Accept.ParseAdd("application/vnd.github+json");
                using (var r = await http.SendAsync(req, ct).ConfigureAwait(false))
                {
                    string body = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if (!r.IsSuccessStatusCode)
                        throw new RepoException(L.S($"Versionsliste nicht abrufbar ({(int)r.StatusCode}).", $"Cannot load the version list ({(int)r.StatusCode})."));
                    return Parse(body);
                }
            }
        }
    }
}

// Verbindung zum Discord-Kanal für „Feedback/Report“ (Launcher und Upload-Werkzeug).
// Die Adresse gehört NICHT in den Quellcode. Der Mod-Verantwortliche trägt sie im Upload-Werkzeug ein, sie kommt
// mit jedem Release in version.json ("reportKey") zu den Launchern und ist damit durch einen neuen Upload austauschbar.
// Sie ist dort nur verpackt (Base64), nicht verschlüsselt: Wer sucht, findet sie. Sie kann nur in diesen einen Kanal schreiben.

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.Serialization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LethalFlowLauncher
{
    public enum SendResult { Ok, KeyInvalid, TooMany, TooLarge, Failed }

    public static class Webhook
    {
        private static readonly Regex Valid = new Regex(@"^https://(?:(?:ptb|canary)\.)?discord(?:app)?\.com/api/(?:v\d+/)?webhooks/\d+/[A-Za-z0-9_-]+$");

        public static bool IsValid(string url) => url != null && Valid.IsMatch(url);

        public static string Pack(string url) => string.IsNullOrEmpty(url) ? null : Convert.ToBase64String(Encoding.UTF8.GetBytes(url));

        /// <summary>null, wenn der Eintrag fehlt oder nicht zu einem Discord-Webhook gehört.</summary>
        public static Uri Unpack(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            try
            {
                string url = Encoding.UTF8.GetString(Convert.FromBase64String(key.Trim()));
                return IsValid(url) ? new Uri(url) : null;
            }
            catch (FormatException) { return null; }
        }

        [DataContract]
        private sealed class Payload
        {
            [DataMember] public string username;
            [DataMember] public string content;
            [DataMember] public Mentions allowed_mentions = new Mentions();
        }

        [DataContract]
        private sealed class Mentions { [DataMember] public List<string> parse = new List<string>(); }   // leer = @everyone usw. pingt niemanden

        /// <summary>Schickt eine Nachricht (höchstens 2000 Zeichen), auf Wunsch mit einer Datei. Die Adresse steht nie im Log.</summary>
        public static async Task<SendResult> SendAsync(HttpClient http, Uri hook, string content, string fileName, byte[] file, CancellationToken ct)
        {
            using (var form = new MultipartFormDataContent())
            {
                var json = new StringContent(Json.Write(new Payload { username = "LethalFlow Launcher", content = content }), Encoding.UTF8, "application/json");
                form.Add(json, "\"payload_json\"");
                if (file != null)
                {
                    var part = new ByteArrayContent(file);
                    part.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                    form.Add(part, "\"files[0]\"", "\"" + fileName + "\"");
                }
                using (var r = await http.PostAsync(hook + "?wait=true", form, ct).ConfigureAwait(false))
                {
                    if (r.IsSuccessStatusCode) return SendResult.Ok;
                    Log.Warn("Feedback: Discord antwortet mit " + (int)r.StatusCode + ".");
                    switch ((int)r.StatusCode)
                    {
                        case 401: case 403: case 404: return SendResult.KeyInvalid;
                        case 429: return SendResult.TooMany;
                        case 413: return SendResult.TooLarge;
                        default: return SendResult.Failed;
                    }
                }
            }
        }
    }
}

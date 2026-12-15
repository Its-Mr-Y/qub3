using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Borrow the Session HTTP client: its private cookie jar is the account/WS identity.
    // Never import a browser tester cookie, persist a draft, or add a server endpoint.
    public sealed class NativeFeedbackApi
    {
        readonly HttpClient http;
        readonly Uri root;
        readonly CancellationToken lifetime;

        public NativeFeedbackApi(HttpClient client, Uri endpoint, CancellationToken lifetime)
        {
            if (client == null) throw new ArgumentNullException(nameof(client));
            // Session and AccountApi validate the selected root with this same policy. Never
            // allow feedback to broaden that authenticated cookie jar's destination.
            if (!ServerEndpoint.Allowed(endpoint))
                throw new ArgumentException(ServerEndpoint.Requirement);
            http = client;
            root = endpoint;
            this.lifetime = lifetime;
        }

        public async Task<string> Send(string id, string category, string text)
        {
            if (!NativeFeedbackDraft.ValidId(id) || !NativeFeedbackDraft.ValidCategory(category) ||
                text == null || text.Length < 5 || text.Length > 4000)
                throw new ArgumentException("Invalid feedback request.");
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                var json = new JObject { ["id"] = id, ["text"] = text, ["category"] = category };
                using (var body = new StringContent(json.ToString(Formatting.None), Encoding.UTF8, "application/json"))
                using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri(root, "api/suggestions")) { Content = body })
                using (var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false))
                {
                    // No redirects: they can drop POST or forward session cookies to a different host.
                    if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                        throw new NativeFeedbackException("Feedback was not accepted. Please try again.");
                    string raw = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    JObject receipt;
                    try
                    {
                        if (raw.Length > 4096) throw new JsonException();
                        receipt = JObject.Parse(raw);
                    }
                    catch (JsonException)
                    {
                        throw new NativeFeedbackException("Invalid feedback response. Your text is still here.");
                    }
                    if (!response.IsSuccessStatusCode)
                    {
                        string error = receipt["error"]?.Type == JTokenType.String ? (string)receipt["error"] : null;
                        // The exact original monitor.js rejection vocabulary, never arbitrary server text.
                        if (error != "Sign in before sending a suggestion." &&
                            error != "Send suggestions from the game." &&
                            error != "Invalid suggestion." && error != "Write between 5 and 4,000 characters." &&
                            error != "This reference was already used." &&
                            error != "Please wait a minute between suggestions. Limit: five per hour.")
                            error = "Feedback was not accepted. Please try again.";
                        throw new NativeFeedbackException(error);
                    }
                    var status = receipt["status"];
                    if (receipt["ok"]?.Type != JTokenType.Boolean || !receipt.Value<bool>("ok") ||
                        receipt["id"]?.Type != JTokenType.String || (string)receipt["id"] != id ||
                        status?.Type != JTokenType.String ||
                        ((string)status != "queued" && (string)status != "sent"))
                        throw new NativeFeedbackException("Invalid feedback receipt. Your text is still here.");
                    return (string)status;
                }
            }
        }
    }

    public sealed class NativeFeedbackException : Exception
    {
        public NativeFeedbackException(string message) : base(message) { }
    }
}

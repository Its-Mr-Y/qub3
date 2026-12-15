using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;

// No sockets: the fake handler inspects the selected URI and JSON and returns synthetic receipts.
class Program
{
    static int checks;
    static void Check(bool ok, string message) { checks++; if (!ok) throw new Exception(message); }
    sealed class Fake : HttpMessageHandler
    {
        public Func<HttpRequestMessage, Task<HttpResponseMessage>> Respond;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct) => Respond(req);
    }
    static HttpResponseMessage Reply(HttpStatusCode code, string json) =>
        new HttpResponseMessage(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    static async Task Main()
    {
        var fake = new Fake();
        using (var http = new HttpClient(fake))
        {
            string[] allowed = { "https://feedback.example.test/", "https://feedback.example.test:8443/",
                "https://127.0.0.1/", "http://127.0.0.1:34567/", "http://localhost/" };
            foreach (var address in allowed)
            {
                var root = new Uri(address);
                Check(ServerEndpoint.Allowed(root), "shared policy should allow " + address);
                var api = new NativeFeedbackApi(http, root, CancellationToken.None);
                var draft = new NativeFeedbackDraft(); draft.Show(); draft.SetText("Original draft 1");
                int calls = 0; string firstId = null;
                fake.Respond = async req =>
                {
                    calls++;
                    Check(req.Method == HttpMethod.Post && req.RequestUri == new Uri(root, "api/suggestions"),
                        "same-root POST, no alternative destination");
                    Check(req.Content.Headers.ContentType.MediaType == "application/json", "JSON request");
                    JObject body = JObject.Parse(await req.Content.ReadAsStringAsync());
                    Check(body.Count == 3 && (string)body["text"] == "Original draft 1"
                        && (string)body["category"] == "Suggestion", "exact approved payload");
                    string id = (string)body["id"];
                    Check(NativeFeedbackDraft.ValidId(id), "random reference shape");
                    if (firstId == null) firstId = id;
                    else Check(id == firstId, "same idempotency reference after unknown outcome");
                    if (calls == 1) return Reply(HttpStatusCode.Found, "{}");
                    if (calls == 2) return Reply(HttpStatusCode.Accepted, "{\"ok\":true,\"id\":\"00000000000000000000000000000000\",\"status\":\"sent\"}");
                    return Reply(HttpStatusCode.Accepted, "{\"ok\":true,\"id\":\"" + id + "\",\"status\":\"queued\"}");
                };
                await draft.Submit(api.Send, () => true);
                Check(draft.Text == "Original draft 1" && calls == 1, "redirect rejected without clearing draft");
                await draft.Submit(api.Send, () => true);
                Check(draft.Text == "Original draft 1" && calls == 2, "mismatched receipt rejected");
                await draft.Submit(api.Send, () => true);
                Check(draft.Text == "" && calls == 3 && draft.Message.Contains("queued"), "matched queued receipt clears draft");
            }
            string[] denied = { "http://example.test/", "ftp://localhost/", "https://user:secret@example.test/",
                "https://example.test/nested", "https://example.test/?x=1", "https://example.test/#hash",
                "http://example.test:7777/", "https://example.test/api/suggestions" };
            foreach (var address in denied)
            {
                var uri = new Uri(address);
                Check(!ServerEndpoint.Allowed(uri), "shared policy should reject " + address);
                bool rejected = false;
                try { new NativeFeedbackApi(http, uri, CancellationToken.None); }
                catch (ArgumentException e) { rejected = e.Message.Contains(ServerEndpoint.Requirement); }
                Check(rejected, "feedback constructor rejects " + address);
            }
            bool nullRejected = false;
            try { new NativeFeedbackApi(http, null, CancellationToken.None); }
            catch (ArgumentException) { nullRejected = true; }
            Check(nullRejected, "null URI rejected");
            bool missingClient = false;
            try { new NativeFeedbackApi(null, new Uri(allowed[0]), CancellationToken.None); }
            catch (ArgumentNullException) { missingClient = true; }
            Check(missingClient, "borrowed client mandatory");
        }
        Console.WriteLine("PASS " + checks + " secure feedback endpoint/receipt assertions; fake handler only");
    }
}

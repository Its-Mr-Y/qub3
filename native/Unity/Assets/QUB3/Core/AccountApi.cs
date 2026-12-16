using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    // Where this client may send a password or session cookie: a server root over HTTPS, or plain
    // HTTP on this machine only. Certificate checks stay with the platform; never bypass them.
    public static class ServerEndpoint
    {
        public const string Requirement =
            "The server address must be https://host/, or http:// on this computer only.";

        public static bool Allowed(Uri uri) =>
            uri != null
            && uri.IsAbsoluteUri
            && (uri.Scheme == "https" || (uri.Scheme == "http" && uri.IsLoopback))
            && uri.Host.Length != 0
            && uri.AbsolutePath == "/"
            && uri.Query.Length == 0
            && uri.Fragment.Length == 0
            && uri.UserInfo.Length == 0;

        public static Uri Parse(string address)
        {
            if (!Uri.TryCreate((address ?? "").Trim(), UriKind.Absolute, out var uri) || !Allowed(uri))
                throw new ArgumentException(Requirement);
            return uri;
        }

        // Official live QUB3 server root used by default for player launches.
        public const string OfficialServer = "https://qub3.dev/";
        // A site origin comes from the browser; a standalone desktop app has none.
        // Never invent a production address or silently send credentials to the dev fixture.
        public const string LocalFixture = "http://127.0.0.1:18080";
        public static string LaunchAddress(string[] args, string environment, string saved)
        {
            int index = args == null ? -1 : Array.IndexOf(args, "--native-server");
            if (index >= 0)
                return index + 1 < args.Length ? args[index + 1] : "";
            if (!string.IsNullOrWhiteSpace(environment)) return environment.Trim();
            if (AutomationRequested(args)) return LocalFixture;
            return saved; // May be null or invalid: the host requires explicit manual confirmation.
        }

        public static bool AutomationRequested(string[] args)
        {
            if (args == null) return false;
            foreach (string arg in args)
                if (arg != null && arg.StartsWith("--native-", StringComparison.Ordinal)
                    && (arg.Contains("-smoke") || arg.Contains("-soak")
                        || arg.EndsWith("-check", StringComparison.Ordinal)
                        || arg.EndsWith("-acceptance", StringComparison.Ordinal)
                        || arg.EndsWith("-os-text", StringComparison.Ordinal))) return true;
            return false;
        }

        // Automated trials drive the ship, spend and reconnect. They only ever run on this machine.
        public static bool AutomationAllowed(string[] args, string address) =>
            !AutomationRequested(args) || Uri.TryCreate(address, UriKind.Absolute, out var uri)
                && Allowed(uri) && uri.IsLoopback;

    }

    // This is a BORROWED client: Session owns the HttpClient and its CookieContainer. Never
    // construct another jar for sign-up: the next /ws upgrade must use the same session cookie.
    public sealed class AccountApi
    {
        readonly HttpClient http;
        readonly Uri root;
        readonly CancellationToken lifetime;

        public AccountApi(HttpClient client, Uri endpoint, CancellationToken lifetime)
        {
            if (client == null)
                throw new ArgumentNullException(nameof(client));
            if (
                endpoint == null
                || !ServerEndpoint.Allowed(endpoint)
            )
                throw new ArgumentException(ServerEndpoint.Requirement);
            http = client;
            root = endpoint;
            this.lifetime = lifetime;
        }

        public Task<AccountResult> Discord(string action, string code, string handle, string user, string pass)
        {
            if (root.AbsoluteUri != ServerEndpoint.OfficialServer) throw new InvalidOperationException("Discord requires the official server.");
            var body = new JObject { ["action"] = action };
            if (action != "unlink") body["code"] = code;
            if (action == "link") body["handle"] = handle;
            if (action == "link" || action == "unlink") { body["user"] = user; body["pass"] = pass; }
            return Post("discord", body, true);
        }

        internal Task<AccountResult> CompleteDiscord(string proof, bool linked, string user, string pass)
        {
            if (root.AbsoluteUri != ServerEndpoint.OfficialServer) throw new InvalidOperationException("Discord requires the official server.");
            var body = new JObject { ["proof"] = proof, ["action"] = linked ? "login" : "link" };
            if (!linked) { body["user"] = user; body["pass"] = pass; }
            return Post("discord", body, true);
        }

        public Task<AccountResult> Login(string user, string pass) =>
            Post("login", new JObject { ["user"] = user ?? "", ["pass"] = pass ?? "" }, true);

        // No browser localStorage token is imported. A missing tok allows the existing server's
        // exactly-one-claimable-tester-pilot carry logic; the response reports whether it carried.
        public Task<AccountResult> Signup(string user, string pass, string name, string invite) =>
            Post(
                "signup",
                new JObject
                {
                    ["user"] = user ?? "",
                    ["pass"] = pass ?? "",
                    ["name"] = name ?? "",
                    ["invite"] = invite ?? "",
                },
                true
            );

        // Authenticated change only. There is NO public forgot/reset API in accounts.js.
        public Task<AccountResult> ChangePassword(string oldPassword, string newPassword) =>
            Post(
                "password",
                new JObject { ["old"] = oldPassword ?? "", ["pass"] = newPassword ?? "" },
                false
            );

        public Task<AccountResult> Logout() => Post("logout", new JObject(), false);

        public async Task<AccountResult> Me()
        {
            using (
                var response = await http.GetAsync(new Uri(root, "api/account/me"), lifetime)
                    .ConfigureAwait(false)
            )
                return await Parse(response, false, true, "me").ConfigureAwait(false);
        }

        async Task<AccountResult> Post(string operation, JObject body, bool requireAccount)
        {
            using (
                var content = new StringContent(
                    body.ToString(Formatting.None),
                    Encoding.UTF8,
                    "application/json"
                )
            )
            using (
                var response = await http.PostAsync(
                        new Uri(root, "api/account/" + operation),
                        content,
                        lifetime
                    )
                    .ConfigureAwait(false)
            )
                return await Parse(response, requireAccount, false, operation).ConfigureAwait(false);
        }

        static async Task<AccountResult> Parse(
            HttpResponseMessage response,
            bool requireAccount,
            bool isMe,
            string operation
        )
        {
            // Do not serialize HTTP responses, credentials, cookies or raw body into an exception.
            string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            JObject json;
            try
            {
                if (text.Length > 16384)
                    throw new JsonException();
                json = JObject.Parse(text);
            }
            catch (JsonException)
            {
                throw new AccountException(
                    (int)response.StatusCode,
                    "Invalid account response.",
                    null
                );
            }
            if (!response.IsSuccessStatusCode)
            {
                var message =
                    json["error"]?.Type == JTokenType.String ? (string)json["error"] : null;
                var field = json["field"]?.Type == JTokenType.String ? (string)json["field"] : null;
                // Unexpected remote error text is not shown verbatim or retained in logs.
                if (string.IsNullOrWhiteSpace(message) || message.Length > 300)
                {
                    message = "Account request refused.";
                    field = null;
                }
                if (
                    field != "user"
                    && field != "pass"
                    && field != "name"
                    && field != "invite"
                    && field != "old"
                )
                    field = null;
                // A non-null unrecognized field invalidates lifecycle classification too.
                var unexpectedField = json["field"] != null && field == null;
                throw new AccountException(
                    (int)response.StatusCode,
                    message,
                    field,
                    unexpectedField ? AccountProblem.None : Classify(operation, (int)response.StatusCode, message, field)
                );
            }
            if (isMe)
            {
                var a = json["account"] as JObject;
                if (
                    json["account"] == null
                    || (json["account"].Type != JTokenType.Null && !ValidAccount(a))
                )
                    throw new AccountException(
                        (int)response.StatusCode,
                        "Invalid account response.",
                        null
                    );
                return new AccountResult(
                    a?.Value<string>("user"),
                    a?["named"]?.Value<bool>() ?? false,
                    false
                );
            }
            if (json["ok"]?.Type != JTokenType.Boolean || !json.Value<bool>("ok"))
                throw new AccountException(
                    (int)response.StatusCode,
                    "Invalid account response.",
                    null
                );
            var account = json["account"] as JObject;
            if (
                (requireAccount && !ValidAccount(account))
                || (
                    !requireAccount
                    && json["account"] != null
                    && json["account"].Type != JTokenType.Null
                    && !ValidAccount(account)
                )
            )
                throw new AccountException(
                    (int)response.StatusCode,
                    "Invalid account response.",
                    null
                );
            if (json["carried"] != null && json["carried"].Type != JTokenType.Boolean)
                throw new AccountException(
                    (int)response.StatusCode,
                    "Invalid account response.",
                    null
                );
            return new AccountResult(
                account?.Value<string>("user"),
                account?["named"]?.Value<bool>() ?? false,
                json["carried"]?.Value<bool>() ?? false
            );
        }

        // The original server gives no distinct HTTP expiry response: /me returns account:null
        // for guests, expired cookies, disabled accounts and removed tester access alike.
        // Only exact operation/status/text combinations below carry lifecycle meaning.
        static AccountProblem Classify(string operation, int status, string message, string field)
        {
            if (field != null) return AccountProblem.None;
            if (operation == "login" && status == 403
                && message == "Testing access for this account has ended. Ask Yanni.")
                return AccountProblem.TestingEnded;
            if (operation == "login" && status == 401
                && message == "This account is switched off. Ask Yanni.")
                return AccountProblem.AccountDisabled;
            if (operation == "password" && status == 401 && message == "Sign in first.")
                return AccountProblem.SignInRequired;
            return AccountProblem.None;
        }

        static bool ValidAccount(JObject account) =>
            account != null
            && account["user"]?.Type == JTokenType.String
            && !string.IsNullOrEmpty(account.Value<string>("user"))
            && account["named"]?.Type == JTokenType.Boolean;
    }

    // Caller must first accept the frame through the normal session generation/MID guards.
    // This only decodes the original server's explicit refused envelope; it does not
    // interpret a socket close, retry exhaustion, a network exception or /me: null.
    // The browser sends pname over the authenticated game socket, not an HTTP account
    // endpoint. No success is inferred from a local text field, echo or generic prof.
    // The host must pass a frame admitted for the current generation and own pilot.
    public enum AccountNameOutcome { None, Named, Refused }

    public static class AccountNaming
    {
        public static AccountNameOutcome FromAcceptedFrame(JObject frame, string expectedUser,
            string requestedName, out string acceptedName)
        {
            acceptedName = null;
            if (string.IsNullOrEmpty(expectedUser) || string.IsNullOrEmpty(requestedName)
                || frame?["t"]?.Type != JTokenType.String || (string)frame["t"] != "pname"
                || frame["ok"]?.Type != JTokenType.Boolean)
                return AccountNameOutcome.None;
            var acct = frame["acct"] as JObject;
            var prof = frame["prof"] as JObject;
            if (acct?["user"]?.Type != JTokenType.String
                || (string)acct["user"] != expectedUser
                || acct["named"]?.Type != JTokenType.Boolean
                || prof?["named"]?.Type != JTokenType.Boolean
                || prof["callsign"]?.Type != JTokenType.String)
                return AccountNameOutcome.None;
            if (!(bool)frame["ok"]) return AccountNameOutcome.Refused;
            if (acct["named"]?.Type != JTokenType.Boolean || !(bool)acct["named"]
                || !(bool)prof["named"]) return AccountNameOutcome.None;
            // The original server strips non-ASCII word/space/dot/hyphen, trims,
            // then slices to 16 UTF-16 units. Match its canonical response exactly.
            var clean = System.Text.RegularExpressions.Regex.Replace(requestedName,
                "[^A-Za-z0-9_ .\\-]", "").Trim();
            if (clean.Length > 16) clean = clean.Substring(0, 16);
            if (clean.Length == 0 || (string)prof["callsign"] != clean)
                return AccountNameOutcome.None;
            acceptedName = clean;
            return AccountNameOutcome.Named;
        }
    }

    public enum AccountServerProblem { None, SignInRequired, PilotBanned }

    public static class AccountServerRefusal
    {
        public static AccountServerProblem FromAcceptedFrame(JObject frame)
        {
            if (frame == null || frame["t"]?.Type != JTokenType.String
                || (string)frame["t"] != "refused") return AccountServerProblem.None;
            var ban = frame["ban"];
            var kind = frame["kind"];
            if (kind?.Type == JTokenType.String && (string)kind == "signin"
                && (ban == null || ban.Type == JTokenType.Null))
                return AccountServerProblem.SignInRequired;
            // The ban payload is server-authored; never display its free-text reason.
            if ((kind == null || kind.Type == JTokenType.Null) && ban is JObject details
                && details["reason"]?.Type == JTokenType.String
                && details["until"]?.Type == JTokenType.Integer)
                return AccountServerProblem.PilotBanned;
            return AccountServerProblem.None;
        }
    }

    public sealed class AccountResult
    {
        public readonly string User;
        public readonly bool Named;
        public readonly bool Carried;

        public AccountResult(string user, bool named, bool carried)
        {
            User = user;
            Named = named;
            Carried = carried;
        }
    }

    public enum AccountProblem
    {
        None,
        TestingEnded,
        AccountDisabled,
        SignInRequired,
    }

    public sealed class AccountException : Exception
    {
        public readonly int StatusCode;
        public readonly string Field;
        public readonly AccountProblem Problem;

        public AccountException(int status, string message, string field)
            : this(status, message, field, AccountProblem.None) { }

        public AccountException(int status, string message, string field, AccountProblem problem)
            : base(message)
        {
            StatusCode = status;
            Field = field;
            Problem = problem;
        }
    }
}

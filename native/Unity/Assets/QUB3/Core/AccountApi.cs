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
                || !endpoint.IsLoopback
                || (endpoint.Scheme != "http" && endpoint.Scheme != "https")
                || endpoint.AbsolutePath != "/"
                || endpoint.Query.Length != 0
                || endpoint.UserInfo.Length != 0
                || endpoint.Fragment.Length != 0
            )
                throw new ArgumentException("Account API requires a loopback HTTP(S) server root.");
            http = client;
            root = endpoint;
            this.lifetime = lifetime;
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
                return await Parse(response, false, true).ConfigureAwait(false);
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
                return await Parse(response, requireAccount, false).ConfigureAwait(false);
        }

        static async Task<AccountResult> Parse(
            HttpResponseMessage response,
            bool requireAccount,
            bool isMe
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
                throw new AccountException((int)response.StatusCode, message, field);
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

        static bool ValidAccount(JObject account) =>
            account != null
            && account["user"]?.Type == JTokenType.String
            && !string.IsNullOrEmpty(account.Value<string>("user"))
            && account["named"]?.Type == JTokenType.Boolean;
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

    public sealed class AccountException : Exception
    {
        public readonly int StatusCode;
        public readonly string Field;

        public AccountException(int status, string message, string field)
            : base(message)
        {
            StatusCode = status;
            Field = field;
        }
    }
}

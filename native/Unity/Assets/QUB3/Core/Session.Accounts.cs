using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public sealed partial class Session
    {
        // One Session owns both the HTTP client and the WebSocket cookie container.
        public AccountApi Accounts => new AccountApi(http, endpoint, life.Token);
        public NativeFeedbackApi Feedback => new NativeFeedbackApi(http, endpoint, life.Token);

        public async Task<AccountResult> DiscordSignIn(string action, string code, string handle, string user, string pass)
        {
            Status = "Checking Discord sign-in";
            var result = await Accounts.Discord(action, code, handle, user, pass);
            await VerifyAccountCookie(result);
            Status = "Signed in";
            return result;
        }

        public async Task<AccountResult> SignIn(string user, string password)
        {
            Status = "Signing in";
            try
            {
                var result = await Accounts.Login(user, password);
                await VerifyAccountCookie(result);
                Status = "Signed in";
                return result;
            }
            catch (AccountException e)
            {
                Status = "Sign-in refused (" + e.StatusCode + ")";
                throw;
            }
        }

        public async Task<AccountResult> SignUp(
            string user,
            string password,
            string name,
            string invite
        )
        {
            Status = "Creating account";
            try
            {
                var result = await Accounts.Signup(user, password, name, invite);
                await VerifyAccountCookie(result);
                Status = "Signed in";
                return result;
            }
            catch (AccountException e)
            {
                Status = "Account creation refused (" + e.StatusCode + ")";
                throw;
            }
        }

        // Remember-me support. The cookie value is handed only to NativeSecureSignIn (OS vault).
        const string SessionCookieName = "qub3_sess";

        public bool TryExportSessionCookie(out string value, out DateTime expiresUtc)
        {
            value = null;
            expiresUtc = default;
            foreach (Cookie c in cookies.GetCookies(new Uri(endpoint, "api/account/me")))
                if (c.Name == SessionCookieName && !c.Expired && c.Value.Length > 0)
                {
                    value = c.Value;
                    expiresUtc = c.Expires.Year > 2000 ? c.Expires.ToUniversalTime() : DateTime.UtcNow.AddDays(7);
                    return true;
                }
            return false;
        }

        // Installs a remembered cookie into this Session's jar and asks the server who it is.
        // A guest answer is a rejection (AccountException 401) so the caller deletes the credential.
        public async Task<AccountResult> RestoreSession(string cookieValue)
        {
            Status = "Restoring sign-in";
            if (cookieValue == null || !System.Text.RegularExpressions.Regex.IsMatch(cookieValue, "^[A-Za-z0-9_\\-]{8,100}$"))
                throw new AccountException(401, "Remembered sign-in is not valid.", null, AccountProblem.SignInRequired);
            cookies.Add(endpoint, new Cookie(SessionCookieName, cookieValue, "/")
            {
                HttpOnly = true,
                Secure = endpoint.Scheme == "https",
            });
            var current = await Accounts.Me();
            if (string.IsNullOrEmpty(current.User))
            {
                Status = "Sign-in refused (401)";
                throw new AccountException(401, "Remembered sign-in is no longer accepted.", null, AccountProblem.SignInRequired);
            }
            Status = "Signed in";
            return current;
        }

        async Task VerifyAccountCookie(AccountResult result)
        {
            var current = await Accounts.Me();
            if (current.User != result.User || current.Named != result.Named)
                throw new AccountException(
                    200,
                    "Account cookie was not accepted by the server.",
                    null
                );
        }


        public async Task SignOut()
        {
            try
            {
                // A protocol refusal may already have disposed the regular HTTP client.
                // Reuse only this Session's jar, never create a new identity.
                using (
                    var logout = new HttpClient(
                        new HttpClientHandler
                        {
                            CookieContainer = cookies,
                            AllowAutoRedirect = false,
                            UseProxy = false,
                        }
                    )
                    {
                        Timeout = TimeSpan.FromSeconds(12),
                    }
                )
                using (var content = new StringContent("{}", Encoding.UTF8, "application/json"))
                using (
                    var response = await logout.PostAsync(
                        new Uri(endpoint, "api/account/logout"),
                        content
                    )
                )
                {
                    response.EnsureSuccessStatusCode();
                }
            }
            finally
            {
                Dispose();
            }
        }
    }
}

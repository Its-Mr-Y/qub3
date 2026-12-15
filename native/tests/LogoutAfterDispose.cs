// No live account: executes actual accounts.js via lead's disposable in-memory fixture.
using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;

internal static class LogoutAfterDispose
{
    static async Task Main(string[] args)
    {
        if (args.Length != 2) throw new ArgumentException("node path, lead source root");
        using (var fixture = new Process())
        {
            fixture.StartInfo = new ProcessStartInfo(args[0], "\"" + Path.Combine(args[1], "native/tests/account-fixture.cjs") + "\" \"" + args[1] + "\"")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            fixture.Start();
            try
            {
                var line = await fixture.StandardOutput.ReadLineAsync();
                if (line == null || !line.StartsWith("PORT=")) throw new Exception("fixture did not start");
                var baseUri = new Uri("http://127.0.0.1:" + line.Substring(5) + "/");
                using (var session = new Session(baseUri.AbsoluteUri))
                {
                    await session.SignUp("syntheticlogout", "synthetic-password-123", "Log Pilot", "fixture-invite");
                    var cookies = (CookieContainer)typeof(Session).GetField("cookies", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                    var sid = cookies.GetCookies(baseUri)["qub3_sess"]?.Value;
                    if (string.IsNullOrEmpty(sid)) throw new Exception("signup did not set cookie");
                    session.Dispose(); // protocol failure path disposes original HttpClient before user requests sign-out
                    await session.SignOut();
                    using (var probe = new HttpClient())
                    using (var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, "api/account/me")))
                    {
                        request.Headers.Add("Cookie", "qub3_sess=" + sid);
                        using (var reply = await probe.SendAsync(request))
                        {
                            var json = JObject.Parse(await reply.Content.ReadAsStringAsync());
                            if ((int)reply.StatusCode != 200 || json["account"]?.Type != JTokenType.Null)
                                throw new Exception("server still accepts former session cookie");
                        }
                    }
                }
                Console.WriteLine("PASS synthetic disposed-session logout revokes actual accounts.js cookie");
            }
            finally
            {
                if (!fixture.HasExited) { fixture.Kill(); fixture.WaitForExit(); }
            }
        }
    }
}

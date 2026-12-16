using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Qub3.Native;

internal static class AccountChecks
{
    static void Check(bool ok, string label)
    {
        if (!ok)
            throw new Exception("Assertion failed: " + label);
    }

    static async Task Refusal(Func<Task> f, int status, string field, string message)
    {
        try
        {
            await f();
        }
        catch (AccountException e)
        {
            Check(e.StatusCode == status, "HTTP status " + status);
            Check(e.Field == field, "field " + field);
            Check(e.Message == message, "server error text");
            return;
        }
        throw new Exception("Expected server refusal: " + status);
    }

    static void EndpointPolicy()
    {
        foreach (var good in new[]
            {
                "https://qub3.example", "https://qub3.example/", "https://qub3.example:8443/",
                "http://127.0.0.1:18080", "http://localhost:18080/", "http://[::1]:18080/", "https://127.0.0.1/",
            })
            using (new Session(good)) { }
        foreach (var bad in new[]
            {
                null, "", "qub3.example", "http://example.com/", "http://192.168.1.5:8080/",
                "http://127.0.0.1.example.com/", "http://localhost.example.com/", "ws://127.0.0.1/",
                "wss://qub3.example/", "file:///etc/hosts", "https://user:pw@qub3.example/",
                "https://qub3.example/play", "https://qub3.example/?x=1", "https://qub3.example/#x",
            })
        {
            bool refused = false;
            try { new Session(bad).Dispose(); }
            catch (ArgumentException) { refused = true; }
            Check(refused, "endpoint refused: " + bad);
            refused = false;
            try { new AccountApi(new HttpClient(), bad == null ? null : new Uri(bad, UriKind.RelativeOrAbsolute), default); }
            catch (ArgumentException) { refused = true; }
            catch (UriFormatException) { refused = true; }
            Check(refused, "account API refused: " + bad);
        }
        const string local = "http://127.0.0.1:18080", remote = "https://qub3.example/";
        foreach (var trial in new[] { "--native-mining-smoke", "--native-smoke", "--native-cockpit-soak", "--native-fishing-smoke-no-rig", "--native-social-match-os-text", "--native-target-check", "--native-combat-audio-acceptance" })
        {
            Check(!ServerEndpoint.AutomationAllowed(new[] { trial }, remote), trial + " refused remotely");
            Check(ServerEndpoint.AutomationAllowed(new[] { trial }, local), trial + " allowed locally");
        }
        Check(ServerEndpoint.AutomationAllowed(new[] { "--native-races" }, remote), "ordinary play allowed");
    }

    static async Task Main(string[] args)
    {
        if (args.Length != 2)
            throw new ArgumentException("Expected node binary and source checkout");
        using (var fixture = new Process())
        {
            fixture.StartInfo = new ProcessStartInfo(
                args[0],
                "\""
                    + Path.Combine(args[1], "native/tests/account-fixture.cjs")
                    + "\" \""
                    + args[1]
                    + "\""
            )
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            fixture.Start();
            try
            {
                var portLine = await fixture.StandardOutput.ReadLineAsync();
                Check(portLine != null && portLine.StartsWith("PORT="), "fixture started");
                var root = "http://127.0.0.1:" + portLine.Substring(5) + "/";
                EndpointPolicy();
                using (var session = new Session(root))
                {
                    Check((await session.Accounts.Me()).User == null, "guest me");
                    await Refusal(
                        () => session.SignIn("absent", "wrong-password"),
                        401,
                        null,
                        "Wrong username or password."
                    );
                    // accounts.js admits open registration. Optional invalid invites must not
                    // carry a tester pilot; account cookies still belong to the created identity.
                    foreach (var invite in new[] { "wrong", "" })
                    {
                        var user = invite == "" ? "openwithout" : "openinvalid";
                        var open = await session.SignUp(user, "password-123", "Open Pilot", invite);
                        Check(open.User == user && open.Named && !open.Carried, "open signup identity");
                        Check((await session.Accounts.Me()).User == user, "open signup cookie");
                        await session.Accounts.Logout();
                        Check((await session.Accounts.Me()).User == null, "open logout clears cookie");
                    }
                    await Refusal(
                        () => session.SignUp("x", "password-123", "Pilot One", "fixture-invite"),
                        400,
                        "user",
                        "Usernames are 3 to 20 characters: letters, numbers, _ . or -"
                    );
                    await Refusal(
                        () => session.SignUp("testerone", "password-123", "", "fixture-invite"),
                        400,
                        "name",
                        "Choose a pilot name (letters, numbers, spaces, . or -)."
                    );
                    var created = await session.SignUp(
                        "testerone",
                        "password-123",
                        "Pilot One",
                        "fixture-invite"
                    );
                    Check(
                        created.User == "testerone" && created.Named && !created.Carried,
                        "signup identity"
                    );
                    Check(
                        (await session.Accounts.Me()).User == "testerone",
                        "signup cookie reused in same session"
                    );
                    await Refusal(
                        () =>
                            session.SignUp(
                                "testerone",
                                "password-123",
                                "Pilot One",
                                "fixture-invite"
                            ),
                        409,
                        "user",
                        "That username is taken."
                    );
                    await Refusal(
                        () => session.Accounts.ChangePassword("wrong-password", "password-456"),
                        401,
                        "old",
                        "Your current password isn't right."
                    );
                    await session.Accounts.ChangePassword("password-123", "password-456");
                    Check(
                        (await session.Accounts.Me()).User == "testerone",
                        "password change keeps own session"
                    );
                    await session.Accounts.Logout();
                    await Refusal(
                        () => session.Accounts.ChangePassword("password-456", "password-789"),
                        401,
                        null,
                        "Sign in first."
                    );
                    Check((await session.Accounts.Me()).User == null, "logout deletes session");
                    await Refusal(
                        () => session.SignIn("testerone", "password-123"),
                        401,
                        null,
                        "Wrong username or password."
                    );
                    await Refusal(
                        () => session.SignIn("missing", "password-123"),
                        401,
                        null,
                        "Wrong username or password."
                    );
                    Check(
                        (await session.SignIn("testerone", "password-456")).User == "testerone",
                        "new password login"
                    );
                    Check(
                        (await session.Accounts.Me()).User == "testerone",
                        "login cookie retained"
                    );
                    using (var client = new HttpClient())
                    using (
                        var content = new StringContent(
                            "{}",
                            System.Text.Encoding.UTF8,
                            "application/json"
                        )
                    )
                    using (
                        var missing = await client.PostAsync(root + "api/account/forgot", content)
                    )
                        Check(
                            (int)missing.StatusCode == 404
                                && (await missing.Content.ReadAsStringAsync()).Contains("Unknown."),
                            "no public forgot endpoint; don't enumerate users"
                        );
                }
                Console.WriteLine(
                    "PASS real accounts.js: signup, login, password, cookie, logout, failures and no recovery route"
                );
            }
            catch
            {
                if (!fixture.HasExited)
                {
                    fixture.Kill();
                    fixture.WaitForExit();
                }
                Console.Error.WriteLine(fixture.StandardError.ReadToEnd());
                throw;
            }
            finally
            {
                if (!fixture.HasExited)
                {
                    fixture.Kill();
                    fixture.WaitForExit();
                }
            }
        }
    }
}

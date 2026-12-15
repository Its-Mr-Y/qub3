using System;
using System.Collections.Generic;
using Qub3.Native;

class FakeVault : ISecureVault
{
    public Dictionary<string, string> Items = new Dictionary<string, string>();
    public bool Fail;
    public VaultStatus Write(string t, string s) { if (Fail) return VaultStatus.Failed; Items[t] = s; return VaultStatus.Ok; }
    public VaultStatus Read(string t, out string s)
    {
        s = null;
        if (Fail) return VaultStatus.Failed;
        return Items.TryGetValue(t, out s) ? VaultStatus.Ok : VaultStatus.NotFound;
    }
    public VaultStatus Delete(string t) { if (Fail) return VaultStatus.Failed; return Items.Remove(t) ? VaultStatus.Ok : VaultStatus.NotFound; }
}

static class Program
{
    static int checks;
    static void Check(bool yes, string label) { ++checks; if (!yes) throw new Exception("FAILED: " + label); }

    static int Main()
    {
        var now = new DateTime(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);
        var vault = new FakeVault();
        var store = new NativeSecureSignIn(vault, () => now);
        var server = new Uri("https://qub3.example/");
        var other = new Uri("https://other.example/");
        const string token = "abcDEF123_-tokenvalue";

        Check(store.Lookup(server).Kind == RememberedKind.None, "empty vault finds nothing");
        Check(store.Remember(server, "Pilot", token, now.AddDays(30), out _), "store");
        Check(vault.Items.ContainsKey(NativeSecureSignIn.TargetName(server, "pilot")), "target scoped to server+account");
        foreach (var v in vault.Items.Values) Check(!v.Contains("password"), "no password stored");
        var r = store.Lookup(server);
        Check(r.Kind == RememberedKind.Found && r.User == "Pilot" && r.Token == token, "restore");
        Check(store.Lookup(other).Kind == RememberedKind.None, "other server never sees it");
        Check(store.Lookup(new Uri("http://qub3.example/")).Kind == RememberedKind.None, "scheme-scoped");

        // second account replaces first on same server
        Check(store.Remember(server, "Second", token, now.AddDays(30), out _), "store second");
        Check(!vault.Items.ContainsKey(NativeSecureSignIn.TargetName(server, "pilot")), "old account entry replaced");
        Check(store.Lookup(server).User == "Second", "second restored");

        // expiry deletes
        now = now.AddDays(31);
        Check(store.Lookup(server).Kind == RememberedKind.None, "expired -> none");
        Check(vault.Items.Count == 0, "expired entries deleted");
        now = now.AddDays(-31);

        // forget
        store.Remember(server, "Pilot", token, now.AddDays(30), out _);
        Check(store.Forget(server) && vault.Items.Count == 0, "forget deletes all");
        Check(store.Lookup(server).Kind == RememberedKind.None, "forgotten");

        // sign-out (Forget by account)
        store.Remember(server, "Pilot", token, now.AddDays(30), out _);
        Check(store.Forget(server, "Pilot") && vault.Items.Count == 0, "sign-out forgets");

        // rejected-by-server path is Forget: also deletes
        store.Remember(server, "Pilot", token, now.AddDays(30), out _);
        store.Forget(server);
        Check(store.Lookup(server).Kind == RememberedKind.None, "rejected -> deleted");

        // corrupted blob deleted
        store.Remember(server, "Pilot", token, now.AddDays(30), out _);
        vault.Items[NativeSecureSignIn.TargetName(server, "pilot")] = "{not json";
        Check(store.Lookup(server).Kind == RememberedKind.None && vault.Items.Count == 0, "corrupt deleted");

        // bad inputs refuse
        Check(!store.Remember(server, "Pilot", "bad token!", now.AddDays(1), out string m) && m != null, "bad token refused");
        Check(!store.Remember(server, "Pilot", token, now.AddDays(-1), out _), "already expired refused");

        // vault failure fails closed
        vault.Fail = true;
        Check(!store.Remember(server, "Pilot", token, now.AddDays(30), out m) && m == NativeSecureSignIn.Unavailable, "write failure message");
        Check(store.Lookup(server).Kind == RememberedKind.Failed, "read failure reported");
        Check(!store.Forget(server), "forget failure reported");
        vault.Fail = false;
        Check(vault.Items.Count == 0, "nothing written after failure");

        // non-Windows real vault: write fails closed, read finds nothing
        if (!WindowsCredentialVault.PlatformSupported)
        {
            var real = new NativeSecureSignIn(new WindowsCredentialVault(), () => now);
            Check(!real.Remember(server, "Pilot", token, now.AddDays(30), out m) && m == NativeSecureSignIn.Unavailable, "non-windows fails closed");
            Check(real.Lookup(server).Kind == RememberedKind.None, "non-windows nothing remembered");
        }
        Console.WriteLine("SecureSignInChecks passed: " + checks);
        return 0;
    }
}

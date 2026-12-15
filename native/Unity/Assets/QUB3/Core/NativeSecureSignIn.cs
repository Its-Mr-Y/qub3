using System;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json.Linq;

namespace Qub3.Native
{
    public enum VaultStatus { Ok, NotFound, Failed }

    // The only place a remembered credential may live. No PlayerPrefs, JSON file, log or fallback.
    public interface ISecureVault
    {
        VaultStatus Write(string target, string secret);
        VaultStatus Read(string target, out string secret);
        VaultStatus Delete(string target);
    }

    // Windows Credential Manager (generic credential) via advapi32. Anything else fails closed.
    public sealed class WindowsCredentialVault : ISecureVault
    {
        const uint TypeGeneric = 1, PersistLocalMachine = 2;
        const int ErrorNotFound = 1168;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDENTIAL
        {
            public uint Flags;
            public uint Type;
            public string TargetName;
            public string Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public uint CredentialBlobSize;
            public IntPtr CredentialBlob;
            public uint Persist;
            public uint AttributeCount;
            public IntPtr Attributes;
            public string TargetAlias;
            public string UserName;
        }

        [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredWrite(ref CREDENTIAL credential, uint flags);

        [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredRead(string target, uint type, uint flags, out IntPtr credential);

        [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredDelete(string target, uint type, uint flags);

        [DllImport("advapi32.dll", SetLastError = true)]
        static extern void CredFree(IntPtr buffer);

        public static bool PlatformSupported =>
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

        public VaultStatus Write(string target, string secret)
        {
            if (!PlatformSupported) return VaultStatus.Failed;
            byte[] bytes = Encoding.UTF8.GetBytes(secret ?? "");
            if (bytes.Length == 0 || bytes.Length > 2000) return VaultStatus.Failed;
            IntPtr blob = Marshal.AllocHGlobal(bytes.Length);
            try
            {
                Marshal.Copy(bytes, 0, blob, bytes.Length);
                var credential = new CREDENTIAL
                {
                    Type = TypeGeneric,
                    TargetName = target,
                    CredentialBlobSize = (uint)bytes.Length,
                    CredentialBlob = blob,
                    Persist = PersistLocalMachine,
                    UserName = "QUB3 native",
                };
                return CredWrite(ref credential, 0) ? VaultStatus.Ok : VaultStatus.Failed;
            }
            catch (Exception) { return VaultStatus.Failed; }
            finally
            {
                Marshal.Copy(new byte[bytes.Length], 0, blob, bytes.Length);
                Marshal.FreeHGlobal(blob);
                Array.Clear(bytes, 0, bytes.Length);
            }
        }

        public VaultStatus Read(string target, out string secret)
        {
            secret = null;
            if (!PlatformSupported) return VaultStatus.NotFound;
            try
            {
                if (!CredRead(target, TypeGeneric, 0, out IntPtr raw))
                    return Marshal.GetLastWin32Error() == ErrorNotFound ? VaultStatus.NotFound : VaultStatus.Failed;
                try
                {
                    var credential = (CREDENTIAL)Marshal.PtrToStructure(raw, typeof(CREDENTIAL));
                    var bytes = new byte[credential.CredentialBlobSize];
                    if (bytes.Length > 0) Marshal.Copy(credential.CredentialBlob, bytes, 0, bytes.Length);
                    secret = Encoding.UTF8.GetString(bytes);
                    Array.Clear(bytes, 0, bytes.Length);
                    return VaultStatus.Ok;
                }
                finally { CredFree(raw); }
            }
            catch (Exception) { return VaultStatus.Failed; }
        }

        public VaultStatus Delete(string target)
        {
            if (!PlatformSupported) return VaultStatus.NotFound;
            try
            {
                if (CredDelete(target, TypeGeneric, 0)) return VaultStatus.Ok;
                return Marshal.GetLastWin32Error() == ErrorNotFound ? VaultStatus.NotFound : VaultStatus.Failed;
            }
            catch (Exception) { return VaultStatus.Failed; }
        }
    }

    public enum RememberedKind { None, Found, Failed }

    public sealed class RememberedSignIn
    {
        public RememberedKind Kind;
        public string User, Token, Message;
        public DateTime ExpiresUtc;
    }

    // Opt-in "remember me": the server-issued session cookie value, never the password, scoped to
    // exact secure server + account, with an expiry. Every failure is closed: nothing is written elsewhere.
    public sealed class NativeSecureSignIn
    {
        public const string Unavailable =
            "Secure sign-in storage is not available on this computer; the sign-in was not remembered.";
        readonly ISecureVault vault;
        readonly Func<DateTime> clock;

        public NativeSecureSignIn(ISecureVault vault, Func<DateTime> utcNow = null)
        {
            this.vault = vault ?? throw new ArgumentNullException(nameof(vault));
            clock = utcNow ?? (() => DateTime.UtcNow);
        }

        public static NativeSecureSignIn CreateDefault() => new NativeSecureSignIn(new WindowsCredentialVault());

        static string Root(Uri server) =>
            server.GetLeftPart(UriPartial.Authority).ToLowerInvariant() + "/";

        public static string TargetName(Uri server, string user) =>
            "QUB3 Native|" + Root(server) + "|" + (user ?? "").Trim().ToLowerInvariant();

        static string PointerName(Uri server) => "QUB3 Native|" + Root(server) + "|<last account>";

        static bool Tokenish(string t) =>
            t != null && t.Length >= 8 && t.Length <= 100 && System.Text.RegularExpressions.Regex.IsMatch(t, "^[A-Za-z0-9_\\-]+$");

        public bool Remember(Uri server, string user, string token, DateTime expiresUtc, out string message)
        {
            message = null;
            if (server == null || string.IsNullOrWhiteSpace(user) || !Tokenish(token) || expiresUtc <= clock())
            {
                message = "No reusable session was issued, so the sign-in was not remembered.";
                return false;
            }
            string target = TargetName(server, user);
            var blob = new JObject { ["v"] = 1, ["user"] = user.Trim(), ["token"] = token,
                ["exp"] = new DateTimeOffset(expiresUtc, TimeSpan.Zero).ToUnixTimeSeconds() };
            // A previously remembered different account on this server is replaced.
            if (vault.Read(PointerName(server), out string old) == VaultStatus.Ok && !string.IsNullOrEmpty(old)
                && !string.Equals(old, user.Trim(), StringComparison.OrdinalIgnoreCase))
                vault.Delete(TargetName(server, old));
            if (vault.Write(target, blob.ToString(Newtonsoft.Json.Formatting.None)) != VaultStatus.Ok
                || vault.Write(PointerName(server), user.Trim()) != VaultStatus.Ok)
            {
                vault.Delete(target); vault.Delete(PointerName(server));
                message = Unavailable;
                return false;
            }
            return true;
        }

        public RememberedSignIn Lookup(Uri server)
        {
            var none = new RememberedSignIn { Kind = RememberedKind.None };
            if (server == null) return none;
            var p = vault.Read(PointerName(server), out string user);
            if (p == VaultStatus.NotFound) return none;
            if (p == VaultStatus.Failed)
                return new RememberedSignIn { Kind = RememberedKind.Failed, Message = Unavailable };
            string target = TargetName(server, user);
            var r = vault.Read(target, out string raw);
            if (r == VaultStatus.Failed)
                return new RememberedSignIn { Kind = RememberedKind.Failed, Message = Unavailable };
            if (r == VaultStatus.NotFound) { vault.Delete(PointerName(server)); return none; }
            try
            {
                var j = JObject.Parse(raw);
                string token = (string)j["token"], u = (string)j["user"];
                var exp = DateTimeOffset.FromUnixTimeSeconds((long)j["exp"]).UtcDateTime;
                if ((int?)j["v"] != 1 || !Tokenish(token) || string.IsNullOrEmpty(u)
                    || !string.Equals(u, user, StringComparison.OrdinalIgnoreCase) || exp <= clock())
                    throw new FormatException();
                return new RememberedSignIn { Kind = RememberedKind.Found, User = u, Token = token, ExpiresUtc = exp };
            }
            catch (Exception)
            {
                // Expired or unreadable: delete and show the normal sign-in.
                Forget(server);
                return none;
            }
        }

        // Explicit Forget, sign-out and server rejection. False means the vault could not confirm deletion.
        public bool Forget(Uri server)
        {
            if (server == null) return true;
            bool ok = true;
            var p = vault.Read(PointerName(server), out string user);
            if (p == VaultStatus.Failed) return false;
            if (p == VaultStatus.Ok && !string.IsNullOrEmpty(user))
                ok &= vault.Delete(TargetName(server, user)) != VaultStatus.Failed;
            ok &= vault.Delete(PointerName(server)) != VaultStatus.Failed;
            return ok;
        }

        public bool Forget(Uri server, string user)
        {
            if (server == null || string.IsNullOrWhiteSpace(user)) return true;
            var p = vault.Read(PointerName(server), out string last);
            if (p == VaultStatus.Failed) return false;
            if (p == VaultStatus.Ok && !string.Equals(last, user.Trim(), StringComparison.OrdinalIgnoreCase))
                return vault.Delete(TargetName(server, user)) != VaultStatus.Failed;
            return Forget(server);
        }
    }
}

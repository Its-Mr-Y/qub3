using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;

static class CurrentFixtureReceipt
{
    static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    public static void Verify(JObject fixture, string fixtureFile)
    {
        string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(fixtureFile)), "../.."));
        var hashes = fixture["sourceHashes"] as JObject;
        if (hashes == null || hashes.Count != 3) throw new Exception("complete current source receipt required");
        foreach (string file in new[] { "shared.js", "native-protocol.cjs" })
            if ((string)hashes[file] != Hash(File.ReadAllText(Path.Combine(root,file)))) throw new Exception(file + " current source drift");
        string browser = File.ReadAllText(Path.Combine(root,"public/_partB.js"));
        int begin = browser.IndexOf("function applyCmd(s, c, replay) {", StringComparison.Ordinal);
        int end = browser.IndexOf("// authoritative state from the server:", begin, StringComparison.Ordinal);
        if (begin<0 || end<=begin || (string)hashes["browser applyCmd"] != Hash(browser.Substring(begin,end-begin)))
            throw new Exception("current browser applyCmd receipt drift");
    }
}

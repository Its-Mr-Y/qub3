using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static int count;
    static void Yes(bool v, string why) { count++; if (!v) throw new Exception(why); }
    static void Reject(Action action, string why) { count++; try { action(); } catch (Exception e) when (e is FormatException || e is ArgumentException) { return; } throw new Exception(why); }
    static JObject Data(int n = 1)
    {
        var rows = new JArray();
        for (int i=0; i<n; i++) rows.Add(new JObject { ["pid"]="human"+i, ["name"]="Pilot"+i,
            ["rating"]=1700.5-i, ["w"]=4, ["l"]=3, ["draws"]=2, ["k"]=5, ["d"]=i==0?0:2 });
        var skills = new JObject();
        foreach (string kind in HumanLeaderboardSnapshot.Kinds.Skip(2))
            skills[kind] = new JArray(new JObject { ["pid"]="human0", ["name"]="Pilot0", ["xp"]=1234.567, ["level"]=4 });
        return new JObject { ["players"]=rows, ["solo"]=(JArray)rows.DeepClone(),
            ["skills"]=skills, ["online"]=2, ["bots"]=new JArray(), ["matches"]=1 };
    }
    static HttpResponseMessage Response(JObject data, HttpStatusCode status = HttpStatusCode.OK) =>
        new HttpResponseMessage(status) { Content = new StringContent(data.ToString()) };
    sealed class Fake : HttpMessageHandler
    {
        public readonly System.Collections.Generic.List<TaskCompletionSource<HttpResponseMessage>> Requests = new System.Collections.Generic.List<TaskCompletionSource<HttpResponseMessage>>();
        public readonly System.Collections.Generic.List<CancellationToken> Tokens = new System.Collections.Generic.List<CancellationToken>();
        public readonly System.Collections.Generic.List<Uri> Urls = new System.Collections.Generic.List<Uri>();
        public readonly System.Collections.Generic.List<bool> NoStore = new System.Collections.Generic.List<bool>();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            Yes(req.Method == HttpMethod.Get && req.Headers.Authorization == null && req.Headers.Contains("Cookie") == false,
                "public GET no auth/cookies");
            Urls.Add(req.RequestUri); Tokens.Add(token); NoStore.Add(req.Headers.CacheControl.NoStore);
            var tcs = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
            Requests.Add(tcs); return tcs.Task;
        }
    }
    static async Task Main()
    {
        var src = Data(300);
        var snap = HumanLeaderboardSnapshot.Parse(src.ToString());
        Yes(HumanLeaderboardSnapshot.Kinds.Count == 9 && snap.Online == 2 && snap.Rows("team").Count == 300,
            "nine choices and top 300");
        Yes(snap.Rows("team")[0].Pid == "human0" && snap.Rows("solo")[299].Pid == "human299",
            "received order, no client sorting");
        Yes(snap.Rows("team")[0].Tier == "Qubite" && snap.Rows("team")[0].TierColor() == "#b48cff", "tier source boundary");
        Yes(snap.Rows("team")[0].KillDeath == "5" && snap.Rows("team")[1].KillDeath == "2.50",
            "zero deaths and two decimals");
        Yes(snap.Rows("solo")[0].Record(true) == "4–3–2" && snap.Rows("team")[0].Record(false) == "4–3",
            "draws solo only");
        Yes(snap.Rows("mining")[0].XpText == "1,234.57" && snap.Rows("mining")[0].Level == 4,
            "fractional XP and accepted server level");
        foreach (var kind in HumanLeaderboardSnapshot.Kinds.Skip(2)) Yes(snap.Rows(kind).Count == 1, "skill tab "+kind);
        var empty = Data(0); empty["skills"] = new JObject(HumanLeaderboardSnapshot.Kinds.Skip(2).Select(k=>new JProperty(k,new JArray())));
        Yes(HumanLeaderboardSnapshot.Parse(empty.ToString()).Rows("team").Count == 0, "empty state");
        void Bad(Action<JObject> change, string why) { var d=Data(); change(d); Reject(()=>HumanLeaderboardSnapshot.Parse(d.ToString()),why); }
        Yes(HumanLeaderboardSnapshot.Parse(src.ToString()).Rows("team")[0].Tier == "Qubite", "server-only tier");
        Bad(d => ((JObject)((JArray)d["players"])[0])["d"] = -1, "negative deaths denied");
        Bad(d => ((JObject)((JArray)d["players"])[0])["rating"] = "NaN", "non-numeric rating denied");
        Bad(d => ((JObject)((JArray)d["solo"])[0]).Remove("draws"), "missing solo draws denied");
        Bad(d => ((JObject)((JArray)d["skills"]["mining"])[0])["xp"] = -1, "negative XP denied");
        Bad(d => ((JObject)((JArray)d["skills"]["fishing"])[0])["level"] = 0, "invalid source skill level denied");
        Reject(()=>HumanLeaderboardSnapshot.Parse(Data().ToString().Replace("1700.5", "1e999")), "nonfinite rating denied");
        Bad(d => d["bots"] = new JArray(new JObject()), "bots denied");
        Bad(d => d["players"] = new JArray(Enumerable.Range(0,301).Select(i=>new JObject { ["pid"]="p"+i,["name"]="x"})), "301 denied");
        var fake = new Fake(); var root = new Uri("http://127.0.0.1:18080/");
        using (var client = new HumanLeaderboardClient(fake))
        {
            foreach (var unsafeRoot in new[] { "http://example.com/", "http://127.0.0.1:18080/nested/", "http://u@127.0.0.1:18080/", "http://127.0.0.1:18080/?token=x" })
                Reject(()=>client.Bind(new Uri(unsafeRoot),"p",new object(),1), "non-approved origin denied");
            Yes(client.Bind(new Uri("https://qub3.dev/"), "p", new object(), 1), "approved https origin accepted");
            var session = new object(); client.Bind(root,"human0",session,2); client.Open();
            var first = client.RefreshAsync(); var overlap = client.RefreshAsync();
            Yes(fake.Requests.Count == 1 && fake.Urls[0].AbsoluteUri == root+"api/ladder" && fake.NoStore[0], "no overlap / same-origin no-store");
            fake.Requests[0].SetResult(Response(src)); await Task.WhenAll(first,overlap);
            Yes(client.Current.Snapshot != null && !client.Current.Loading && client.Current.PublicPid == "human0", "accepted public snapshot");
            var fail = client.RefreshAsync(); fake.Requests[1].SetResult(Response(Data(),HttpStatusCode.ServiceUnavailable)); await fail;
            Yes(client.Current.Failed && client.Current.Snapshot.Rows("team").Count == 300, "refresh failure preserves last good");
            var old = client.RefreshAsync(); client.Bind(root,"human1",session,3);
            fake.Requests[2].SetResult(Response(src)); await old;
            Yes(client.Current.Snapshot == null && client.Current.PublicPid == "human1", "stale generation rejected");
            var newTask = client.RefreshAsync(); client.Close(); Yes(fake.Tokens[3].IsCancellationRequested, "closing cancels in-flight request"); fake.Requests[3].SetResult(Response(src)); await newTask;
            Yes(!client.Current.Open && client.Current.Snapshot == null, "close cancels stale reply");
            client.Bind(root,"human1",new object(),3); client.Open();
            var changed = client.RefreshAsync(); client.Bind(new Uri("http://localhost:18081/"),"human1",new object(),3);
            Yes(fake.Tokens[4].IsCancellationRequested, "different origin cancels in-flight request");
            fake.Requests[4].SetResult(Response(src)); await changed;
            Yes(client.Current.Snapshot == null, "stale origin rejected");
            var redirect = client.RefreshAsync(); fake.Requests[5].SetResult(Response(src,HttpStatusCode.Redirect)); await redirect;
            Yes(client.Current.Failed && client.Current.Snapshot == null, "redirect response not accepted");
        }
        Console.WriteLine("HUMAN LADDER: " + count + " source-shaped checks PASS");
    }
}
static class RowTierExtension { public static string TierColor(this HumanLeaderboardSnapshot.Row row) => HumanLeaderboardSnapshot.TierColor(row.Rating); }

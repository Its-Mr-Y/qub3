using System;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class Checks
{
    static void Check(bool yes, string name) { if (!yes) throw new Exception("FAIL " + name); Console.WriteLine("ok " + name); }
    static void Main()
    {
        var g = new ExchangeOrderGoal();
        var order = JObject.Parse("{id:'o1',side:'buy',item:'scrap',left:40,until:2000,price:5}");
        Check(!g.Pin(JObject.Parse("{id:'o2',side:'sell',item:'scrap',left:1,until:9}")), "sell not pinnable");
        Check(!g.Pin(JObject.Parse("{id:'o2',side:'buy',mine:true,item:'scrap',left:1,until:9}")), "own not pinnable");
        Check(g.Pin(order) && g.Active, "pin buy");
        Check(g.Text(12, true, k => "Scrap", 1000) == "Scrap in vault · 12/40", "text vault");
        Check(g.Text(3, false, k => "Scrap", 1000) == "Scrap aboard · 3/40", "text aboard");
        Check(g.Text(3, true, k => "Scrap", 2000) == "Scrap · order closed", "expired");
        g.ApplyBook(JObject.Parse("{orderId:'other',rows:[]}"));
        Check(g.Left == 40, "other book ignored");
        g.ApplyBook(JObject.Parse("{orderId:'o1',rows:[{id:'o1',left:25,until:3000}]}"));
        Check(g.Left == 25 && g.Until == 3000, "book refresh");
        g.ApplyBook(JObject.Parse("{orderId:'o1',rows:[]}"));
        Check(g.Closed(0), "missing row closes");
        g.Clear();
        Check(!g.Active && g.Text(0, true, null, 0) == "", "clear");
        Check(g.Serialize() == "", "nothing pinned serializes empty");
        g.Pin(order);
        var saved = g.Serialize();
        var back = new ExchangeOrderGoal();
        Check(back.Restore(saved) && back.Id == "o1" && back.Item == "scrap" && back.Left == 40 && back.Until == 2000, "goal round trip");
        foreach (var junk in new[] { null, "", "not json", "[1,2]", "{\"id\":5,\"item\":\"scrap\"}", "{\"id\":\"\",\"item\":\"scrap\"}" })
            Check(!back.Restore(junk) && !back.Active, "junk restore cleared");
    }
}

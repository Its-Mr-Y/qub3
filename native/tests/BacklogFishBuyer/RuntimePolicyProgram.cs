using System;
using System.IO;
using Newtonsoft.Json.Linq;
using Qub3.UnityClient;

static class FishBuyerRuntimeChecks
{
    static int count;
    static void Yes(bool ok,string why) { count++; if(!ok) throw new Exception(why); }
    static void Main(string[] args)
    {
        var catalog=JObject.Parse(File.ReadAllText(args[0]));
        var key=(string)catalog["FISH_KEYS"][0];
        var profile=new JObject { ["credits"]=300, ["vault"]=new JObject { [key]=2 },
            ["flog"]=new JObject { [key]=3 } };
        var original=(JObject)profile.DeepClone();
        var session=new object();
        var buyer=new NativeFishBuyer();
        buyer.Bind(catalog,profile,7,session,2,true,true,false,false);
        buyer.Show();
        Yes(buyer.Open && buyer.CanSell && !buyer.Issued,"current accepted dock permits selection");
        JObject sent=null;bool Accepted(JObject r) { sent=r;return true; }
        Yes(!buyer.TrySell(key,false,session,2,7,false,true,false,false,Accepted) && sent==null,
            "undocked click refused");
        Yes(!buyer.TrySell(key,false,session,2,6,true,true,false,false,Accepted) && sent==null,
            "stale revision click refused");
        Yes(!buyer.TrySell(key,false,session,2,7,true,true,true,false,Accepted) && sent==null,
            "pending service click refused");
        Yes(!buyer.TrySell(key,false,session,2,7,true,true,false,true,Accepted) && sent==null,
            "ambiguous prior service refused");
        Yes(buyer.TrySell(key,false,session,2,7,true,true,false,false,Accepted) && buyer.Issued
            && (string)sent["t"]=="sell" && (long)sent["n"]==1,"one accepted outbound intent");
        buyer.Bind(catalog,profile,8,session,2,true,true,false,false);
        Yes(!buyer.CanSell && !buyer.TrySell(key,true,session,2,8,true,true,false,false,Accepted),
            "unrelated accepted profile revision never releases unknown sell");
        buyer.Retire();buyer.Bind(catalog,profile,9,session,2,true,true,false,false);
        Yes(!buyer.CanSell && buyer.Issued,"undock and redock same session never retries sell");
        buyer.Bind(catalog,profile,10,new object(),3,true,true,false,false);
        Yes(buyer.CanSell && !buyer.Issued,"new session generation with accepted fresh profile releases latch");
        buyer.Bind(catalog,profile,11,session,4,true,true,false,false);
        Yes(!buyer.TrySell(key,false,session,4,11,true,true,false,false,_=>false) && !buyer.Issued,
            "rejected Game.Service callback never latches");
        buyer.Bind(catalog,profile,11,session,4,true,true,true,false);
        Yes(!buyer.CanSell,"host pending disables buttons");
        // Admitted station-correlation sessions release the sell latch after command completion + Revision advance
        // (or command error), enabling consecutive sales without reconnect, while still locking on pending/recovery.
        var corr=new NativeFishBuyer();
        var corrSession=new object();
        corr.Bind(catalog,profile,20,corrSession,6,true,true,false,false,true);
        Yes(corr.CanSell,"correlated session allows initial sale");
        Yes(corr.TrySell(key,false,corrSession,6,20,true,true,false,false,Accepted)&&corr.Issued,
            "correlated sale sets issued latch at issuedRevision");
        corr.Bind(catalog,profile,21,corrSession,6,true,true,true,false,true);
        Yes(corr.Issued&&!corr.CanSell,"correlated sale stays latched while request pending even after Revision bump");
        corr.Bind(catalog,profile,21,corrSession,6,true,true,false,false,true);
        Yes(!corr.Issued&&corr.CanSell,"correlated sale clears latch once settled and Revision advances");
        Yes(corr.TrySell(key,false,corrSession,6,21,true,true,false,false,Accepted)&&corr.Issued,
            "consecutive correlated sale succeeds without reconnect");
        corr.Bind(catalog,profile,22,corrSession,6,true,true,false,true,true);
        Yes(corr.Issued&&!corr.CanSell,"recoveryRequired keeps sell latched even on correlated session");
        var errBuyer=new NativeFishBuyer();
        errBuyer.Bind(catalog,profile,30,corrSession,7,true,true,false,false,true);
        Yes(errBuyer.TrySell(key,false,corrSession,7,30,true,true,false,false,Accepted)&&errBuyer.Issued,"err case armed");
        errBuyer.Bind(catalog,profile,30,corrSession,7,true,true,false,false,true,true);
        Yes(!errBuyer.Issued&&errBuyer.CanSell,"correlated command error clears latch on same revision");
        var padBuyer=new NativeFishBuyer();
        var fresh=new object();padBuyer.Bind(catalog,profile,12,fresh,5,true,true,false,false);padBuyer.Show();
        JObject padRequest=null;
        padBuyer.Navigate(1,true,false,fresh,5,12,true,true,false,false,r=>{padRequest=r;return true;});
        Yes(padBuyer.Issued && (string)padRequest["k"]==key && (long)padRequest["n"]==1,
            "controller first row executes Sell1 once");
        padBuyer.Navigate(1,true,false,fresh,5,12,true,true,false,false,r=>{padRequest=r;return true;});
        Yes((long)padRequest["n"]==1, "controller next action blocked after issued sell");
        padBuyer.Navigate(0,false,true,fresh,5,12,true,true,false,false,r=>true);
        Yes(!padBuyer.Open, "controller back closes buyer without retry");
        // The visible BACK TO VAULT row must also activate with A, not only B/Escape.
        padBuyer.Show();
        bool backSent=false;
        padBuyer.Navigate(0,true,false,fresh,5,12,true,true,false,false,r=>{backSent=true;return true;});
        Yes(!padBuyer.Open && !backSent && padBuyer.Issued,
            "controller A on selected Back closes without service or releasing issued latch");
        Yes(JToken.DeepEquals(profile,original),"buyer cannot erase server-owned collection or counts");
        Console.WriteLine("FISH BUYER RUNTIME POLICY: "+count+" isolated no-GUI checks PASS");
    }
}

using System;
using Qub3.UnityClient;
static class P {
  static int fails;
  static void Check(bool ok, string n){ if(!ok){fails++;Console.WriteLine("FAIL "+n);} }
  static int Main(){
    foreach (var bad in new[]{"", "  ", null, "http://example.com/", "notaurl", "ftp://x/"})
      Check(!NativeServerChoiceInput.TryResolve(bad, out var e) && e==null, "reject "+bad);
    Check(NativeServerChoiceInput.TryResolve(" https://host.example/ ", out var ok) && ok=="https://host.example/", "https accepted");
    Check(NativeServerChoiceInput.TryResolve("http://127.0.0.1:3000/", out _), "loopback http accepted");
    var i = new NativeServerChoiceInput();
    Check(!i.PollConfirm(1,false,false,false,true,false), "hidden chooser ignores");
    Check(!i.PollConfirm(1,true,true,false,true,false), "busy ignores");
    Check(!i.PollConfirm(1,true,false,true,true,false), "settings ignores");
    Check(!i.PollConfirm(1,true,false,false,false,false), "no edge ignores");
    Check(i.PollConfirm(2,true,false,false,true,false), "enter confirms");
    Check(!i.PollConfirm(2,true,false,false,true,true), "repeated OnGUI same frame no double submit");
    Check(i.Consumed(2) && !i.Consumed(3), "edge consumed only that frame");
    Check(i.PollConfirm(3,true,false,false,false,true), "south confirms next frame");
    i.Navigate(false,true); Check(i.Focus==1 && i.TakeFocusRequest() && !i.TakeFocusRequest(), "pad down focuses confirm once");
    i.Navigate(true,false); Check(i.FocusName==NativeServerChoiceInput.FieldName, "pad up focuses field");
    Console.WriteLine(fails==0?"PASS":"FAILED "+fails); return fails;
  }
}

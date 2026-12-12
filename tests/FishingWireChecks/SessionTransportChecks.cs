using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;

static class SessionTransportChecks
{
    const int Port = 18710;
    static int checks;
    static void Check(bool ok, string why)
    {
        if (!ok) throw new Exception(why);
        checks++;
    }
    static async Task Wait(Func<bool> done, string label)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < until)
        {
            if (done()) return;
            await Task.Delay(10);
        }
        throw new Exception("Timed out " + label);
    }
    static async Task RunOne(int acceptedMinor, bool fishingCapability)
    {
        // Fail instead of attaching to another process's socket.
        var probe = new TcpListener(IPAddress.Loopback, Port);
        probe.Start();
        probe.Stop();
        using (var listener = new HttpListener())
        using (var session = new Session("http://127.0.0.1:" + Port, 6))
        {
            listener.Prefixes.Add("http://127.0.0.1:" + Port + "/");
            listener.Start();
            var running = session.Run();
            var contextTask = listener.GetContextAsync();
            var completed = await Task.WhenAny(contextTask, Task.Delay(5000));
            Check(completed == contextTask, "transport contacted loopback listener");
            var context = await contextTask;
            Check(context.Request.Url.AbsolutePath == "/ws", "Session requested game socket");
            var response = await context.AcceptWebSocketAsync(null);
            using (var socket = response.WebSocket)
            {
                var buffer = new byte[8192];
                var hello = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                var sent = JObject.Parse(Encoding.UTF8.GetString(buffer, 0, hello.Count));
                Check((string)sent["t"] == "hello" && (int)sent["protocol"]["minor"] == 6,
                    "transport sent explicit 1.6 without Host opt-in");
                var features = fishingCapability
                    ? "[\"sector-travel\",\"combat-fire\",\"skill-requests\",\"fishing-intent\"]"
                    : "[\"sector-travel\",\"combat-fire\",\"skill-requests\"]";
                var welcome = "{\"t\":\"welcome\",\"protocol\":{\"name\":\"qub3-native\",\"major\":1,\"minor\":"
                    + acceptedMinor + ",\"features\":" + features + "}}";
                var bytes = Encoding.UTF8.GetBytes(welcome);
                await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true,
                    CancellationToken.None);
                if (acceptedMinor == 6 && fishingCapability)
                {
                    await Wait(() => !session.Incoming.IsEmpty, "accepted welcome queued");
                    Check(session.Incoming.TryDequeue(out InboundFrame frame)
                        && Session.FishingWelcome(frame.Message), "real transport accepted full 1.6 welcome");
                }
                else
                {
                    await Wait(() => !session.Connected, "rejected transport disconnected");
                    Check(session.Incoming.IsEmpty && session.Status == "Unsupported native 1.6 welcome",
                        "downgraded/missing capability not admitted to Game, no retry");
                    await Task.Delay(160);
                    Check(!session.Connected && session.Incoming.IsEmpty, "invalid welcome did not reconnect");
                }
                session.Dispose();
                await Task.WhenAny(running, Task.Delay(5000));
                Check(running.IsCompleted, "transport stopped after test");
            }
        }
    }
    public static void Run()
    {
        RunOne(5, false).GetAwaiter().GetResult();
        RunOne(6, false).GetAwaiter().GetResult();
        RunOne(6, true).GetAwaiter().GetResult();
        Console.WriteLine("PASS " + checks + " real loopback Session transport checks");
    }
}

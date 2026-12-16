// Actual IPC implementation, synthetic in-memory peer. Never connects to Discord.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;
using Qub3.UnityClient;

namespace UnityEngine
{
    public class MonoBehaviour { }
    public static class Application { public static bool isBatchMode; }
    public static class Time { public static float realtimeSinceStartup; }
}

static class Checks
{
    static int count;
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Check(bool value, string label) { count++; if (!value) throw new Exception(label); }
    static void Set(NativeDiscordPresence p, string name, object value) => typeof(NativeDiscordPresence).GetField(name, Hidden).SetValue(p, value);
    static object Get(NativeDiscordPresence p, string name) => typeof(NativeDiscordPresence).GetField(name, Hidden).GetValue(p);
    static void Call(NativeDiscordPresence p, string name) => typeof(NativeDiscordPresence).GetMethod(name, Hidden).Invoke(p, null);
    static Task Session(NativeDiscordPresence p, Stream stream) => (Task)typeof(NativeDiscordPresence).GetMethod("Session", Hidden).Invoke(p, new object[] { stream, 1234 });
    static async Task Until(Func<bool> ready)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (!ready()) await Task.Delay(10, deadline.Token);
    }

    sealed class Peer : Stream
    {
        readonly ConcurrentQueue<byte> input = new ConcurrentQueue<byte>();
        readonly SemaphoreSlim readable = new SemaphoreSlim(0);
        public readonly ConcurrentQueue<(int Op, byte[] Bytes)> Output = new ConcurrentQueue<(int, byte[])>();
        public bool Ready = true, Acknowledge = true;
        public void Deliver(int op, string text) => Deliver(op, Encoding.UTF8.GetBytes(text));
        public void Deliver(int op, byte[] body)
        {
            byte[] frame = new byte[body.Length + 8];
            Buffer.BlockCopy(BitConverter.GetBytes(op), 0, frame, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(body.Length), 0, frame, 4, 4);
            Buffer.BlockCopy(body, 0, frame, 8, body.Length);
            foreach (byte b in frame) input.Enqueue(b);
            readable.Release();
        }
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            while (input.IsEmpty) await readable.WaitAsync(cancellationToken);
            int n = 0;
            while (n < Math.Min(count, 3) && input.TryDequeue(out byte b)) buffer[offset + n++] = b;
            return n; // Fragment every header and payload.
        }
        public override void Write(byte[] buffer, int offset, int count)
        {
            int op = BitConverter.ToInt32(buffer, offset), length = BitConverter.ToInt32(buffer, offset + 4);
            Check(length == count - 8, "outbound frame length");
            byte[] body = buffer.Skip(offset + 8).Take(length).ToArray();
            Output.Enqueue((op, body));
            if (op == 0 && Ready) Deliver(1, "{\"cmd\":\"DISPATCH\",\"evt\":\"READY\"}");
            if (op == 1 && Acknowledge)
            {
                var request = JObject.Parse(Encoding.UTF8.GetString(body));
                Deliver(1, new JObject { ["cmd"] = "SET_ACTIVITY", ["nonce"] = request["nonce"] }.ToString());
            }
        }
        public JObject[] Activities => Output.Where(p => p.Op == 1).Select(p => JObject.Parse(Encoding.UTF8.GetString(p.Bytes))).ToArray();
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    static async Task Main()
    {
        // Update is tested with retry suppressed; tests must never open desktop IPC.
        var p = new NativeDiscordPresence();
        Set(p, "nextAttempt", float.MaxValue);
        p.PresenceSource = () => null;
        Call(p, "Update");
        Check(Get(p, "desired") == null && Get(p, "worker") == null, "opt-out creates no worker");
        UnityEngine.Time.realtimeSinceStartup = 1;
        p.PresenceSource = () => SectorNotices.Presence("gravlab");
        UnityEngine.Application.isBatchMode = true;
        Call(p, "Update");
        Check(Get(p, "desired") == null && Get(p, "worker") == null, "batch mode publishes nothing");
        UnityEngine.Application.isBatchMode = false;
        Call(p, "Update");
        Check((string)Get(p, "desired") == "In Gravity Test Range", "actual gravity sector name");
        UnityEngine.Time.realtimeSinceStartup = 2;
        p.PresenceSource = () => new string('é', 65);
        Call(p, "Update");
        Check(Get(p, "desired") == null, "UTF-8 label byte limit");
        foreach (string stop in new[] { "OnDisable", "OnDestroy", "OnApplicationQuit" })
        {
            Set(p, "desired", "In Gravity Test Range");
            Call(p, stop);
            Check(Get(p, "desired") == null, stop + " retires activity");
        }

        using (var peer = new Peer())
        {
            Set(p, "desired", "In Gravity Test Range");
            Task session = Session(p, peer);
            await Until(() => peer.Activities.Length == 1);
            JObject handshake = JObject.Parse(Encoding.UTF8.GetString(peer.Output.First().Bytes));
            Check((string)handshake["client_id"] == NativeDiscordPresence.ApplicationId, "dedicated QUB3 application");
            JObject activity = (JObject)peer.Activities[0]["args"]["activity"];
            Check((int)activity["type"] == 0 && (string)activity["details"] == "QUB3", "playing activity type");
            Check((string)activity["state"] == "In Gravity Test Range", "sector only");
            Check(activity["assets"] == null, "unverified artwork omitted");
            Check(activity.Properties().Select(x => x.Name).OrderBy(x => x).SequenceEqual(new[] { "details", "state", "timestamps", "type" }), "no account, ship, coordinate or join fields");
            byte[] ping = { 0, 42, 255, 17 };
            peer.Deliver(3, ping);
            await Until(() => peer.Output.Any(x => x.Op == 4));
            Check(peer.Output.First(x => x.Op == 4).Bytes.SequenceEqual(ping), "ping echoes bytes, not assumed JSON");
            Call(p, "OnDisable");
            await session.WaitAsync(TimeSpan.FromSeconds(3));
            Check(peer.Activities.Length == 2 && peer.Activities.Last()["args"]["activity"].Type == JTokenType.Null, "opt-out sends explicit clear");
        }
        // A restarted desktop connection must handshake and publish afresh.
        using (var peer = new Peer())
        {
            Set(p, "desired", "Hanging out at the Hub");
            Task session = Session(p, peer);
            await Until(() => peer.Activities.Length == 1);
            Check((string)peer.Activities[0]["args"]["activity"]["state"] == "Hanging out at the Hub", "fresh session uses current sector");
            peer.Deliver(2, "{}");
            await session.WaitAsync(TimeSpan.FromSeconds(3));
        }
        using (var peer = new Peer { Ready = false })
        {
            Set(p, "desired", "In Gravity Test Range");
            Task session = Session(p, peer);
            peer.Deliver(1, "{\"cmd\":\"DISPATCH\",\"evt\":\"ERROR\"}");
            await session.WaitAsync(TimeSpan.FromSeconds(3));
            Check(peer.Activities.Length == 0, "error never publishes activity");
        }
        using (var peer = new Peer { Ready = false })
        {
            Set(p, "desired", "In Gravity Test Range");
            Task session = Session(p, peer);
            await session.WaitAsync(TimeSpan.FromSeconds(7));
            Check(peer.Activities.Length == 0, "silent desktop hits handshake deadline");
        }
        Console.WriteLine("PASS " + count + " opt-in lifecycle, branded activity, fragmented IPC, ping, clear, reconnect and timeout checks; no desktop connection");
    }
}

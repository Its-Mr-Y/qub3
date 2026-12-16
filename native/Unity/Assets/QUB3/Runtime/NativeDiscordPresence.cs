using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Qub3.UnityClient
{
    // Optional desktop Rich Presence via https://docs.discord.com/developers/topics/rpc
    // Only game-authored public activity labels belong here. No bot token, account
    // data, join secrets, RPC authorizations or server connection are needed.
    public sealed class NativeDiscordPresence : MonoBehaviour
    {
        public Func<string> PresenceSource;
        public const string ApplicationId = "1582802308234743961";
        const int Handshake = 0, Frame = 1, Close = 2, Ping = 3, Pong = 4;
        float nextSample, nextAttempt;
        volatile string desired;
        Task worker;

        void Update()
        {
            if (Application.isBatchMode) { desired = null; return; }
            float now = Time.realtimeSinceStartup;
            if (now < nextSample) return;
            nextSample = now + .5f;
            try
            {
                string value = PresenceSource?.Invoke();
                desired = string.IsNullOrWhiteSpace(value) || Encoding.UTF8.GetByteCount(value) > 128 ? null : value;
                if (desired == null || (worker != null && !worker.IsCompleted) || now < nextAttempt) return;
                nextAttempt = now + 20f;
                worker = Task.Run(Connect);
            }
            catch (Exception) { desired = null; }
        }

        void OnDisable() { desired = null; }
        void OnApplicationQuit() { desired = null; }
        void OnDestroy() { desired = null; }

        // Every IPC operation stays off Unity's main thread, including connection
        // attempts when Discord is not running. Disconnects are retried by Update.
        async Task Connect()
        {
            try
            {
                using (var process = Process.GetCurrentProcess())
                using (var stream = OpenLocal())
                {
                    if (stream == null || desired == null) return;
                    await Session(stream, process.Id).ConfigureAwait(false);
                }
            }
            catch (Exception) { /* Optional IPC. Never log desktop RPC data. */ }
        }

        Stream OpenLocal()
        {
            bool windows = Path.DirectorySeparatorChar == '\\';
            string directory = null;
            if (!windows)
            {
                foreach (string variable in new[] { "XDG_RUNTIME_DIR", "TMPDIR", "TMP", "TEMP" })
                {
                    string path = Environment.GetEnvironmentVariable(variable);
                    if (!string.IsNullOrEmpty(path) && Path.IsPathRooted(path)) { directory = path; break; }
                }
                directory = directory ?? "/tmp";
            }
            for (int index = 0; index < 10 && desired != null; index++)
            {
                string name = "discord-ipc-" + index;
                if (windows)
                {
                    var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
                    try { pipe.Connect(80); return pipe; }
                    catch (TimeoutException) { pipe.Dispose(); }
                    catch (IOException) { pipe.Dispose(); }
                    catch { pipe.Dispose(); throw; }
                }
                else
                {
                    var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                    try
                    {
                        socket.Connect(new LocalEndpoint(Path.Combine(directory, name)));
                        return new NetworkStream(socket, true);
                    }
                    catch (SocketException) { socket.Dispose(); }
                    catch { socket.Dispose(); throw; }
                }
            }
            return null;
        }

        // Unity's Mono profiles do not consistently expose UnixDomainSocketEndPoint.
        sealed class LocalEndpoint : EndPoint
        {
            readonly byte[] path;
            public LocalEndpoint(string path) { this.path = Encoding.UTF8.GetBytes(path); }
            public override AddressFamily AddressFamily => AddressFamily.Unix;
            public override SocketAddress Serialize()
            {
                var address = new SocketAddress(AddressFamily.Unix, 2 + path.Length + 1);
                for (int i = 0; i < path.Length; i++) address[i + 2] = path[i];
                return address;
            }
            public override EndPoint Create(SocketAddress address) => this;
        }

        async Task Session(Stream stream, int pid)
        {
            Send(stream, Handshake, Encode(new JObject { ["v"] = 1, ["client_id"] = ApplicationId }));
            var clock = Stopwatch.StartNew();
            long started = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long deadline = 5000, nextPublish = 0;
            string last = null, pending = null;
            bool ready = false;
            var incoming = ReadFrame(stream);
            while (desired != null)
            {
                if (incoming.IsCompleted)
                {
                    var message = await incoming.ConfigureAwait(false);
                    if (message == null || message.Op == Close) return;
                    if (message.Op == Ping) Send(stream, Pong, message.Bytes);
                    else if (message.Op == Frame)
                    {
                        var json = JObject.Parse(Encoding.UTF8.GetString(message.Bytes));
                        string evt = (string)json["evt"];
                        if (evt == "ERROR") return;
                        if (evt == "READY" && (string)json["cmd"] == "DISPATCH") ready = true;
                        if (pending != null && (string)json["nonce"] == pending && (string)json["cmd"] == "SET_ACTIVITY")
                            pending = null;
                    }
                    incoming = ReadFrame(stream);
                }
                long ms = clock.ElapsedMilliseconds;
                if ((!ready || pending != null) && ms >= deadline) return;
                string label = desired;
                if (ready && pending == null && label != null && label != last && ms >= nextPublish)
                {
                    pending = Publish(stream, pid, label, started);
                    last = label;
                    nextPublish = ms + 5000;
                    deadline = ms + 10000;
                }
                await Task.WhenAny(incoming, Task.Delay(500)).ConfigureAwait(false);
            }
            if (last != null) Publish(stream, pid, null, started);
        }

        static string Publish(Stream stream, int pid, string label, long started)
        {
            string nonce = Guid.NewGuid().ToString("N");
            JObject activity = label == null ? null : new JObject
            {
                ["type"] = 0, ["details"] = "QUB3", ["state"] = label,
                // Artwork is omitted until an asset exists on the dedicated QUB3 app.
                ["timestamps"] = new JObject { ["start"] = started }
            };
            Send(stream, Frame, Encode(new JObject
            {
                ["cmd"] = "SET_ACTIVITY", ["nonce"] = nonce,
                ["args"] = new JObject { ["pid"] = pid, ["activity"] = activity }
            }));
            return nonce;
        }

        static byte[] Encode(JObject data) => Encoding.UTF8.GetBytes(data.ToString(Formatting.None));

        // Discord frames have two little-endian 32-bit header fields.
        static void Send(Stream stream, int op, byte[] data)
        {
            var packet = new byte[8 + data.Length];
            packet[0] = (byte)op;
            for (int i = 0; i < 4; i++) packet[4 + i] = (byte)(data.Length >> (8 * i));
            Buffer.BlockCopy(data, 0, packet, 8, data.Length);
            stream.Write(packet, 0, packet.Length);
        }

        sealed class Message { public int Op; public byte[] Bytes; }
        static async Task<Message> ReadFrame(Stream stream)
        {
            try
            {
                byte[] header = new byte[8];
                await ReadAll(stream, header).ConfigureAwait(false);
                int length = header[4] | header[5] << 8 | header[6] << 16 | header[7] << 24;
                if (length < 0 || length > 65536 || header[0] > Pong || (header[1] | header[2] | header[3]) != 0)
                    return null;
                var bytes = new byte[length];
                await ReadAll(stream, bytes).ConfigureAwait(false);
                return new Message { Op = header[0], Bytes = bytes };
            }
            catch (Exception) { return null; } // Includes closing a connection while a read is pending.
        }

        static async Task ReadAll(Stream stream, byte[] data)
        {
            for (int offset = 0; offset < data.Length; )
            {
                int n = await stream.ReadAsync(data, offset, data.Length - offset).ConfigureAwait(false);
                if (n == 0) throw new EndOfStreamException();
                offset += n;
            }
        }
    }
}

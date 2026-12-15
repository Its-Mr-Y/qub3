using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Qub3.Native
{
    // Minimal steam_api64.dll flat-API wrapper. Every call is guarded: a missing DLL, no Steam client, failed init
    // or --no-steam leaves Available=false and the game plays as a guest.
    public sealed class NativeSteam
    {
        const string Dll = "steam_api64";
        const int WebApiTicketCallback = 168; // GetTicketForWebApiResponse_t (k_iSteamUserCallbacks + 68)
        const int OverlayCallback = 331; // GameOverlayActivated_t { uint8 m_bActive; ... }
        public const string Identity = "qub3"; // must match server STEAM_IDENTITY

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_InitFlat(byte[] errMsg);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_Shutdown();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_SteamUser_v023();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_SteamFriends_v017();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamFriends_GetPersonaName(IntPtr self);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern byte SteamAPI_ISteamFriends_SetRichPresence(IntPtr self, byte[] key, byte[] value);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern uint SteamAPI_ISteamUser_GetAuthTicketForWebApi(IntPtr self, byte[] identity);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ISteamUser_CancelAuthTicket(IntPtr self, uint ticket);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ManualDispatch_Init();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_GetHSteamPipe();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ManualDispatch_RunFrame(int pipe);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern byte SteamAPI_ManualDispatch_GetNextCallback(int pipe, IntPtr msg);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ManualDispatch_FreeLastCallback(int pipe);

        [StructLayout(LayoutKind.Sequential)]
        struct CallbackMsg { public int User; public int Callback; public IntPtr Param; public int Size; }

        IntPtr user, friends;
        int pipe;
        bool dead;
        uint pendingTicket;
        string readyHex;
        uint usedTicket; // handed to the last hello; cancelled when the next one is taken
        bool ticketPending;
        string lastPresence;

        public bool Available { get; private set; }
        public string Error { get; private set; }
        public string PersonaName { get; private set; }
        // True while the Steam overlay (Shift+Tab) is open; the host mutes audio and frees the cursor meanwhile.
        public bool OverlayActive { get; private set; }

        static byte[] Utf8Z(string s)
        {
            var b = Encoding.UTF8.GetBytes(s ?? "");
            var r = new byte[b.Length + 1];
            Buffer.BlockCopy(b, 0, r, 0, b.Length);
            return r;
        }

        public bool TryInit()
        {
            try
            {
                var err = new byte[1024];
                int r = SteamAPI_InitFlat(err);
                if (r != 0)
                {
                    int n = Array.IndexOf(err, (byte)0);
                    Error = "init failed (" + r + ") " + Encoding.UTF8.GetString(err, 0, n < 0 ? 0 : n);
                    return false;
                }
                SteamAPI_ManualDispatch_Init(); // ticket result arrives as a callback; pumped in Pump()
                pipe = SteamAPI_GetHSteamPipe();
                user = SteamAPI_SteamUser_v023();
                friends = SteamAPI_SteamFriends_v017();
                if (user == IntPtr.Zero || friends == IntPtr.Zero) { Error = "interfaces unavailable"; SteamAPI_Shutdown(); return false; }
                IntPtr np = SteamAPI_ISteamFriends_GetPersonaName(friends);
                PersonaName = Utf8(np);
                Available = true;
                RequestTicket();
                return true;
            }
            catch (Exception e) // DllNotFound, EntryPointNotFound, BadImage...
            {
                Error = e.GetType().Name + ": " + e.Message;
                Available = false;
                return false;
            }
        }

        // Steam strings are UTF-8 (PtrToStringAnsi would garble non-Latin persona names).
        static string Utf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            int n = 0;
            while (n < 1024 && Marshal.ReadByte(p, n) != 0) n++;
            var b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return Encoding.UTF8.GetString(b);
        }

        void RequestTicket()
        {
            try
            {
                uint h = SteamAPI_ISteamUser_GetAuthTicketForWebApi(user, Utf8Z(Identity));
                lock (this) { pendingTicket = h; ticketPending = h != 0; }
            }
            catch (Exception e) { Fail(e); }
        }

        // Thread-safe: a ticket was requested and Steam has not answered yet.
        public bool TicketPending { get { lock (this) return Available && ticketPending; } }

        // Call every frame from the main thread.
        public void Pump()
        {
            if (!Available) return;
            try
            {
                SteamAPI_ManualDispatch_RunFrame(pipe);
                IntPtr buf = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(CallbackMsg)));
                try
                {
                    while (SteamAPI_ManualDispatch_GetNextCallback(pipe, buf) != 0)
                    {
                        var m = (CallbackMsg)Marshal.PtrToStructure(buf, typeof(CallbackMsg));
                        if (m.Callback == OverlayCallback && m.Param != IntPtr.Zero && m.Size >= 1)
                            OverlayActive = Marshal.ReadByte(m.Param, 0) != 0;
                        if (m.Callback == WebApiTicketCallback && m.Param != IntPtr.Zero && m.Size >= 12)
                        {
                            uint h = (uint)Marshal.ReadInt32(m.Param, 0);
                            int result = Marshal.ReadInt32(m.Param, 4);
                            int cb = Marshal.ReadInt32(m.Param, 8);
                            if (h == pendingTicket && (result != 1 || cb <= 0 || cb > 2560 || m.Size < 12 + cb))
                                lock (this) ticketPending = false; // refused: the next hello goes out as a guest
                            else if (h == pendingTicket)
                            {
                                var bytes = new byte[cb];
                                Marshal.Copy(m.Param + 12, bytes, 0, cb);
                                var sb = new StringBuilder(cb * 2);
                                foreach (byte b in bytes) sb.Append(b.ToString("x2"));
                                lock (this) { readyHex = sb.ToString(); ticketPending = false; }
                            }
                        }
                        SteamAPI_ManualDispatch_FreeLastCallback(pipe);
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
                bool need;
                lock (this) need = refresh;
                if (need)
                {
                    uint old;
                    lock (this) { refresh = false; old = usedTicket; usedTicket = pendingTicket; }
                    if (old != 0) SteamAPI_ISteamUser_CancelAuthTicket(user, old);
                    RequestTicket();
                }
            }
            catch (Exception e) { Fail(e); }
        }

        bool refresh;

        // Thread-safe: hands out the ready ticket once (tickets are single-use per connection) and asks for a fresh one.
        public SteamIdentity TakeIdentity()
        {
            lock (this)
            {
                if (!Available || readyHex == null) return null;
                var id = new SteamIdentity { Ticket = readyHex, Name = PersonaName };
                readyHex = null; refresh = ticketPending = true;
                return id;
            }
        }

        public void SetPresence(string text)
        {
            if (!Available || text == null || text == lastPresence) return;
            try
            {
                SteamAPI_ISteamFriends_SetRichPresence(friends, Utf8Z("status"), Utf8Z(text));
                lastPresence = text;
            }
            catch (Exception e) { Fail(e); }
        }

        void Fail(Exception e) { Error = e.GetType().Name + ": " + e.Message; Available = false; }

        public void Shutdown()
        {
            if (dead) return;
            dead = true;
            if (!Available) return;
            Available = false;
            try
            {
                if (usedTicket != 0 && usedTicket != pendingTicket) SteamAPI_ISteamUser_CancelAuthTicket(user, usedTicket);
                if (pendingTicket != 0) SteamAPI_ISteamUser_CancelAuthTicket(user, pendingTicket);
                SteamAPI_Shutdown();
            }
            catch (Exception) { }
        }
    }
}

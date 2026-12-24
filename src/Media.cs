using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaDock
{
    // One background MTA owns every COM reference. The UI only sees snapshots.
    internal sealed class Media : IDisposable
    {
        sealed class Track
        {
            public bool Active, Playing, Seekable;
            public string Source = "", Title = "", Artist = "";
            public byte[] Art;
            public DateTime CheckArtAfter;
            public double Progress = -1;
            public long Start, End, Lower, Upper;
        }

        volatile Track current = new Track();
        volatile int volume = -1;
        volatile bool muted, stopping;
        public bool HasSession { get { return current.Active; } }
        public string Title { get { return current.Title; } }
        public string Artist { get { return current.Artist; } }
        public byte[] Art { get { return current.Art; } }
        public bool Playing { get { return current.Playing; } }
        public double Progress { get { return current.Progress; } }
        public bool CanSeek { get { return current.Seekable; } }
        public int Volume { get { return volume; } }
        public bool Muted { get { return muted; } }
        public event Action Changed; // worker thread; subscribe via Control.BeginInvoke

        enum Op { Poll, Play, Next, Previous, Seek, Mute, Adjust, Set }
        struct Work { public Op Kind; public double Value; public Track Target; }
        readonly List<Work> queue = new List<Work>();
        bool needPoll;

        public Media()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) { stopping = true; return; }
            var thread = new Thread(Run) { IsBackground = true, Name = "LumaDock.Audio" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
            Poll();
        }

        public void Poll() { Post(Op.Poll); }
        public void PlayPause() { Post(Op.Play); }
        public void Next() { Post(Op.Next); }
        public void Previous() { Post(Op.Previous); }
        public void Seek(double fraction)
        {
            Track target = current;
            if (target.Seekable && !Double.IsNaN(fraction)) Post(Op.Seek, Clamp(fraction), target);
        }
        public Action<double> SeekGesture()
        {
            // Every move of one pointer drag stays bound to its initial track.
            Track target=current;
            if(!target.Seekable)return null;
            return delegate(double fraction){
                if(!Double.IsNaN(fraction))Post(Op.Seek,Clamp(fraction),target);
            };
        }
        public void ToggleMute() { Post(Op.Mute); }
        public void Adjust(int delta) { if (delta != 0) Post(Op.Adjust, PercentDelta(delta)); }
        public void SetVolume(int percent) { Post(Op.Set, Math.Max(0, Math.Min(100, percent))); }

        static double Clamp(double x) { return Math.Max(0, Math.Min(1, x)); }
        static double PercentDelta(double x) { return Math.Max(-100, Math.Min(100, x)); }

        void Post(Op op, double value = 0, Track target = null)
        {
            lock (queue)
            {
                if (stopping) return;
                if (op == Op.Poll) needPoll = true;
                else
                {
                    // Coalesce rapid slider drags. Button clicks keep their order.
                    int last = queue.Count - 1;
                    if (last >= 0 && queue[last].Kind == op && (op == Op.Set || op == Op.Seek || op == Op.Adjust))
                    {
                        if (op == Op.Adjust) value = PercentDelta(value + queue[last].Value);
                        queue.RemoveAt(last);
                    }
                    if (queue.Count < 32) queue.Add(new Work { Kind = op, Value = value, Target = target });
                }
                Monitor.Pulse(queue);
            }
        }

        public void Dispose()
        {
            lock (queue) { stopping = true; queue.Clear(); Monitor.Pulse(queue); }
        }

        void Run()
        {
            bool initialized = false;
            try
            {
                try { initialized = RoInitialize(1) >= 0; } catch { }
                while (!stopping)
                {
                    Work work = new Work { Kind = Op.Poll };
                    lock (queue)
                    {
                        while (queue.Count == 0 && !needPoll && !stopping) Monitor.Wait(queue);
                        if (stopping) break;
                        if (queue.Count > 0) { work = queue[0]; queue.RemoveAt(0); }
                        else needPoll = false;
                    }
                    try
                    {
                        int oldVolume = volume;
                        bool oldMute = muted;
                        Track before = current;
                        if (work.Kind == Op.Poll || work.Kind >= Op.Mute) Audio(work);
                        if (work.Kind == Op.Poll) current = ReadTrack();
                        else if (work.Kind < Op.Mute) { Transport(work); Poll(); }
                        Track after = current;
                        bool changed = volume != oldVolume || muted != oldMute ||
                            before.Active != after.Active || before.Playing != after.Playing ||
                            before.Seekable != after.Seekable || before.Progress != after.Progress ||
                            before.Title != after.Title || before.Artist != after.Artist || before.Art != after.Art;
                        var callback = Changed;
                        if (changed && callback != null && !stopping) callback();
                    }
                    catch (Exception) { /* A device or the window may disappear at any point. */ }
                }
            }
            finally
            {
                if (manager != null) manager.Dispose();
                if (initialized) RoUninitialize();
            }
        }

        // COM vtable positions include the 3 slots of IUnknown, or the 6 of IInspectable.
        // Each Ptr owns a single returned reference. No runtime callable wrappers are shared.
        sealed class Ptr : IDisposable
        {
            public IntPtr Handle;
            public Ptr(IntPtr p) { Handle = p; }
            public void Dispose()
            {
                if (Handle != IntPtr.Zero) Marshal.Release(Handle);
                Handle = IntPtr.Zero;
            }
            public T Slot<T>(int slot) where T : class
            {
                if (Handle == IntPtr.Zero) throw new InvalidOperationException();
                IntPtr entry = Marshal.ReadIntPtr(Marshal.ReadIntPtr(Handle), slot * IntPtr.Size);
                return (T)(object)Marshal.GetDelegateForFunctionPointer(entry, typeof(T));
            }
            public IntPtr Raw(int slot)
            {
                IntPtr p;
                Check(Slot<GetPtr>(slot)(Handle, out p));
                return p;
            }
            public Ptr Get(int slot) { return new Ptr(Raw(slot)); }
            public Ptr Query(Guid iid)
            {
                if (Handle == IntPtr.Zero) throw new InvalidOperationException();
                IntPtr p;
                Check(Marshal.QueryInterface(Handle, ref iid, out p));
                return new Ptr(p);
            }
            public int Int(int slot) { int n; Check(Slot<GetInt>(slot)(Handle, out n)); return n; }
            public long Ticks(int slot) { long n; Check(Slot<GetTicks>(slot)(Handle, out n)); return n; }
            public bool Boolean(int slot) { byte n; Check(Slot<GetBool>(slot)(Handle, out n)); return n != 0; }
            public string Text(int slot)
            {
                IntPtr h = Raw(slot);
                if (h == IntPtr.Zero) return "";
                try
                {
                    uint n;
                    IntPtr str = WindowsGetStringRawBuffer(h, out n);
                    string s = Marshal.PtrToStringUni(str, (int)Math.Min(n, 512u)) ?? "";
                    return s.Replace('\r', ' ').Replace('\n', ' ').Replace('\0', ' ').Trim();
                }
                finally { WindowsDeleteString(h); }
            }
        }

        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        delegate int GetPtr(IntPtr self, out IntPtr p);
        delegate int GetInt(IntPtr self, out int n);
        delegate int GetBool(IntPtr self, out byte b);
        delegate int GetTicks(IntPtr self, out long ticks);
        delegate int GetDouble(IntPtr self, out double value);
        delegate int RequestSeek(IntPtr self, long ticks, out IntPtr operation);
        delegate int GetDefault(IntPtr self, int flow, int role, out IntPtr device);
        delegate int Activate(IntPtr self, ref Guid iid, uint context, IntPtr args, out IntPtr endpoint);
        delegate int GetScalar(IntPtr self, out float value);
        delegate int SetScalar(IntPtr self, float value, IntPtr context);
        delegate int SetMute(IntPtr self, int mute, IntPtr context);
        delegate int ReadBytes(IntPtr self, [Out] byte[] bytes, int length, out int actual);

        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr result);
        [DllImport("shcore.dll")] static extern int CreateStreamOverRandomAccessStream(IntPtr stream, ref Guid iid, out IntPtr result);
        [DllImport("combase.dll")] static extern int RoInitialize(uint type);
        [DllImport("combase.dll")] static extern void RoUninitialize();
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int WindowsCreateString(string text, int length, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr h, out uint length);
        [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

        static void MediaKey(byte key)
        {
            keybd_event(key, 0, 1, UIntPtr.Zero); // extended key down/up
            keybd_event(key, 0, 3, UIntPtr.Zero);
        }

        // Resolve the current output each time, including after a headset hot-swap.
        static Ptr DefaultOutput()
        {
            Guid cls = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
            Guid iid = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
            Guid volumeId = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
            IntPtr enumerator, device, endpoint;
            Check(CoCreateInstance(ref cls, IntPtr.Zero, 23, ref iid, out enumerator));
            using (var devices = new Ptr(enumerator))
            {
                Check(devices.Slot<GetDefault>(4)(enumerator, 0, 0, out device)); // render, console
                using (var output = new Ptr(device))
                {
                    Check(output.Slot<Activate>(3)(device, ref volumeId, 23, IntPtr.Zero, out endpoint));
                    return new Ptr(endpoint);
                }
            }
        }

        static int ReadVolume(Ptr output)
        {
            float scalar;
            Check(output.Slot<GetScalar>(9)(output.Handle, out scalar));
            return (int)Math.Round(100 * Clamp(scalar));
        }

        void Audio(Work work)
        {
            bool applied = false;
            try
            {
                using (Ptr output = DefaultOutput())
                {
                    IntPtr p = output.Handle;
                    if (work.Kind == Op.Mute)
                    {
                        Check(output.Slot<SetMute>(14)(p, output.Int(15) == 0 ? 1 : 0, IntPtr.Zero));
                        applied = true;
                    }
                    if (work.Kind == Op.Set || (work.Kind == Op.Adjust && work.Value != 0))
                    {
                        double goal = work.Kind == Op.Set ? work.Value : ReadVolume(output) + work.Value;
                        Check(output.Slot<SetScalar>(7)(p, (float)Clamp(goal / 100), IntPtr.Zero));
                        applied = true;
                        if (goal > 0 && output.Int(15) != 0)
                            Check(output.Slot<SetMute>(14)(p, 0, IntPtr.Zero));
                    }
                    volume = ReadVolume(output);
                    muted = output.Int(15) != 0;
                }
            }
            catch
            {
                volume = -1; muted = false;
                if (applied || stopping) return;
                if (work.Kind == Op.Mute) MediaKey(0xAD);
                if (work.Kind == Op.Adjust)
                    for (int i = 0; i < Math.Abs(work.Value) && !stopping; i += 2)
                        MediaKey(work.Value > 0 ? (byte)0xAF : (byte)0xAE);
            }
        }

        // Windows.Media.Control (Windows 10 1809+). Use the stock ABI so the app
        // does not need a Windows SDK, WinMD reference or a PowerShell helper.
        Ptr manager;
        DateTime retryAfter;

        const int Pending = 0, Complete = 1;
        int WaitFor(Ptr operation)
        {
            Guid iid = new Guid("00000036-0000-0000-C000-000000000046"); // IAsyncInfo
            using (Ptr info = operation.Query(iid))
            {
                var timer = Stopwatch.StartNew();
                while (!stopping && timer.ElapsedMilliseconds < 1200)
                {
                    int status = info.Int(7); // Started, Completed, Canceled, Error
                    if (status != Pending) return status;
                    Thread.Sleep(10);
                }
            }
            return Pending;
        }

        Ptr OpenManager()
        {
            const string type = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
            Guid statics = new Guid("2050C4EE-11A0-57DE-AED7-C97C70338245");
            IntPtr name, factory;
            Check(WindowsCreateString(type, type.Length, out name));
            try { Check(RoGetActivationFactory(name, ref statics, out factory)); }
            finally { WindowsDeleteString(name); }
            using (var f = new Ptr(factory))
            using (Ptr op = f.Get(6))  // RequestAsync
            {
                if (WaitFor(op) != Complete) throw new TimeoutException();
                return op.Get(8);   // IAsyncOperation<T>.GetResults
            }
        }

        Ptr Session()
        {
            if (manager == null && DateTime.UtcNow < retryAfter) return new Ptr(IntPtr.Zero);
            try
            {
                if (manager == null) manager = OpenManager();
                return manager.Get(6);
            }
            catch
            {
                if (manager != null) manager.Dispose();
                manager = null;
                retryAfter = DateTime.UtcNow.AddSeconds(15);
                return new Ptr(IntPtr.Zero);
            }
        }

        // Keep only this track's thumbnail. IRandomAccessStream.Size lets us cap
        // the allocation before asking IStream.Read to copy the encoded bytes.
        byte[] ReadArt(Ptr properties)
        {
            using (Ptr image = properties.Get(15))
            {
                if (image.Handle == IntPtr.Zero) return null;
                using (Ptr op = image.Get(6)) // IRandomAccessStreamReference.OpenReadAsync
                {
                    if (WaitFor(op) != Complete) return null;
                    using (Ptr raw = op.Get(8))
                    using (Ptr random = raw.Query(new Guid("905A0FE1-BC53-11DF-8C49-001E4FC686DA")))
                    {
                        long size = random.Ticks(6);
                        if (size < 8 || size > 4 * 1024 * 1024) return null;
                        var iid = new Guid("0000000C-0000-0000-C000-000000000046");
                        IntPtr p;
                        Check(CreateStreamOverRandomAccessStream(random.Handle, ref iid, out p));
                        using (var stream = new Ptr(p))
                        {
                            int actual;
                            var bytes = new byte[(int)size];
                            Check(stream.Slot<ReadBytes>(3)(p, bytes, bytes.Length, out actual));
                            return actual == bytes.Length ? bytes : null;
                        }
                    }
                }
            }
        }

        static string SourceApp(Ptr session)
        {
            try { return session.Text(6); } // SourceAppUserModelId
            catch { return ""; }
        }

        static void Metadata(Track t, Ptr properties)
        {
            t.Title = properties.Text(6);
            t.Artist = properties.Text(9);
            if (t.Artist.Length == 0) t.Artist = properties.Text(8);
        }

        Track ReadTrack()
        {
            var t = new Track();
            using (Ptr session = Session())
            {
                if (session.Handle == IntPtr.Zero) return t;
                t.Active = true;
                t.Source = SourceApp(session);
                try
                {
                    using (Ptr op = session.Get(7)) // TryGetMediaPropertiesAsync
                    {
                        if (WaitFor(op) == Complete)
                        using (Ptr properties = op.Get(8))
                        {
                            Metadata(t, properties);
                            Track last = current;
                            if (t.Source == last.Source && t.Title == last.Title && t.Artist == last.Artist)
                            {
                                t.Art = last.Art;
                                t.CheckArtAfter = last.CheckArtAfter;
                            }
                            if (t.Art == null && !stopping && DateTime.UtcNow >= t.CheckArtAfter)
                            {
                                t.CheckArtAfter = DateTime.UtcNow.AddSeconds(15);
                                t.Art = ReadArt(properties);
                            }
                        }
                    }
                }
                catch { /* Players can withhold metadata. */ }
                try
                {
                    using (Ptr playback = session.Get(9))
                    {
                        t.Playing = playback.Int(7) == 4;
                        using (Ptr timeline = session.Get(8))
                        {
                            t.Start = timeline.Ticks(6);
                            t.End = timeline.Ticks(7);
                            double duration = (double)t.End - t.Start;
                            if (duration <= 0 || duration > TimeSpan.FromDays(365).Ticks) return t;
                            double position = timeline.Ticks(10);
                            if (t.Playing)
                            {
                                long updated = timeline.Ticks(11);
                                double delta = (double)DateTime.UtcNow.ToFileTimeUtc() - updated;
                                if (delta > 0 && delta <= duration) position += delta * Speed(playback);
                            }
                            t.Progress = Clamp((position - t.Start) / duration);
                            long min = timeline.Ticks(8), max = timeline.Ticks(9);
                            t.Lower = max > min ? Math.Max(min, t.Start) : t.Start;
                            t.Upper = max > min ? Math.Min(max, t.End) : t.End;
                            using (Ptr controls = playback.Get(6))
                                t.Seekable = t.Lower < t.Upper && controls.Boolean(20);
                        }
                    }
                }
                catch { /* A livestream need not expose a timeline. */ }
            }
            return t;
        }

        static double Speed(Ptr playback)
        {
            try
            {
                using (Ptr rate = playback.Get(10))
                {
                    double n;
                    if (rate.Handle != IntPtr.Zero && rate.Slot<GetDouble>(6)(rate.Handle, out n) >= 0 &&
                        !Double.IsNaN(n) && !Double.IsInfinity(n)) return n;
                }
            }
            catch { }
            return 1;
        }

        // A slider request can be delayed by a track change or a slow player.
        // Compare the displayed track with the live session before seeking.
        bool StillPlayingTrack(Ptr session, Track target)
        {
            if (target == null || !target.Seekable || target.Source != SourceApp(session)) return false;
            if (target.Title.Length != 0 || target.Artist.Length != 0)
            {
                using (Ptr op = session.Get(7))
                {
                    if (WaitFor(op) != Complete) return false;
                    var actual = new Track();
                    using (Ptr properties = op.Get(8)) Metadata(actual, properties);
                    if (actual.Title != target.Title || actual.Artist != target.Artist) return false;
                }
            }
            using (Ptr timeline = session.Get(8))
                if (target.Start != timeline.Ticks(6) || target.End != timeline.Ticks(7)) return false;
            using (Ptr playback = session.Get(9))
            using (Ptr controls = playback.Get(6)) return !stopping && controls.Boolean(20);
        }

        void Transport(Work work)
        {
            bool sent = false;
            try
            {
                using (Ptr session = Session())
                {
                    if (session.Handle != IntPtr.Zero)
                    {
                        if (work.Kind == Op.Seek)
                        {
                            Track t = work.Target;
                            if (!StillPlayingTrack(session, t)) return;
                            long ticks = t.Start + (long)((t.End - t.Start) * work.Value);
                            ticks = Math.Max(t.Lower, Math.Min(t.Upper, ticks));
                            IntPtr result;
                            Check(session.Slot<RequestSeek>(24)(session.Handle, ticks, out result));
                            using (Ptr op = new Ptr(result)) { if (WaitFor(op) == Complete) op.Boolean(8); }
                            return;
                        }
                        int slot = work.Kind == Op.Next ? 16 : work.Kind == Op.Previous ? 17 : 20;
                        using (Ptr op = session.Get(slot))
                        {
                            sent = op.Handle != IntPtr.Zero;
                            // A timeout may mean that a slow player accepted the command.
                            // Avoid a second toggle or skipping another song in that case.
                            if (sent)
                            {
                                int status = WaitFor(op);
                                if (status == Pending || (status == Complete && op.Boolean(8))) return;
                            }
                            sent = false;
                        }
                    }
                }
            }
            catch { if (sent) return; }
            if (stopping || work.Kind == Op.Seek) return;
            MediaKey(work.Kind == Op.Next ? (byte)0xB0 : work.Kind == Op.Previous ? (byte)0xB1 : (byte)0xB3);
        }
    }
}

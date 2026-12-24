using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaDock
{
    // One-shot Core Audio requests. No capture stream, timer or persistent COM object.
    internal sealed class Mic : IDisposable
    {
        sealed class State
        {
            public readonly string Id;
            public readonly bool Muted;
            public State(string id, bool muted) { Id = id; Muted = muted; }
        }

        static readonly State Unknown = new State(null, false);
        readonly object gate = new object();
        readonly bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        volatile State current = Unknown;
        volatile bool disposed, busy;
        bool running;
        State queued;
        public bool Available { get { return current.Id != null; } }
        public bool Muted { get { return current.Muted; } }
        public bool Busy { get { return busy; } }  // one explicit toggle pending
        public event Action Changed;               // use BeginInvoke on the UI thread

        public void Poll() { Request(false); }
        public void Toggle() { Request(true); }

        void Request(bool toggle)
        {
            lock (gate)
            {
                if (!windows || disposed || busy || (running && !toggle)) return;
                // A poll carries no target. A toggle remembers what was visible
                // when clicked, even if a refresh is already in progress.
                State target = toggle ? current : null;
                if (toggle) busy = true;
                if (running) { queued = target; return; }
                running = true;
                try
                {
                    if (ThreadPool.QueueUserWorkItem(Run, target)) return;
                }
                catch (Exception) { }
                running = busy = false;
            }
        }

        void Run(object arg)
        {
            State target = (State)arg;
            // At most a poll followed by one user-requested change.
            do
            {
                State result = Unknown;
                if (!disposed)
                {
                    try { result = Query(target); }
                    catch (Exception) { /* Unavailable device or a denied operation. Never retry a write. */ }
                }
                Action callback;
                lock (gate)
                {
                    if (disposed) { running = busy = false; return; }
                    bool changed = target != null || result.Id != current.Id || result.Muted != current.Muted;
                    current = result;
                    if (target != null) busy = false;
                    callback = changed ? Changed : null;
                    target = queued;
                    queued = null;
                    running = target != null;
                }
                if (!disposed && callback != null)
                {
                    try { callback(); }
                    catch (Exception) { /* The owning form may be closing. */ }
                }
            } while (target != null && !disposed);
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                busy = false;
                queued = null;
                current = Unknown;
                Changed = null;
            }
        }

        State Query(State target)
        {
            Check(CoInitializeEx(IntPtr.Zero, 0));  // COINIT_MULTITHREADED
            try
            {
                Guid clsid = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
                Guid iid = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");
                IntPtr devices;
                Check(CoCreateInstance(ref clsid, IntPtr.Zero, 23, ref iid, out devices));
                using (var list = new Ptr(devices))
                {
                    using (Ptr device = DefaultMic(list))
                    using (Ptr volume = Endpoint(device))
                    {
                        var before = new State(Id(device), ReadMute(volume));
                        if (target == null || disposed) return before;
                        // Never carry an old click across a default device switch.
                        if (target.Id == null || target.Id != before.Id) return before;
                        // If another app already made the requested change, leave it.
                        bool desired = !target.Muted;
                        if (before.Muted == desired) return before;
                        using (Ptr verify = DefaultMic(list))
                        {
                            if (Id(verify) == before.Id && !disposed)
                                Check(volume.Slot<SetMute>(14)(volume.Handle, desired ? 1 : 0, IntPtr.Zero));
                        }
                    }
                    // Report what the actual default endpoint says, never an optimistic icon.
                    using (Ptr device = DefaultMic(list))
                    using (Ptr volume = Endpoint(device))
                        return new State(Id(device), ReadMute(volume));
                }
            }
            finally { CoUninitialize(); }
        }

        static Ptr DefaultMic(Ptr list)
        {
            IntPtr device;
            Check(list.Slot<GetDefault>(4)(list.Handle, 1, 0, out device)); // eCapture, eConsole
            return new Ptr(device);
        }

        static string Id(Ptr device)
        {
            IntPtr text;
            Check(device.Slot<GetId>(5)(device.Handle, out text));
            try
            {
                string id = Marshal.PtrToStringUni(text);
                if (string.IsNullOrEmpty(id)) throw new InvalidOperationException();
                return id;
            }
            finally { Marshal.FreeCoTaskMem(text); }
        }

        static Ptr Endpoint(Ptr device)
        {
            Guid iid = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A"); // IAudioEndpointVolume
            IntPtr endpoint;
            Check(device.Slot<Activate>(3)(device.Handle, ref iid, 23, IntPtr.Zero, out endpoint));
            return new Ptr(endpoint);
        }

        static bool ReadMute(Ptr volume)
        {
            int value;
            Check(volume.Slot<GetMute>(15)(volume.Handle, out value));
            return value != 0;
        }

        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr result);
        delegate int GetDefault(IntPtr self, int flow, int role, out IntPtr device);
        delegate int GetId(IntPtr self, out IntPtr id);
        delegate int Activate(IntPtr self, ref Guid iid, uint context, IntPtr args, out IntPtr endpoint);
        delegate int GetMute(IntPtr self, out int mute);
        delegate int SetMute(IntPtr self, int mute, IntPtr context);

        // Owned reference on the current MTA. Slots include IUnknown.
        sealed class Ptr : IDisposable
        {
            public readonly IntPtr Handle;
            public Ptr(IntPtr p)
            {
                if (p == IntPtr.Zero) throw new InvalidOperationException();
                Handle = p;
            }
            public T Slot<T>(int index) where T : class
            {
                IntPtr entry = Marshal.ReadIntPtr(Marshal.ReadIntPtr(Handle), index * IntPtr.Size);
                return (T)(object)Marshal.GetDelegateForFunctionPointer(entry, typeof(T));
            }
            public void Dispose() { Marshal.Release(Handle); }
        }
    }
}

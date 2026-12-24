using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaDock
{
    internal sealed class MixerItem
    {
        public string Id, Name;
        public int Volume;
        public bool Muted;
    }

    // Only the worker touches Core Audio. One enumeration serves all pending
    // slider positions and mute changes, and publishes a complete new snapshot.
    internal sealed class Mixer : IDisposable
    {
        sealed class Snapshot
        {
            public MixerItem[] Rows = new MixerItem[0];
            public string Error = "";
        }

        sealed class Change
        {
            public int Volume = -1;
            public bool Toggle;
        }

        readonly object gate = new object();
        Dictionary<string, Change> changes = new Dictionary<string, Change>();
        readonly Dictionary<string, string> processNames = new Dictionary<string, string>();
        volatile Snapshot latest = new Snapshot();
        volatile bool stopping;
        bool refresh;
        public MixerItem[] Items { get { return latest.Rows; } }
        public string Error { get { return latest.Error; } }
        public event Action Changed; // worker thread; subscribe via Control.BeginInvoke

        public Mixer()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                latest = new Snapshot { Error = "Микшер доступен в Windows" };
                stopping = true;
                return;
            }
            var thread = new Thread(Run) { IsBackground = true, Name = "LumaDock.Mixer" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Poll()
        {
            lock (gate)
            {
                if (stopping) return;
                refresh = true;
                Monitor.Pulse(gate);
            }
        }

        public void SetVolume(string id, int percent) { Post(id, Math.Min(100, Math.Max(0, percent))); }
        public void ToggleMute(string id) { Post(id, -1); }

        void Post(string id, int value)
        {
            if (string.IsNullOrEmpty(id)) return;
            lock (gate)
            {
                if (stopping) return;
                Change change;
                if (!changes.TryGetValue(id, out change))
                {
                    if (changes.Count >= 64 || !Array.Exists(latest.Rows, row => row.Id == id)) return;
                    changes.Add(id, change = new Change());
                }
                if (value < 0) change.Toggle = !change.Toggle;
                else change.Volume = value;
                Monitor.Pulse(gate);
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                stopping = true;
                changes.Clear();
                Monitor.Pulse(gate);
            }
        }

        void Run()
        {
            bool initialized = false;
            try
            {
                try { initialized = CoInitializeEx(IntPtr.Zero, 0) >= 0; } catch { }
                if (!initialized) { Publish(new Snapshot { Error = "Микшер недоступен" }); return; }
                while (!stopping)
                {
                    Dictionary<string, Change> batch;
                    lock (gate)
                    {
                        while (!stopping && !refresh && changes.Count == 0) Monitor.Wait(gate);
                        if (stopping) break;
                        refresh = false;
                        batch = changes;
                        changes = new Dictionary<string, Change>();
                    }
                    Snapshot next;
                    try { next = ReadSessions(batch); }
                    catch (Exception)
                    {
                        processNames.Clear();
                        next = new Snapshot { Error = "Устройство вывода недоступно" };
                    }
                    Publish(next);
                }
            }
            finally
            {
                stopping = true;
                if (initialized) CoUninitialize();
            }
        }

        void Publish(Snapshot next)
        {
            Snapshot before = latest;
            if (stopping || Same(before, next)) return;
            latest = next;
            var callback = Changed;
            if (callback != null && !stopping)
            {
                try { callback(); }
                catch (Exception) { /* The receiving window may be closing. */ }
            }
        }

        static bool Same(Snapshot a, Snapshot b)
        {
            if (a.Error != b.Error || a.Rows.Length != b.Rows.Length) return false;
            for (int i = 0; i < a.Rows.Length; ++i)
            {
                MixerItem x = a.Rows[i], y = b.Rows[i];
                if (x.Id != y.Id || x.Name != y.Name || x.Volume != y.Volume || x.Muted != y.Muted)
                    return false;
            }
            return true;
        }

        // Every input action resolves both the endpoint ID and the session
        // instance again. Neither enumeration indices nor PIDs are identities.
        Snapshot ReadSessions(Dictionary<string, Change> batch)
        {
            var rows = new List<MixerItem>();
            var seen = new HashSet<string>();
            int failures = 0;
            Guid cls = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");  // MMDeviceEnumerator
            Guid iid = new Guid("A95664D2-9614-4F35-A746-DE8DB63617E6");  // IMMDeviceEnumerator
            Guid manager = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"); // IAudioSessionManager2
            IntPtr enumerator, output, service;
            Check(CoCreateInstance(ref cls, IntPtr.Zero, 23, ref iid, out enumerator));
            using (var devices = new Ptr(enumerator))
            {
                Check(devices.Slot<GetDefault>(4)(enumerator, 0, 0, out output)); // eRender, eConsole
                using (var endpoint = new Ptr(output))
                {
                    string device = endpoint.Text(5);
                    if (device.Length == 0) throw new InvalidOperationException();
                    string prefix = device.Length.ToString(CultureInfo.InvariantCulture) + ":" + device;
                    Check(endpoint.Slot<Activate>(3)(output, ref manager, 23, IntPtr.Zero, out service));
                    using (var audio = new Ptr(service))
                    using (var sessions = new Ptr(audio.Raw(5)))
                    {
                        int count = sessions.Int(3);
                        if (count < 0 || count > 4096) throw new InvalidOperationException();
                        for (int i = 0; i < count && !stopping; ++i)
                        {
                            try
                            {
                                IntPtr session;
                                Check(sessions.Slot<GetSession>(4)(sessions.Handle, i, out session));
                                using (var control = new Ptr(session))
                                {
                                    if (control.Int(3) != 1) continue; // AudioSessionStateActive
                                    using (var info = control.Query(Control2))
                                    {
                                        string instance = info.Text(13); // GetSessionInstanceIdentifier
                                        if (instance.Length == 0) continue;
                                        string id = prefix + instance;
                                        if (!seen.Add(id)) continue;
                                        Change change;
                                        batch.TryGetValue(id, out change);
                                        using (var volume = control.Query(SimpleVolume))
                                        {
                                            var row = ReadVolume(volume, change);
                                            row.Id = id;
                                            row.Name = Label(info, id);
                                            rows.Add(row);
                                        }
                                    }
                                }
                            }
                            catch (Exception) { ++failures; } // Sessions may close during enumeration.
                        }
                        if (count > 0 && failures == count)
                        {
                            processNames.Clear();
                            return new Snapshot { Error = "Сеансы звука недоступны" };
                        }
                    }
                }
            }

            if (processNames.Count != 0)
                foreach (string key in new List<string>(processNames.Keys))
                    if (!seen.Contains(key)) processNames.Remove(key);

            // Preserve separate controls when one app opens independent streams.
            rows.Sort(delegate(MixerItem a, MixerItem b)
            {
                int difference = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                return difference != 0 ? difference : string.CompareOrdinal(a.Id, b.Id);
            });
            var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in rows)
            {
                int n;
                names.TryGetValue(row.Name, out n);
                names[row.Name] = n + 1;
                if (n != 0) row.Name += " · " + (n + 1);
            }
            return new Snapshot { Rows = rows.ToArray() };
        }

        MixerItem ReadVolume(Ptr volume, Change change)
        {
            IntPtr p = volume.Handle;
            if (change != null && !stopping)
            {
                if (change.Volume >= 0)
                    Check(volume.Slot<SetScalar>(3)(p, change.Volume * 0.01f, IntPtr.Zero));
                if (change.Toggle && !stopping)
                    Check(volume.Slot<SetMute>(5)(p, volume.Int(6) == 0 ? 1 : 0, IntPtr.Zero));
            }
            float scalar;
            Check(volume.Slot<GetScalar>(4)(p, out scalar));
            if (float.IsNaN(scalar)) throw new InvalidOperationException();
            return new MixerItem {
                Volume = (int)Math.Round(Math.Min(1, Math.Max(0, scalar)) * 100),
                Muted = volume.Int(6) != 0
            };
        }

        string Label(Ptr info, string id)
        {
            if (info.Slot<IsSystem>(15)(info.Handle) == 0) return "Системные звуки";
            try
            {
                string name = info.Text(4).Trim();
                if (name.Length > 0 && name[0] != '@')
                    return name.Substring(0, Math.Min(name.Length, 120)).Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
            }
            catch (Exception) { }
            // Most desktop sessions omit a display name. Avoid repeated process
            // lookups on every mouse move while the same session remains active.
            string processName;
            if (processNames.TryGetValue(id, out processName)) return processName;
            int pid = 0;
            try
            {
                pid = info.Int(14);
                if (pid > 0)
                    using (Process app = Process.GetProcessById(pid)) return processNames[id] = app.ProcessName;
            }
            catch (Exception) { /* A protected process may not reveal its name. */ }
            return processNames[id] = pid <= 0 ? "Приложение" : "Приложение " + pid;
        }

        static readonly Guid Control2 = new Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D");
        static readonly Guid SimpleVolume = new Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8");
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid clsid, IntPtr outer, uint context, ref Guid iid, out IntPtr result);
        delegate int GetDefault(IntPtr self, int flow, int role, out IntPtr device);
        delegate int Activate(IntPtr self, ref Guid iid, uint context, IntPtr args, out IntPtr service);
        delegate int GetSession(IntPtr self, int index, out IntPtr control);
        delegate int IsSystem(IntPtr self);
        delegate int GetPtr(IntPtr self, out IntPtr result);
        delegate int GetInt(IntPtr self, out int result);
        delegate int GetScalar(IntPtr self, out float value);
        delegate int SetScalar(IntPtr self, float value, IntPtr context);
        delegate int SetMute(IntPtr self, int mute, IntPtr context);

        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

        // Explicit reference ownership avoids keeping sessions alive between polls.
        // Slots include IUnknown and any base interface defined in audiopolicy.h.
        sealed class Ptr : IDisposable
        {
            public readonly IntPtr Handle;
            public Ptr(IntPtr p)
            {
                if (p == IntPtr.Zero) throw new InvalidOperationException();
                Handle = p;
            }
            public void Dispose() { Marshal.Release(Handle); }
            public T Slot<T>(int slot) where T : class
            {
                IntPtr entry = Marshal.ReadIntPtr(Marshal.ReadIntPtr(Handle), slot * IntPtr.Size);
                return (T)(object)Marshal.GetDelegateForFunctionPointer(entry, typeof(T));
            }
            public Ptr Query(Guid iid)
            {
                IntPtr result;
                Check(Marshal.QueryInterface(Handle, ref iid, out result));
                return new Ptr(result);
            }
            public int Int(int slot)
            {
                int value;
                Check(Slot<GetInt>(slot)(Handle, out value));
                return value;
            }
            public IntPtr Raw(int slot)
            {
                IntPtr result;
                Check(Slot<GetPtr>(slot)(Handle, out result));
                return result;
            }
            public string Text(int slot)
            {
                IntPtr p = Raw(slot);
                if (p == IntPtr.Zero) return "";
                try { return Marshal.PtrToStringUni(p) ?? ""; }
                finally { Marshal.FreeCoTaskMem(p); }
            }
        }
    }
}

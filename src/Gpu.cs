using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace LumaDock
{
    // One read-only NVML session, opened lazily while the System page is active.
    // No calls to the graphics driver or waits for its shutdown on the UI thread.
    internal sealed class Gpu : IDisposable
    {
        private sealed class Sample
        {
            public string Name = "";
            public int Load = -1, Temperature = -1;
            public double UsedGB = -1, TotalGB = -1;
            public bool Available { get { return Load >= 0 || Temperature >= 0 || TotalGB > 0; } }
        }

        private readonly object gate = new object();
        private volatile Sample current = new Sample();
        private bool disposed, requested, running;
        private long retryAt;
        private const int IdleMilliseconds = 8000;

        public bool Available { get { return current.Available; } }
        public string Name { get { return current.Name; } }
        public int Load { get { return current.Load; } }
        public int Temperature { get { return current.Temperature; } }
        public double UsedGB { get { return current.UsedGB; } }
        public double TotalGB { get { return current.TotalGB; } }
        public event Action Changed; // Worker thread. Marshal UI work with BeginInvoke.

        public Gpu() { }

        public void Poll()
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            lock (gate)
            {
                if (disposed || Stopwatch.GetTimestamp() < retryAt) return;
                requested = true;
                if (running) Monitor.Pulse(gate);
                else StartWorker();
            }
        }

        private void StartWorker()
        {
            try
            {
                Thread thread = new Thread(Work) { IsBackground = true, Name = "LumaDock NVML" };
                thread.Start();
                running = true;
            }
            catch (Exception) { requested = false; }
        }

        private void Work()
        {
            Driver driver = new Driver();
            try
            {
                for (;;)
                {
                    lock (gate)
                    {
                        if (!disposed && !requested) Monitor.Wait(gate, IdleMilliseconds);
                        if (disposed || !requested) return;
                        requested = false;
                    }

                    Sample next;
                    try { next = driver.Read(); }
                    catch (Exception) { next = new Sample(); }
                    Action notify;
                    lock (gate)
                    {
                        if (disposed) return;
                        current = next;
                        notify = Changed;
                        if (!next.Available)
                        {
                            requested = false;
                            retryAt = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 20L;
                        }
                    }
                    try { if (notify != null) notify(); }
                    catch (Exception) { }
                    if (!next.Available) return;
                }
            }
            finally
            {
                driver.Dispose();
                lock (gate)
                {
                    running = false;
                    if (!disposed && requested) StartWorker(); // Poll during shutdown
                }
            }
        }

        public void Dispose()
        {
            lock (gate)
            {
                disposed = true;
                Changed = null;
                Monitor.Pulse(gate);
            }
        }

        // ABI based on NVIDIA nvml.h. Delegates never outlive their module and
        // all native calls including shutdown execute on the owning worker.
        private sealed class Driver : IDisposable
        {
            private IntPtr module, device;
            private bool initialized;
            private string product = "NVIDIA";
            private Status shutdown;
            private GetUtilization utilization;
            private GetMemory memory;
            private GetTemperatureV temperatureV;
            private GetTemperature temperature;

            public Sample Read()
            {
                Sample sample = new Sample();
                if (device == IntPtr.Zero && !Open()) return sample;
                Utilization rates;
                if (utilization != null && utilization(device, out rates) == 0 && rates.Gpu <= 100)
                    sample.Load = (int)rates.Gpu;
                Memory bytes;
                if (memory != null && memory(device, out bytes) == 0 && bytes.Total != 0 &&
                    bytes.Total != ulong.MaxValue && bytes.Used <= bytes.Total)
                {
                    sample.TotalGB = bytes.Total / 1073741824.0;
                    sample.UsedGB = bytes.Used / 1073741824.0;
                }
                // NVML_STRUCT_VERSION(Temperature, 1), NVML_TEMPERATURE_GPU = 0.
                Thermal temp = new Thermal { Version = (1u << 24) | (uint)Marshal.SizeOf(typeof(Thermal)) };
                uint legacy;
                if (temperatureV != null && temperatureV(device, ref temp) == 0 && temp.Value >= 0 && temp.Value <= 150)
                    sample.Temperature = temp.Value;
                else if (temperature != null && temperature(device, 0, out legacy) == 0 && legacy <= 150)
                    sample.Temperature = (int)legacy;
                if (sample.Available) sample.Name = product;
                return sample;
            }

            private bool Open()
            {
                module = LoadFrom(Environment.SystemDirectory, @"\nvml.dll");
                if (module == IntPtr.Zero)
                    module = LoadFrom(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                                      @"\NVIDIA Corporation\NVSMI\nvml.dll");
                if (module == IntPtr.Zero) return false;

                Status init = Bind<Status>("nvmlInit_v2");
                shutdown = Bind<Status>("nvmlShutdown");
                GetCount count = Bind<GetCount>("nvmlDeviceGetCount_v2");
                GetHandle handle = Bind<GetHandle>("nvmlDeviceGetHandleByIndex_v2");
                if (init == null || shutdown == null || count == null || handle == null || init() != 0)
                    return false;
                initialized = true;
                uint devices;
                if (count(out devices) != 0) return false;
                for (uint i = 0; i < devices && i < 64; ++i)
                {
                    IntPtr candidate;
                    if (handle(i, out candidate) != 0 || candidate == IntPtr.Zero) continue;
                    device = candidate;
                    break;
                }
                if (device == IntPtr.Zero) return false;
                GetName name = Bind<GetName>("nvmlDeviceGetName");
                StringBuilder buffer = new StringBuilder(96);
                if (name != null && name(device, buffer, (uint)buffer.Capacity) == 0 && buffer.Length > 0)
                    product = buffer.ToString();
                utilization = Bind<GetUtilization>("nvmlDeviceGetUtilizationRates");
                memory = Bind<GetMemory>("nvmlDeviceGetMemoryInfo");
                temperatureV = Bind<GetTemperatureV>("nvmlDeviceGetTemperatureV");
                temperature = Bind<GetTemperature>("nvmlDeviceGetTemperature");
                return true;
            }

            private static IntPtr LoadFrom(string folder, string suffix)
            {
                // Both roots are OS-provided known folders. Require a fully qualified
                // local path and restrict dependency searches to those trusted locations.
                if (String.IsNullOrEmpty(folder) || folder.Length < 3 || folder[1] != ':' || folder[2] != '\\')
                    return IntPtr.Zero;
                const uint DllLoadDir = 0x100, System32 = 0x800;
                return LoadLibraryExW(folder.TrimEnd(new[]{'\\'}) + suffix, IntPtr.Zero, DllLoadDir | System32);
            }

            private T Bind<T>(string name) where T : class
            {
                IntPtr symbol = GetProcAddress(module, name);
                return symbol == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer(symbol, typeof(T)) as T;
            }

            public void Dispose()
            {
                try { if (initialized) shutdown(); }
                catch (Exception) { }
                try { if (module != IntPtr.Zero) FreeLibrary(module); }
                catch (Exception) { }
                initialized = false;
                module = device = IntPtr.Zero;
            }

            [StructLayout(LayoutKind.Sequential)] private struct Utilization { public uint Gpu, Memory; }
            [StructLayout(LayoutKind.Sequential)] private struct Memory { public ulong Total, Free, Used; }
            [StructLayout(LayoutKind.Sequential)] private struct Thermal { public uint Version, Sensor; public int Value; }

            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Status();
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetCount(out uint count);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetHandle(uint index, out IntPtr device);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
            private delegate int GetName(IntPtr device, [Out] StringBuilder name, uint size);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetUtilization(IntPtr device, out Utilization value);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetMemory(IntPtr device, out Memory value);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetTemperatureV(IntPtr device, ref Thermal value);
            [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int GetTemperature(IntPtr device, uint sensor, out uint value);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
            private static extern IntPtr LoadLibraryExW(string path, IntPtr file, uint flags);
            [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
            private static extern IntPtr GetProcAddress(IntPtr library, string symbol);
            [DllImport("kernel32.dll")] private static extern bool FreeLibrary(IntPtr library);
        }
    }
}

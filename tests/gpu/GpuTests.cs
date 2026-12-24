using LumaDock;
using System;
using System.Threading;
using System.Runtime.InteropServices;

internal static class GpuTests
{
    const string Mock = "libsim_gpu.so";
    [DllImport(Mock)] static extern void SetMode(int mode);
    [DllImport(Mock)] static extern int Attempts();
    [DllImport(Mock)] static extern int Complete();
    [DllImport(Mock)] static extern int Starts();
    [DllImport(Mock)] static extern int Reads();
    [DllImport(Mock)] static extern int Waiting();
    [DllImport(Mock)] static extern int Errors();

    static int checks;
    static void Check(bool success, string title)
    {
        if (!success) throw new Exception("GPU " + title);
        checks++;
    }

    static void Await(Func<bool> condition, string title)
    {
        Check(SpinWait.SpinUntil(condition, 3000), title);
    }

    static void Main()
    {
        int ui = Thread.CurrentThread.ManagedThreadId;
        using (var gpu = new Gpu())
        {
            Check(!gpu.Available && gpu.Load == -1 && Attempts() == 0, "lazy load");
            int worker = 0;
            gpu.Changed += delegate { Interlocked.Exchange(ref worker, Thread.CurrentThread.ManagedThreadId); };
            gpu.Poll();
            Await(() => worker != 0, "first sample");
            Check(worker != ui && gpu.Available && gpu.Name == "NVIDIA GeForce RTX 3070 Ti", "worker and name");
            Check(gpu.Load == 76 && gpu.Temperature == 65, "NVML current temperature API");
            Check(gpu.TotalGB == 8 && gpu.UsedGB == 3.25, "64-bit VRAM");
            SetMode(9);
            gpu.Poll();
            Await(() => gpu.Load == 0, "idle GPU");
            Check(Starts() == 1 && Reads() == 2, "one session");
            Await(() => Complete() == 1, "idle shutdown");
            SetMode(0);
            gpu.Poll();
            Await(() => gpu.Load == 76 && Starts() == 2, "resume");
        }
        Await(() => Complete() == 2, "dispose");
        for (int mode = 1; mode <= 7; mode++)
        {
            SetMode(mode);
            int attempts = Attempts(), released = Complete(), updates = 0;
            using (var gpu = new Gpu())
            {
                gpu.Changed += delegate { Interlocked.Increment(ref updates); };
                gpu.Poll();
                Await(() => updates != 0, "callback " + mode);
                Check(Attempts() == attempts + (mode <= 2 ? 2 : 1), "search order " + mode);
                if (mode == 2)
                    Check(gpu.Available && gpu.Temperature == 59, "legacy driver");
                else if (mode == 6)
                    Check(gpu.Available && gpu.Load == 76 && gpu.Temperature == -1 && gpu.UsedGB == -1,
                          "unsupported metrics");
                else
                {
                    Check(!gpu.Available && gpu.Name == "" && gpu.Load == -1 && gpu.Temperature == -1 &&
                          gpu.UsedGB == -1 && gpu.TotalGB == -1, "missing or invalid data " + mode);
                    int previous = Attempts();
                    for (int i = 0; i < 80; i++) gpu.Poll();
                    Thread.Sleep(20);
                    Check(Attempts() == previous, "retry cooldown " + mode);
                }
            }
            if (mode != 1) Await(() => Complete() == released + 1, "release " + mode);
            Check(Errors() == 0, "loader/ABI and cleanup " + mode);
        }
        SetMode(8);
        int startReads = Reads(), startReleased = Complete();
        var blocked = new Gpu();
        int callbacks = 0;
        blocked.Changed += delegate { Interlocked.Increment(ref callbacks); };
        Thread watchdog = new Thread(delegate() { Thread.Sleep(3000); SetMode(0); }) { IsBackground = true };
        watchdog.Start();
        blocked.Poll();
        Await(() => Waiting() != 0, "simulated driver wait");
        for (int i = 0; i < 1000; i++) blocked.Poll();
        blocked.Dispose();
        blocked.Poll();
        Check(Waiting() != 0 && Reads() == startReads + 1 && Complete() == startReleased,
              "coalescing and nonblocking disposal");
        SetMode(0);
        Await(() => Complete() == startReleased + 1, "delayed cleanup");
        Check(Errors() == 0 && callbacks == 0 && !blocked.Available, "discard stale sample");
        Console.WriteLine("GPU: {0} checks passed.", checks);
    }
}

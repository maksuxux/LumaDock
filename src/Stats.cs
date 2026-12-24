using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace LumaDock
{
    // Construct, poll and dispose on the UI thread. Only the small kernel counters
    // are read there. Disk and network queries may have to wait for drivers.
    internal sealed class Stats : IDisposable
    {
        private const double GiB = 1073741824.0;
        private sealed class IOReading
        {
            public int Disk = -1;
            public double FreeDiskGB = -1, Down = -1, Up = -1;
        }

        private volatile IOReading io = new IOReading();
        private int pending;
        private volatile bool disposed;
        private long previousTick, networkTick;
        private ulong previousIdle, previousKernel, previousUser;
        private Dictionary<ulong, Traffic> previousTraffic;

        public int Cpu { get; private set; }
        public int Ram { get; private set; }
        public double UsedGB { get; private set; }
        public double TotalGB { get; private set; }
        public string Drive { get; private set; }
        public TimeSpan Uptime { get; private set; }
        public int Disk { get { return io.Disk; } }
        public double FreeDiskGB { get { return io.FreeDiskGB; } }
        public double Down { get { return io.Down; } }
        public double Up { get { return io.Up; } }

        public Stats()
        {
            Cpu = Ram = -1;
            TotalGB = UsedGB = -1;
            Drive = "";
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            try { Drive = Path.GetPathRoot(Environment.SystemDirectory).TrimEnd(new[]{'\\'}); }
            catch (Exception) { }
            Poll();
        }

        public void Poll()
        {
            if (disposed || Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            long now = Stopwatch.GetTimestamp();
            if (previousTick != 0 && now - previousTick < Stopwatch.Frequency / 4) return;

            try
            {
                ulong idle, kernel, user;
                if (GetSystemTimes(out idle, out kernel, out user))
                {
                    Cpu = previousTick == 0 || now-previousTick > Stopwatch.Frequency*10L ? -1 : CpuUsage(
                        previousIdle, previousKernel, previousUser, idle, kernel, user);
                    previousIdle = idle;
                    previousKernel = kernel;
                    previousUser = user;
                    previousTick = now;
                }
                else Cpu = -1;
            }
            catch (Exception) { Cpu = -1; }

            Ram = -1;
            TotalGB = UsedGB = -1;
            try
            {
                MemoryStatus m = new MemoryStatus();
                m.Length = (uint)Marshal.SizeOf(typeof(MemoryStatus));
                if (GlobalMemoryStatusEx(ref m) && m.Total > 0 && m.Available <= m.Total)
                {
                    TotalGB = m.Total / GiB;
                    UsedGB = (m.Total - m.Available) / GiB;
                    Ram = PercentUsed(m.Total, m.Available);
                }
            }
            catch (Exception) { }

            try { Uptime = TimeSpan.FromMilliseconds(GetTickCount64()); }
            catch (Exception) { Uptime = TimeSpan.Zero; }

            if (Interlocked.CompareExchange(ref pending, 1, 0) != 0) return;
            try
            {
                if (!ThreadPool.QueueUserWorkItem(ReadIO))
                    Interlocked.Exchange(ref pending, 0);
            }
            catch (Exception) { Interlocked.Exchange(ref pending, 0); }
        }

        internal static int PercentUsed(ulong total, ulong free)
        {
            if (total == 0 || free > total) return -1;
            return (int)Math.Round((total - free) * 100.0 / total, MidpointRounding.AwayFromZero);
        }

        internal static int CpuUsage(ulong oldIdle, ulong oldKernel, ulong oldUser,
                                    ulong idle, ulong kernel, ulong user)
        {
            if (idle < oldIdle || kernel < oldKernel || user < oldUser) return -1;
            // Windows counts idle time as a subset of kernel time.
            return PercentUsed((kernel - oldKernel) + (user - oldUser), idle - oldIdle);
        }

        private void ReadIO(object state)
        {
            try
            {
                if (disposed) return;
                IOReading next = new IOReading();
                try
                {
                    ulong available, total, free;
                    if (Drive.Length != 0 && GetDiskFreeSpaceEx(Drive + "\\", out available, out total, out free))
                    {
                        // Available and total are both relative to the caller's quota.
                        next.Disk = PercentUsed(total, available);
                        if (next.Disk >= 0) next.FreeDiskGB = available / GiB;
                    }
                }
                catch (Exception) { }
                try
                {
                    Dictionary<ulong, Traffic> current = ReadTraffic();
                    long tick = Stopwatch.GetTimestamp();
                    double seconds = (tick - networkTick) / (double)Stopwatch.Frequency;
                    Rates(seconds>10?null:previousTraffic, current, seconds, out next.Down, out next.Up);
                    networkTick = tick;
                    previousTraffic = current;
                }
                catch (Exception) { previousTraffic = null; }
                if (!disposed) io = next;
            }
            finally { Interlocked.Exchange(ref pending, 0); }
        }

        internal struct Traffic
        {
            public ulong Received, Sent;
            public Traffic(ulong received, ulong sent) { Received = received; Sent = sent; }
        }

        internal static void Rates(Dictionary<ulong, Traffic> before, Dictionary<ulong, Traffic> after,
                                   double seconds, out double down, out double up)
        {
            down = up = -1;
            if (before == null || after == null || seconds <= 0) return;
            double received = 0, sent = 0;
            bool matched = false;
            foreach (KeyValuePair<ulong, Traffic> pair in after)
            {
                Traffic old;
                // New or reset adapters need a fresh baseline, never report lifetime bytes as a burst.
                if (!before.TryGetValue(pair.Key, out old) ||
                    pair.Value.Received < old.Received || pair.Value.Sent < old.Sent) continue;
                received += pair.Value.Received - old.Received;
                sent += pair.Value.Sent - old.Sent;
                matched = true;
            }
            if (!matched) return;
            down = received / seconds;
            up = sent / seconds;
        }

        private static Dictionary<ulong, Traffic> ReadTraffic()
        {
            IntPtr table;
            if (GetIfTable2(out table) != 0 || table == IntPtr.Zero) return null;
            try
            {
                Dictionary<ulong, Traffic> physical = new Dictionary<ulong, Traffic>();
                Dictionary<ulong, Traffic> virtualAdapters = new Dictionary<ulong, Traffic>();
                int count = Marshal.ReadInt32(table);
                int start = Marshal.OffsetOf(typeof(IfTable), "First").ToInt32();
                int stride = Marshal.SizeOf(typeof(IfRow));
                if (start != 8 || stride != 1344 || count < 0 || count > 65536) return null;
                for (int i = 0; i < count; ++i)
                {
                    IntPtr p = IntPtr.Add(table, start + i * stride);
                    IfRow row = (IfRow)Marshal.PtrToStructure(p, typeof(IfRow));
                    // Skip loopback, tunnels, filters, endpoints and disconnected interfaces.
                    if (row.OperStatus != 1 || row.Type == 24 || row.Type == 131 ||
                        (row.Flags & 0x82) != 0) continue;
                    Dictionary<ulong, Traffic> group = (row.Flags & 1) != 0 ? physical : virtualAdapters;
                    group[row.Luid] = new Traffic(row.InOctets, row.OutOctets);
                }
                // Counting both physical and virtual adapters would double-count VPN traffic.
                return physical.Count > 0 ? physical : virtualAdapters;
            }
            finally { FreeMibTable(table); }
        }

        public void Dispose() { disposed = true; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length, Load;
            public ulong Total, Available, TotalPageFile, AvailablePageFile;
            public ulong TotalVirtual, AvailableVirtual, AvailableExtendedVirtual;
        }

        // netioapi.h: MIB_IF_TABLE2 and MIB_IF_ROW2. The two unused 256-WCHAR
        // arrays and the pair of 32-byte addresses are represented as inline blocks.
        [StructLayout(LayoutKind.Sequential, Size = 1024)] private struct Labels { }
        [StructLayout(LayoutKind.Sequential, Size = 64)] private struct Addresses { }
        [StructLayout(LayoutKind.Sequential)]
        private struct IfTable { public uint Count; public IfRow First; }

        [StructLayout(LayoutKind.Sequential)]
        private struct IfRow
        {
            public ulong Luid;
            public uint Index;
            public Guid Id;
            public Labels Names;
            public uint AddressLength;
            public Addresses Mac;
            public uint Mtu, Type, Tunnel, Medium, PhysicalMedium, Access, Direction;
            public byte Flags;
            public uint OperStatus, AdminStatus, ConnectState;
            public Guid Network;
            public uint ConnectionType;
            public ulong TxSpeed, RxSpeed;
            public ulong InOctets, InUnicast, InOther, InDiscards, InErrors, InUnknown;
            public ulong InUniBytes, InMultiBytes, InBroadcastBytes;
            public ulong OutOctets, OutUnicast, OutOther, OutDiscards, OutErrors;
            public ulong OutUniBytes, OutMultiBytes, OutBroadcastBytes, QueueLength;
        }

        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        [DllImport("kernel32.dll")] private static extern ulong GetTickCount64();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetDiskFreeSpaceEx(string path, out ulong available, out ulong total, out ulong free);
        [DllImport("iphlpapi.dll")] private static extern uint GetIfTable2(out IntPtr table);
        [DllImport("iphlpapi.dll")] private static extern void FreeMibTable(IntPtr table);
    }
}

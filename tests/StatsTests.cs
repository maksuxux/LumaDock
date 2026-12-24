using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using LumaDock;

internal static class StatsTests
{
    private static int checkedCount;
    private static void Check(bool value, string what)
    {
        if (!value) throw new Exception(what);
        ++checkedCount;
    }

    public static void Main()
    {
        Type row = typeof(Stats).GetNestedType("IfRow", BindingFlags.NonPublic);
        Type table = typeof(Stats).GetNestedType("IfTable", BindingFlags.NonPublic);
        Type memory = typeof(Stats).GetNestedType("MemoryStatus", BindingFlags.NonPublic);
        Check(Marshal.SizeOf(memory) == 64, "MEMORYSTATUSEX");
        Check(Marshal.OffsetOf(table, "First").ToInt32() == 8, "MIB_IF_TABLE2 padding");
        Check(Marshal.SizeOf(row) == 1344, "MIB_IF_ROW2 stride");
        Check(Marshal.OffsetOf(row, "Type").ToInt32() == 1124, "IFTYPE offset");
        Check(Marshal.OffsetOf(row, "Flags").ToInt32() == 1148, "adapter flags offset");
        Check(Marshal.OffsetOf(row, "OperStatus").ToInt32() == 1152, "status offset");
        Check(Marshal.OffsetOf(row, "InOctets").ToInt32() == 1200, "received offset");
        Check(Marshal.OffsetOf(row, "OutOctets").ToInt32() == 1272, "sent offset");

        Check(Stats.CpuUsage(10, 20, 40, 60, 120, 140) == 75, "kernel includes idle");
        Check(Stats.CpuUsage(10, 20, 40, 110, 120, 40) == 0, "idle");
        Check(Stats.CpuUsage(10, 20, 40, 10, 120, 140) == 100, "saturated");
        Check(Stats.CpuUsage(10, 20, 40, 9, 120, 140) == -1, "reset");
        Check(Stats.CpuUsage(10, 20, 40, 10, 20, 40) == -1, "same reading");
        Check(Stats.PercentUsed(200, 125) == 38, "rounding");
        Check(Stats.PercentUsed(1, 2) == -1, "invalid ratio");
        Check(Stats.PercentUsed(1UL << 44, 1UL << 42) == 75, "large volume");

        var before = new Dictionary<ulong, Stats.Traffic> {
            { 10, new Stats.Traffic(4294967290, 60) }, { 11, new Stats.Traffic(9000, 900) },
            { 12, new Stats.Traffic(20, 40) }
        };
        var after = new Dictionary<ulong, Stats.Traffic> {
            { 10, new Stats.Traffic(4294967390, 80) }, { 11, new Stats.Traffic(1, 1) },
            { 12, new Stats.Traffic(40, 40) }, { 13, new Stats.Traffic(12345678, 12345678) }
        };
        double down, up;
        Stats.Rates(null, after, 1, out down, out up);
        Check(down == -1 && up == -1, "no baseline");
        Stats.Rates(before, after, 2, out down, out up);
        Check(down == 60 && up == 10, "new/reset adapters, 64-bit counters, aggregation");
        Stats.Rates(before, before, 2, out down, out up);
        Check(down == 0 && up == 0, "idle network");
        Stats.Rates(before, after, 0, out down, out up);
        Check(down == -1 && up == -1, "invalid interval");
        using (var stats = new Stats())
        {
            stats.Poll();
            Check(stats.Cpu >= -1 && stats.Cpu <= 100, "CPU range");
            Check(stats.Ram >= -1 && stats.Ram <= 100, "RAM range");
            stats.Dispose();
            stats.Poll();
        }
        Console.WriteLine("Stats: {0} checks passed.", checkedCount);
    }
}

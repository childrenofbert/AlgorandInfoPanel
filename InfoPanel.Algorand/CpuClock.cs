using System.Globalization;
using System.Runtime.InteropServices;

namespace InfoPanel.Algorand;

internal static class CpuClock
{
    private const uint PdhFmtDouble = 0x00000200;
    private const uint PdhMoreData = 0x800007D2;

    private static readonly object Gate = new();
    private static IntPtr _query;
    private static long _lastSample;
    private static readonly List<CoreCounters> Cores = [];

    public static float HighestMhz()
    {
        if (OperatingSystem.IsLinux())
            return LinuxHighestMhz();

        lock (Gate)
        {
            try
            {
                if (_query == IntPtr.Zero && !Open())
                    return 0;

                long now = Environment.TickCount64;
                if (now - _lastSample < 400)
                    return 0;

                if (PdhCollectQueryData(_query) != 0)
                    return 0;

                _lastSample = now;
                float highest = 0;
                foreach (var core in Cores)
                {
                    if (!TryRead(core.Frequency, out double frequency) || frequency <= 0)
                        continue;
                    if (!TryRead(core.Performance, out double performance) || performance <= 0)
                        continue;

                    float mhz = (float)(frequency * performance / 100d);
                    if (core.Actual != IntPtr.Zero && TryRead(core.Actual, out double actual) && actual > mhz)
                        mhz = (float)actual;
                    if (mhz > highest)
                        highest = mhz;
                }

                return highest;
            }
            catch
            {
                CloseUnlocked();
                return 0;
            }
        }
    }

    private static float LinuxHighestMhz()
    {
        float highest = 0;
        try
        {
            if (Directory.Exists("/sys/devices/system/cpu"))
            {
                foreach (string dir in Directory.EnumerateDirectories("/sys/devices/system/cpu"))
                {
                    if (!IsCpuFolder(Path.GetFileName(dir)))
                        continue;

                    float khz = ReadKhz(Path.Combine(dir, "cpufreq", "scaling_cur_freq"));
                    if (khz <= 0)
                        khz = ReadKhz(Path.Combine(dir, "cpufreq", "cpuinfo_cur_freq"));
                    float mhz = khz / 1000f;
                    if (mhz > highest)
                        highest = mhz;
                }
            }
        }
        catch
        {
            highest = 0;
        }

        if (highest > 0)
            return highest;

        try
        {
            foreach (string line in File.ReadLines("/proc/cpuinfo"))
            {
                if (!line.StartsWith("cpu MHz", StringComparison.Ordinal))
                    continue;
                int colon = line.IndexOf(':');
                if (colon < 0)
                    continue;
                if (float.TryParse(line[(colon + 1)..].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float mhz) && mhz > highest)
                    highest = mhz;
            }
        }
        catch
        {
            return highest;
        }

        return highest;
    }

    private static bool IsCpuFolder(string name)
    {
        if (name.Length < 4 || !name.StartsWith("cpu", StringComparison.Ordinal))
            return false;
        for (int i = 3; i < name.Length; i++)
        {
            if (!char.IsDigit(name[i]))
                return false;
        }

        return true;
    }

    private static float ReadKhz(string path)
    {
        try
        {
            if (!File.Exists(path))
                return 0;
            return float.TryParse(File.ReadAllText(path).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float khz)
                ? khz
                : 0;
        }
        catch
        {
            return 0;
        }
    }

    public static void Close()
    {
        lock (Gate)
            CloseUnlocked();
    }

    private static bool Open()
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0)
            return false;

        var frequency = Expand(@"\Processor Information(*)\Processor Frequency");
        var performance = Expand(@"\Processor Information(*)\% Processor Performance");
        var actual = Expand(@"\Processor Information(*)\Actual Frequency");
        var perfByCore = Map(performance);
        var actualByCore = Map(actual);

        foreach (string path in frequency)
        {
            string instance = InstanceOf(path);
            if (instance.Length == 0 || instance.Contains("_Total", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!perfByCore.TryGetValue(instance, out string? perfPath))
                continue;
            if (PdhAddEnglishCounter(_query, path, IntPtr.Zero, out IntPtr freq) != 0)
                continue;
            if (PdhAddEnglishCounter(_query, perfPath, IntPtr.Zero, out IntPtr perf) != 0)
                continue;

            IntPtr actualCounter = IntPtr.Zero;
            if (actualByCore.TryGetValue(instance, out string? actualPath))
                PdhAddEnglishCounter(_query, actualPath, IntPtr.Zero, out actualCounter);

            Cores.Add(new CoreCounters(freq, perf, actualCounter));
        }

        if (Cores.Count == 0)
        {
            CloseUnlocked();
            return false;
        }

        PdhCollectQueryData(_query);
        _lastSample = Environment.TickCount64;
        return true;
    }

    private static Dictionary<string, string> Map(string[] paths)
    {
        var byCore = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            string instance = InstanceOf(path);
            if (instance.Length > 0 && !instance.Contains("_Total", StringComparison.OrdinalIgnoreCase))
                byCore[instance] = path;
        }

        return byCore;
    }

    private static void CloseUnlocked()
    {
        Cores.Clear();
        _lastSample = 0;
        if (_query != IntPtr.Zero)
        {
            PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }

    private static bool TryRead(IntPtr counter, out double value)
    {
        value = 0;
        uint status = PdhGetFormattedCounterValue(counter, PdhFmtDouble, out _, out var formatted);
        if (status != 0 || (formatted.CStatus != 0 && formatted.CStatus != 1))
            return false;
        value = formatted.DoubleValue;
        return true;
    }

    private static string[] Expand(string wildcard)
    {
        uint chars = 0;
        uint status = PdhExpandWildCardPath(null, wildcard, IntPtr.Zero, ref chars, 0);
        if (status != PdhMoreData || chars < 2)
            return [];

        IntPtr buffer = Marshal.AllocHGlobal((int)chars * 2);
        try
        {
            status = PdhExpandWildCardPath(null, wildcard, buffer, ref chars, 0);
            if (status != 0)
                return [];
            string list = Marshal.PtrToStringUni(buffer, (int)chars) ?? "";
            return list.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static string InstanceOf(string path)
    {
        int open = path.IndexOf('(');
        int close = path.IndexOf(')', open + 1);
        if (open < 0 || close < 0)
            return "";
        return path[(open + 1)..close];
    }

    private readonly record struct CoreCounters(IntPtr Frequency, IntPtr Performance, IntPtr Actual);

    [StructLayout(LayoutKind.Explicit)]
    private struct FormattedValue
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhExpandWildCardPath(string? dataSource, string path, IntPtr expanded, ref uint pathListLength, uint flags);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint counterType, out FormattedValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);
}

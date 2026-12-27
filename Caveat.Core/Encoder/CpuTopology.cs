using System.Globalization;

namespace Caveat.Core;

public static class CpuTopology
{
    /// <summary>A core counts as fast when its top frequency is at least this share of the fastest core's.</summary>
    private const double FastCoreRatio = 0.7;

    private const int MinThreads = 2;
    private const int MaxThreads = 6;

    /// <summary>
    /// Number of fast cores, limited to a sensible range. Phones mix fast and slow cores; on Linux and Android the
    /// kernel publishes the top frequency of each core. Where it does not, half of the cores is used.
    /// </summary>
    public static int FastCoreCount()
    {
        var frequencies = Enumerable.Range(0, Environment.ProcessorCount)
            .Select(ReadMaxFrequency)
            .ToList();

        return frequencies.All(f => f is not null)
            ? FastCoreCount([.. frequencies.Select(f => f!.Value)])
            : Math.Clamp(Environment.ProcessorCount / 2, MinThreads, MaxThreads);
    }

    /// <summary>The same decision for given top frequencies of all cores.</summary>
    public static int FastCoreCount(IReadOnlyList<long> maxFrequencies)
    {
        if (maxFrequencies.Count == 0)
        {
            return MinThreads;
        }

        var threshold = maxFrequencies.Max() * FastCoreRatio;
        return Math.Clamp(maxFrequencies.Count(f => f >= threshold), MinThreads, MaxThreads);
    }

    private static long? ReadMaxFrequency(int core)
    {
        try
        {
            var path = $"/sys/devices/system/cpu/cpu{core}/cpufreq/cpuinfo_max_freq";
            return File.Exists(path)
                && long.TryParse(File.ReadAllText(path).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                    ? value
                    : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}

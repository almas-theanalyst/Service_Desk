using System.Globalization;
using System.Management;
using System.Runtime.Versioning;
using AssetDiscoveryAgent.Models;
using AssetDiscoveryAgent.Time;

namespace AssetDiscoveryAgent.Services;

/// <summary>Collects the lightweight metrics heartbeat: CPU, memory, disk usage, uptime.</summary>
/// <remarks>
/// Every metric here is a decimal percentage or GB figure, because the server compares
/// them against alert thresholds ("free disk below 10%", "memory above 90%") and a
/// binary-floating-point reading lands on the wrong side of an exact boundary.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class MonitoringCollector(ILogger<MonitoringCollector> log, IClock clock)
{
    private const decimal BytesPerGigabyte = 1024m * 1024m * 1024m;
    private const decimal KilobytesPerGigabyte = 1024m * 1024m;

    private readonly ILogger<MonitoringCollector> _log = log;
    private readonly IClock _clock = clock;

    /// <summary>Samples the machine's live metrics.</summary>
    /// <param name="biosSerial">Match key carried over from the last full inventory, if one has run.</param>
    /// <returns>A snapshot stamped with the sampling instant.</returns>
    public MonitoringSnapshot Collect(string? biosSerial)
    {
        MonitoringSnapshot snap = new()
        {
            Hostname = Environment.MachineName,
            BiosSerialNumber = biosSerial,
            CollectedAtUtc = _clock.UtcNow,
        };

        CollectCpu(snap);
        CollectMemoryAndUptime(snap);
        CollectDrives(snap);

        return snap;
    }

    private void CollectCpu(MonitoringSnapshot snap)
    {
        try
        {
            using ManagementObjectSearcher searcher = new("SELECT LoadPercentage FROM Win32_Processor");
            using ManagementObjectCollection results = searcher.Get();

            List<decimal> loads = [];

            foreach (ManagementBaseObject mo in results)
            {
                using (mo)
                {
                    loads.Add(ToDecimal(mo["LoadPercentage"]));
                }
            }

            snap.CpuUsagePercent = loads.Count > 0 ? Math.Round(loads.Average(), 1) : 0m;
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "CPU load query failed");
        }
    }

    private void CollectMemoryAndUptime(MonitoringSnapshot snap)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT TotalVisibleMemorySize, FreePhysicalMemory, LastBootUpTime FROM Win32_OperatingSystem");
            using ManagementObjectCollection results = searcher.Get();

            foreach (ManagementBaseObject mo in results)
            {
                using (mo)
                {
                    decimal totalKb = ToDecimal(mo["TotalVisibleMemorySize"]);
                    decimal freeKb = ToDecimal(mo["FreePhysicalMemory"]);

                    snap.MemoryTotalGB = Math.Round(totalKb / KilobytesPerGigabyte, 2);
                    snap.MemoryUsedGB = Math.Round((totalKb - freeKb) / KilobytesPerGigabyte, 2);
                    snap.MemoryUsagePercent = totalKb > 0m
                        ? Math.Round((totalKb - freeKb) / totalKb * 100m, 1)
                        : 0m;

                    if (mo["LastBootUpTime"] is string bootTime)
                    {
                        // WMI returns boot time in machine-local time; convert to UTC before
                        // subtracting, because the injected clock is UTC and mixing the two
                        // silently adds the offset to every uptime reading.
                        DateTime bootUtc = ManagementDateTimeConverter.ToDateTime(bootTime).ToUniversalTime();
                        snap.UptimeHours = Math.Round((decimal)(_clock.UtcNow - bootUtc).TotalHours, 1);
                    }
                }
            }

            snap.LoggedInUser = ReadLoggedInUser();
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "Memory/uptime query failed");
        }
    }

    private static string? ReadLoggedInUser()
    {
        using ManagementObjectSearcher searcher = new("SELECT UserName FROM Win32_ComputerSystem");
        using ManagementObjectCollection results = searcher.Get();

        foreach (ManagementBaseObject mo in results)
        {
            using (mo)
            {
                if (mo["UserName"] is string user)
                {
                    return user;
                }
            }
        }

        return null;
    }

    private void CollectDrives(MonitoringSnapshot snap)
    {
        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            {
                decimal totalGb = drive.TotalSize / BytesPerGigabyte;
                decimal freeGb = drive.AvailableFreeSpace / BytesPerGigabyte;

                snap.Drives.Add(new DriveUsage
                {
                    Drive = drive.Name,
                    TotalGB = Math.Round(totalGb, 1),
                    FreeGB = Math.Round(freeGb, 1),
                    UsedPercent = totalGb > 0m ? Math.Round((totalGb - freeGb) / totalGb * 100m, 1) : 0m,
                });
            }
        }
        catch (IOException ex)
        {
            _log.LogWarning(ex, "Drive usage failed");
        }
        catch (UnauthorizedAccessException ex)
        {
            _log.LogWarning(ex, "Drive usage failed");
        }
    }

    private static decimal ToDecimal(object? value) =>
        value is null ? 0m : Convert.ToDecimal(value, CultureInfo.InvariantCulture);
}

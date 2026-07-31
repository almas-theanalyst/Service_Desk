using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Versioning;

namespace AMS.DiscoveryAgent.Collection;

/// <summary>
/// Reads the machine's specification through WMI.
/// </summary>
/// <remarks>
/// Every query is wrapped: WMI on a corporate build is not reliably available
/// class by class, and a machine that reports its serial and its OS but not its
/// battery is worth more than one that reports nothing because a single
/// provider is broken. Failures here degrade the snapshot rather than losing it.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class WindowsInventoryCollector(ILogger<WindowsInventoryCollector> logger) : IInventoryCollector
{
    public Task<InventorySnapshot> CollectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ManagementObject? system = First("Win32_ComputerSystem");
        ManagementObject? bios = First("Win32_BIOS");
        ManagementObject? os = First("Win32_OperatingSystem");
        ManagementObject? cpu = First("Win32_Processor");
        ManagementObject? enclosure = First("Win32_SystemEnclosure");

        return Task.FromResult(new InventorySnapshot(
            Hostname: Environment.MachineName,
            BiosSerialNumber: Text(bios, "SerialNumber"),
            Manufacturer: Text(system, "Manufacturer"),
            Model: Text(system, "Model"),
            ChassisType: ChassisOf(enclosure),
            Processor: Text(cpu, "Name"),
            MemoryGb: Gigabytes(Number(system, "TotalPhysicalMemory")),
            StorageGb: TotalDiskGigabytes(),
            OperatingSystem: Text(os, "Caption"),
            OperatingSystemBuild: Text(os, "BuildNumber"),
            Architecture: Text(os, "OSArchitecture"),
            Antivirus: AntivirusName(),
            MacAddress: PrimaryInterface()?.GetPhysicalAddress().ToString(),
            IpAddress: PrimaryAddress(),
            BatteryHealthPercent: BatteryPercent(),
            InstalledSoftware: Software()));
    }

    private IReadOnlyCollection<InstalledSoftwareEntry>? Software()
    {
        try
        {
            return InstalledSoftwareReader.ReadFromRegistry();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "The installed-software list could not be read.");

            return null;
        }
    }

    /// <summary>
    /// Battery health from the two capacities the ACPI tables report.
    /// </summary>
    /// <remarks>
    /// <c>BatteryStaticData</c> and <c>BatteryFullChargedCapacity</c> live in
    /// the WMI namespace, not the default one, and are absent on a desktop —
    /// which is why a missing battery reads as null rather than as a fault.
    /// </remarks>
    private decimal? BatteryPercent()
    {
        try
        {
            ManagementObject? statics = First("BatteryStaticData", @"root\WMI");
            ManagementObject? full = First("BatteryFullChargedCapacity", @"root\WMI");

            return BatteryHealth.Percent(
                (int?)Number(full, "FullChargedCapacity"),
                (int?)Number(statics, "DesignedCapacity"));
        }
        catch (ManagementException exception)
        {
            logger.LogDebug(exception, "No battery data on this machine.");

            return null;
        }
    }

    private string? AntivirusName()
    {
        try
        {
            // SecurityCenter2 is where Defender and every third-party product
            // register. Absent on Server SKUs, which is not a fault.
            using ManagementObjectSearcher searcher = new(
                @"root\SecurityCenter2",
                "SELECT displayName FROM AntiVirusProduct");

            return searcher.Get()
                .Cast<ManagementObject>()
                .Select(product => product["displayName"] as string)
                .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name));
        }
        catch (ManagementException exception)
        {
            logger.LogDebug(exception, "No antivirus registration found.");

            return null;
        }
    }

    private int? TotalDiskGigabytes()
    {
        try
        {
            long bytes = DriveInfo.GetDrives()
                .Where(drive => drive is { IsReady: true, DriveType: DriveType.Fixed })
                .Sum(drive => drive.TotalSize);

            return Gigabytes((ulong)bytes);
        }
        catch (IOException exception)
        {
            logger.LogDebug(exception, "Drive sizes could not be read.");

            return null;
        }
    }

    private ManagementObject? First(string className, string scope = @"root\CIMV2")
    {
        try
        {
            using ManagementObjectSearcher searcher = new(scope, $"SELECT * FROM {className}");

            return searcher.Get().Cast<ManagementObject>().FirstOrDefault();
        }
        catch (ManagementException exception)
        {
            logger.LogDebug(exception, "WMI class {Class} was not available.", className);

            return null;
        }
    }

    private static string? ChassisOf(ManagementObject? enclosure)
    {
        if (enclosure?["ChassisTypes"] is not ushort[] { Length: > 0 } types)
        {
            return null;
        }

        // The numbers people actually care about: whether it is a laptop that
        // walks out of the building or a desktop that does not.
        return types[0] switch
        {
            3 or 4 or 6 or 7 or 15 or 16 => "Desktop",
            8 or 9 or 10 or 14 => "Laptop",
            11 or 12 or 30 or 31 or 32 => "Tablet",
            17 or 23 or 28 => "Server",
            _ => "Other",
        };
    }

    private static NetworkInterface? PrimaryInterface() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(nic => nic.OperationalStatus == OperationalStatus.Up)
            .Where(nic => nic.NetworkInterfaceType is not NetworkInterfaceType.Loopback
                                                   and not NetworkInterfaceType.Tunnel)
            .OrderByDescending(nic => nic.Speed)
            .FirstOrDefault();

    private static string? PrimaryAddress() =>
        PrimaryInterface()?
            .GetIPProperties()
            .UnicastAddresses
            .FirstOrDefault(address => address.Address.AddressFamily == AddressFamily.InterNetwork)?
            .Address
            .ToString();

    private static string? Text(ManagementObject? source, string property)
    {
        string? value = source?[property]?.ToString()?.Trim();

        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static ulong? Number(ManagementObject? source, string property) =>
        source?[property] is { } value && ulong.TryParse(
            value.ToString(),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out ulong parsed)
            ? parsed
            : null;

    private static int? Gigabytes(ulong? bytes) =>
        bytes is > 0 ? (int)Math.Round(bytes.Value / 1024d / 1024d / 1024d) : null;
}

/// <summary>Reads current load. Kept cheap — this runs every few minutes.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsHeartbeatCollector(ILogger<WindowsHeartbeatCollector> logger) : IHeartbeatCollector
{
    public async Task<HeartbeatReading> ReadAsync(CancellationToken cancellationToken)
    {
        return new HeartbeatReading(
            Hostname: Environment.MachineName,
            BiosSerialNumber: Serial(),
            CpuPercent: await CpuAsync(cancellationToken).ConfigureAwait(false),
            MemoryPercent: MemoryUsedPercent(),
            SystemDrivePercent: SystemDriveFreePercent(),
            UptimeHours: (int)(Environment.TickCount64 / 3_600_000),
            LoggedInUser: LoggedInUser());
    }

    private async Task<decimal> CpuAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Sampled over a second. A single instantaneous reading is mostly
            // the cost of taking it.
            using PerformanceCounter counter = new("Processor", "% Processor Time", "_Total");

            counter.NextValue();

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);

            return Round(counter.NextValue());
        }
        catch (Exception exception) when (exception is InvalidOperationException or UnauthorizedAccessException)
        {
            logger.LogDebug(exception, "The processor counter was not readable.");

            return 0m;
        }
    }

    private decimal MemoryUsedPercent()
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                "SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem");

            ManagementObject? os = searcher.Get().Cast<ManagementObject>().FirstOrDefault();

            if (os is null)
            {
                return 0m;
            }

            double total = Convert.ToDouble(os["TotalVisibleMemorySize"], CultureInfo.InvariantCulture);
            double free = Convert.ToDouble(os["FreePhysicalMemory"], CultureInfo.InvariantCulture);

            return total > 0 ? Round((float)(100d * (total - free) / total)) : 0m;
        }
        catch (ManagementException exception)
        {
            logger.LogDebug(exception, "Memory figures were not readable.");

            return 0m;
        }
    }

    private decimal SystemDriveFreePercent()
    {
        try
        {
            DriveInfo system = new(Path.GetPathRoot(Environment.SystemDirectory)!);

            return system is { IsReady: true, TotalSize: > 0 }
                ? Round((float)(100d * system.AvailableFreeSpace / system.TotalSize))
                : 0m;
        }
        catch (Exception exception) when (exception is IOException or ArgumentException)
        {
            logger.LogDebug(exception, "The system drive was not readable.");

            return 0m;
        }
    }

    private string? Serial()
    {
        try
        {
            using ManagementObjectSearcher searcher = new("SELECT SerialNumber FROM Win32_BIOS");

            return searcher.Get()
                .Cast<ManagementObject>()
                .Select(bios => bios["SerialNumber"]?.ToString()?.Trim())
                .FirstOrDefault(serial => !string.IsNullOrWhiteSpace(serial));
        }
        catch (ManagementException)
        {
            return null;
        }
    }

    private string? LoggedInUser()
    {
        try
        {
            using ManagementObjectSearcher searcher = new("SELECT UserName FROM Win32_ComputerSystem");

            return searcher.Get()
                .Cast<ManagementObject>()
                .Select(system => system["UserName"] as string)
                .FirstOrDefault(user => !string.IsNullOrWhiteSpace(user));
        }
        catch (ManagementException exception)
        {
            logger.LogDebug(exception, "The logged-in user was not readable.");

            return null;
        }
    }

    private static decimal Round(float value) =>
        Math.Round(Math.Clamp((decimal)value, 0m, 100m), 2, MidpointRounding.AwayFromZero);
}

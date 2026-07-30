using System.Globalization;
using System.Management;
using System.Runtime.Versioning;
using AssetDiscoveryAgent.Models;

namespace AssetDiscoveryAgent.Services;

/// <summary>Collects hardware inventory via WMI (Windows only).</summary>
/// <remarks>
/// Every query is individually guarded. A machine with no external monitor, no battery
/// or a locked-down storage namespace is normal, not an error — one missing subsystem
/// must not cost the whole snapshot, because a partial inventory still detects the RAM
/// and disk swaps this exists to catch.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class HardwareCollector(ILogger<HardwareCollector> log)
{
    /// <summary>Bytes in a gibibyte, as decimal so the division never enters floating point.</summary>
    private const decimal BytesPerGigabyte = 1024m * 1024m * 1024m;

    private readonly ILogger<HardwareCollector> _log = log;

    /// <summary>Fills <paramref name="inv"/> with everything WMI can tell us about this machine.</summary>
    /// <param name="inv">Snapshot being assembled; mutated in place.</param>
    public void Collect(AssetInventory inv)
    {
        ArgumentNullException.ThrowIfNull(inv);

        CollectComputerSystem(inv);
        CollectBios(inv);
        CollectProcessor(inv);
        CollectOs(inv);
        CollectDisks(inv);
        CollectMemorySticks(inv);
        CollectMonitors(inv);
        CollectNetwork(inv);
        CollectBattery(inv);
        CollectChassisType(inv);
    }

    private static IEnumerable<ManagementObject> Query(string wql, string scope = @"root\cimv2")
    {
        using ManagementObjectSearcher searcher = new(scope, wql);
        using ManagementObjectCollection results = searcher.Get();

        foreach (ManagementBaseObject item in results)
        {
            if (item is ManagementObject mo)
            {
                using (mo)
                {
                    yield return mo;
                }
            }
        }
    }

    private static string? S(ManagementObject mo, string prop) =>
        mo[prop]?.ToString()?.Trim();

    private static decimal ToDecimal(object? value) =>
        value is null ? 0m : Convert.ToDecimal(value, CultureInfo.InvariantCulture);

    private static int ToInt32(object? value) =>
        value is null ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    private void CollectComputerSystem(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query("SELECT * FROM Win32_ComputerSystem"))
            {
                inv.Hostname = S(mo, "Name") ?? Environment.MachineName;
                inv.Domain = S(mo, "Domain");
                inv.LoggedInUser = S(mo, "UserName");
                inv.Hardware.Manufacturer = S(mo, "Manufacturer");
                inv.Hardware.Model = S(mo, "Model");

                if (mo["TotalPhysicalMemory"] is not null)
                {
                    inv.Hardware.TotalMemoryGB = Math.Round(ToDecimal(mo["TotalPhysicalMemory"]) / BytesPerGigabyte, 1);
                }
            }
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "ComputerSystem query failed");
        }
    }

    private void CollectBios(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query("SELECT SerialNumber, SMBIOSBIOSVersion FROM Win32_BIOS"))
            {
                inv.Hardware.BiosSerialNumber = S(mo, "SerialNumber");
                inv.Hardware.BiosVersion = S(mo, "SMBIOSBIOSVersion");
            }
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "BIOS query failed");
        }
    }

    private void CollectProcessor(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query(
                "SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
            {
                inv.Hardware.ProcessorName = S(mo, "Name");
                inv.Hardware.ProcessorCores = ToInt32(mo["NumberOfCores"]);
                inv.Hardware.ProcessorLogicalCores = ToInt32(mo["NumberOfLogicalProcessors"]);
                inv.Hardware.ProcessorMaxClockMHz = ToInt32(mo["MaxClockSpeed"]);
                break; // first CPU is enough for client machines
            }
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "Processor query failed");
        }
    }

    private void CollectOs(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query("SELECT * FROM Win32_OperatingSystem"))
            {
                inv.Os.Caption = S(mo, "Caption");
                inv.Os.Version = S(mo, "Version");
                inv.Os.BuildNumber = S(mo, "BuildNumber");
                inv.Os.Architecture = S(mo, "OSArchitecture");

                if (mo["InstallDate"] is string installDate)
                {
                    inv.Os.InstallDate = ManagementDateTimeConverter.ToDateTime(installDate).ToUniversalTime();
                }

                if (mo["LastBootUpTime"] is string bootTime)
                {
                    inv.Os.LastBootUpTime = ManagementDateTimeConverter.ToDateTime(bootTime).ToUniversalTime();
                }
            }
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "OS query failed");
        }
    }

    private void CollectDisks(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query("SELECT Model, SerialNumber, Size, MediaType FROM Win32_DiskDrive"))
            {
                inv.Disks.Add(new DiskInfo
                {
                    Model = S(mo, "Model"),
                    SerialNumber = S(mo, "SerialNumber"),
                    MediaType = S(mo, "MediaType"),
                    SizeGB = Math.Round(ToDecimal(mo["Size"]) / BytesPerGigabyte, 1),
                });
            }

            inv.Hardware.TotalStorageGB = Math.Round(inv.Disks.Sum(disk => disk.SizeGB), 1);

            RefineDiskMediaTypes(inv);
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "Disk query failed");
        }
    }

    /// <summary>Upgrades the coarse Win32_DiskDrive media type to SSD/HDD via the storage namespace (Win8+).</summary>
    private void RefineDiskMediaTypes(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query(
                "SELECT FriendlyName, MediaType FROM MSFT_PhysicalDisk", @"root\Microsoft\Windows\Storage"))
            {
                string? name = S(mo, "FriendlyName");
                string? media = ToInt32(mo["MediaType"]) switch
                {
                    3 => "HDD",
                    4 => "SSD",
                    5 => "SCM",
                    _ => null,
                };

                DiskInfo? match = inv.Disks.FirstOrDefault(disk =>
                    disk.Model is not null && name is not null &&
                    disk.Model.Contains(name, StringComparison.OrdinalIgnoreCase));

                if (match is not null && media is not null)
                {
                    match.MediaType = media;
                }
            }
        }
        catch (ManagementException ex)
        {
            // The storage namespace is absent on older or hardened builds — the coarse
            // Win32_DiskDrive media type stays, which is still useful.
            _log.LogDebug(ex, "Physical disk media-type refinement skipped");
        }
    }

    private void CollectMemorySticks(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query(
                "SELECT Manufacturer, PartNumber, Capacity, Speed FROM Win32_PhysicalMemory"))
            {
                inv.MemorySticks.Add(new MemoryStickInfo
                {
                    Manufacturer = S(mo, "Manufacturer"),
                    PartNumber = S(mo, "PartNumber"),
                    CapacityGB = Math.Round(ToDecimal(mo["Capacity"]) / BytesPerGigabyte, 1),
                    SpeedMHz = ToInt32(mo["Speed"]),
                });
            }
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "PhysicalMemory query failed");
        }
    }

    private void CollectMonitors(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query(
                "SELECT ManufacturerName, UserFriendlyName, SerialNumberID FROM WmiMonitorID", @"root\wmi"))
            {
                inv.Monitors.Add(new MonitorInfo
                {
                    Manufacturer = DecodeU16(mo["ManufacturerName"]),
                    ModelName = DecodeU16(mo["UserFriendlyName"]),
                    SerialNumber = DecodeU16(mo["SerialNumberID"]),
                });
            }
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "Monitor query failed (no external monitor or access denied)");
        }
    }

    /// <summary>EDID strings arrive as null-padded UTF-16 code-unit arrays.</summary>
    private static string? DecodeU16(object? value)
    {
        if (value is not ushort[] units)
        {
            return null;
        }

        char[] chars = [.. units.Where(unit => unit > 0).Select(unit => (char)unit)];
        string decoded = new string(chars).Trim();

        return string.IsNullOrWhiteSpace(decoded) ? null : decoded;
    }

    private void CollectNetwork(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query(
                "SELECT Description, MACAddress, IPAddress FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = TRUE"))
            {
                NetworkAdapterInfo adapter = new()
                {
                    Description = S(mo, "Description"),
                    MacAddress = S(mo, "MACAddress"),
                };

                if (mo["IPAddress"] is string[] addresses)
                {
                    foreach (string address in addresses)
                    {
                        adapter.IpAddresses.Add(address);
                    }
                }

                inv.NetworkAdapters.Add(adapter);
            }
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "Network query failed");
        }
    }

    private void CollectBattery(AssetInventory inv)
    {
        try
        {
            int design = 0;
            int full = 0;

            foreach (ManagementObject mo in Query("SELECT DesignedCapacity FROM BatteryStaticData", @"root\wmi"))
            {
                design = ToInt32(mo["DesignedCapacity"]);
            }

            foreach (ManagementObject mo in Query("SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", @"root\wmi"))
            {
                full = ToInt32(mo["FullChargedCapacity"]);
            }

            if (design > 0 && full > 0)
            {
                inv.Battery = new BatteryInfo
                {
                    DesignCapacity = design,
                    FullChargeCapacity = full,
                    HealthPercent = Math.Round(full / (decimal)design * 100m, 1),
                };
            }

            foreach (ManagementObject mo in Query("SELECT Chemistry FROM Win32_Battery"))
            {
                inv.Battery ??= new BatteryInfo();
                inv.Battery.Chemistry = ToInt32(mo["Chemistry"]) switch
                {
                    3 => "Lead Acid",
                    4 => "NiCd",
                    5 => "NiMH",
                    6 => "Li-Ion",
                    7 => "Zinc Air",
                    8 => "Li-Polymer",
                    _ => "Unknown",
                };
            }
        }
        catch (ManagementException ex)
        {
            // Desktops have no battery and several vendors do not publish BatteryStaticData.
            _log.LogDebug(ex, "Battery query skipped");
        }
    }

    private void CollectChassisType(AssetInventory inv)
    {
        try
        {
            foreach (ManagementObject mo in Query("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
            {
                inv.Hardware.SystemType = mo["ChassisTypes"] switch
                {
                    short[] { Length: > 0 } signed => DescribeChassis(signed[0]),
                    ushort[] { Length: > 0 } unsigned => DescribeChassis(unsigned[0]),
                    _ => inv.Hardware.SystemType,
                };
            }
        }
        catch (ManagementException ex)
        {
            _log.LogWarning(ex, "Chassis query failed");
        }
    }

    /// <summary>SMBIOS chassis codes, collapsed to the three shapes the register cares about.</summary>
    private static string DescribeChassis(int code) => code switch
    {
        8 or 9 or 10 or 14 or 30 or 31 or 32 => "Laptop",
        3 or 4 or 5 or 6 or 7 or 15 or 16 => "Desktop",
        23 or 28 => "Server",
        _ => "Other",
    };
}

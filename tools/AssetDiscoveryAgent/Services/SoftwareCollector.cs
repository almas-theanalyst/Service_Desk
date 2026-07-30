using System.Management;
using System.Runtime.Versioning;
using AssetDiscoveryAgent.Models;
using Microsoft.Win32;

namespace AssetDiscoveryAgent.Services;

/// <summary>
/// Collects installed software from the registry uninstall keys and antivirus products
/// from the SecurityCenter2 namespace.
/// </summary>
/// <remarks>
/// Never <c>Win32_Product</c>. Enumerating that class makes the Windows Installer
/// reconfigure every MSI-installed product on the machine, which on a daily scan means
/// a fleet-wide self-inflicted repair storm and an event log nobody can read. The
/// registry uninstall keys carry the same information, cost milliseconds, and change
/// nothing.
/// </remarks>
[SupportedOSPlatform("windows")]
public sealed class SoftwareCollector(ILogger<SoftwareCollector> log)
{
    private static readonly (RegistryHive Hive, RegistryView View, string Path)[] UninstallKeys =
    [
        (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        (RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        (RegistryHive.CurrentUser, RegistryView.Default, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
    ];

    private readonly ILogger<SoftwareCollector> _log = log;

    /// <summary>Fills <paramref name="inv"/> with installed applications and antivirus products.</summary>
    /// <param name="inv">Snapshot being assembled; mutated in place.</param>
    public void Collect(AssetInventory inv)
    {
        ArgumentNullException.ThrowIfNull(inv);

        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        foreach ((RegistryHive hive, RegistryView view, string path) in UninstallKeys)
        {
            try
            {
                CollectFromKey(inv, hive, view, path, seen);
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                _log.LogWarning(ex, "Registry uninstall scan failed for {Hive} {View}", hive, view);
            }
        }

        List<InstalledSoftware> sorted = [.. inv.Software];
        sorted.Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));

        inv.Software.Clear();

        foreach (InstalledSoftware entry in sorted)
        {
            inv.Software.Add(entry);
        }

        CollectAntivirus(inv);
    }

    private static void CollectFromKey(
        AssetInventory inv,
        RegistryHive hive,
        RegistryView view,
        string path,
        HashSet<string> seen)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using RegistryKey? key = baseKey.OpenSubKey(path);

        if (key is null)
        {
            return;
        }

        foreach (string subName in key.GetSubKeyNames())
        {
            using RegistryKey? sub = key.OpenSubKey(subName);

            if (sub?.GetValue("DisplayName") is not string name || string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            // Updates and hotfixes are noise: they churn every patch Tuesday and none of
            // them is a licensable product.
            if (sub.GetValue("SystemComponent") is int and 1)
            {
                continue;
            }

            if (name.StartsWith("Update for", StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith("Security Update", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string? version = sub.GetValue("DisplayVersion") as string;

            if (!seen.Add($"{name}|{version}"))
            {
                continue;
            }

            inv.Software.Add(new InstalledSoftware
            {
                Name = name.Trim(),
                Version = version?.Trim(),
                Publisher = (sub.GetValue("Publisher") as string)?.Trim(),
                InstallDate = (sub.GetValue("InstallDate") as string)?.Trim(),
            });
        }
    }

    private void CollectAntivirus(AssetInventory inv)
    {
        try
        {
            using ManagementObjectSearcher searcher = new(
                @"root\SecurityCenter2", "SELECT displayName FROM AntiVirusProduct");
            using ManagementObjectCollection results = searcher.Get();

            foreach (ManagementBaseObject mo in results)
            {
                using (mo)
                {
                    string? name = mo["displayName"]?.ToString()?.Trim();

                    if (!string.IsNullOrWhiteSpace(name) && !inv.AntivirusProducts.Contains(name))
                    {
                        inv.AntivirusProducts.Add(name);
                    }
                }
            }
        }
        catch (ManagementException ex)
        {
            // SecurityCenter2 does not exist on Server SKUs — not an error.
            _log.LogDebug(ex, "Antivirus query skipped");
        }
    }
}

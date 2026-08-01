using System.Text.Json;
using AssetDiscoveryAgent.Models;
using Shouldly;

using ServerHeartbeat = AMS.Api.Modules.Discovery.Features.AgentIntake.AgentHeartbeatRequest;
using ServerInventory = AMS.Api.Modules.Discovery.Features.AgentIntake.AgentInventoryRequest;

namespace AMS.AgentTests;

/// <summary>
/// That what the agent sends is what the server reads.
/// </summary>
/// <remarks>
/// The agent and the API declare their payloads separately, which is right — the
/// agent goes to hundreds of machines and is upgraded on its own schedule, so it
/// has to keep working against a server one version ahead.
/// <para>
/// The cost is a seam that fails silently. A field the server cannot find is not
/// an error: the model binder leaves it null, the endpoint answers 200, and the
/// machine appears in the register having reported nothing. Nobody is told. That
/// is why this file exists, and why every field is asserted rather than sampled.
/// </para>
/// </remarks>
public sealed class WireContractTests
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    [Fact]
    public void TheServerCanReadTheIdentityItMatchesOn()
    {
        ServerInventory received = Round(Sample());

        // The BIOS serial is how a snapshot finds its asset. Without it the
        // server falls back to hostname, and a machine renamed at any point in
        // its life stops matching the row it belongs to.
        received.Hostname.ShouldBe("BLR-LAP-0184");
        received.BiosSerialNumber.ShouldBe("JH9K2L3");
    }

    [Fact]
    public void TheServerCanReadTheSpecification()
    {
        ServerInventory received = Round(Sample());

        // What the register shows for the machine. All of it null is a row that
        // says an asset reported in and nothing about what it is.
        received.Manufacturer.ShouldBe("Dell Inc.");
        received.Model.ShouldBe("Latitude 5440");
        received.Processor.ShouldBe("13th Gen Intel Core i7-1355U");
        received.MemoryGb.ShouldBe(16);
        received.StorageGb.ShouldBe(512);
    }

    [Fact]
    public void TheServerCanReadTheOperatingSystem()
    {
        ServerInventory received = Round(Sample());

        received.OperatingSystem.ShouldBe("Microsoft Windows 11 Pro");
        received.OperatingSystemBuild.ShouldBe("22631");
        received.Architecture.ShouldBe("64-bit");
    }

    [Fact]
    public void TheServerCanReadTheInstalledSoftware()
    {
        ServerInventory received = Round(Sample());

        // The licence-compliance report counts these. An empty list reads as a
        // machine with nothing installed rather than as a machine that failed
        // to report.
        received.InstalledSoftware.ShouldNotBeNull();
        received.InstalledSoftware.Select(entry => entry.Name).ShouldContain("Microsoft 365 Apps");
    }

    [Fact]
    public void TheServerCanReadTheBatteryHealth()
    {
        // Drives laptop replacement across the fleet. Null reads as "no
        // battery", which is a desktop — the opposite of what was reported.
        Round(Sample()).BatteryHealthPercent.ShouldBe(94.5m);
    }

    [Fact]
    public void TheServerCanReadTheAntivirusAndNetworkIdentity()
    {
        ServerInventory received = Round(Sample());

        received.Antivirus.ShouldBe("Windows Defender");
        received.MacAddress.ShouldNotBeNullOrWhiteSpace();
        received.IpAddress.ShouldBe("10.20.30.40");
    }

    [Fact]
    public void AHeartbeatArrivesIntact()
    {
        MonitoringSnapshot sent = new()
        {
            Hostname = "BLR-LAP-0184",
            BiosSerialNumber = "JH9K2L3",
            CpuUsagePercent = 12.75m,
            MemoryUsagePercent = 63.5m,
            UptimeHours = 742.6m,
            LoggedInUser = "fujitec\\suresh.k",
        };

        sent.Drives.Add(new DriveUsage { Drive = "C:", UsedPercent = 91.75m });

        string json = JsonSerializer.Serialize(sent.ToRequest(), Wire);

        ServerHeartbeat received = JsonSerializer.Deserialize<ServerHeartbeat>(json, Wire)!;

        received.Hostname.ShouldBe(sent.Hostname);
        received.BiosSerialNumber.ShouldBe(sent.BiosSerialNumber);

        // The figures the alert rules compare against. 91.75% used crosses the
        // 90% low-disk threshold; a zero here would silently clear an alert
        // that is still true.
        received.CpuPercent.ShouldBe(12.75m);
        received.MemoryPercent.ShouldBe(63.5m);
        received.SystemDrivePercent.ShouldBe(91.75m);

        // Truncated, not rounded: 742.6 hours must not become 743 and cross a
        // threshold the machine has not actually crossed.
        received.UptimeHours.ShouldBe(742);
        received.LoggedInUser.ShouldBe(sent.LoggedInUser);
    }

    /// <summary>A snapshot with every field the server knows how to store.</summary>
    private static AssetInventory Sample()
    {
        AssetInventory inventory = new()
        {
            Hostname = "BLR-LAP-0184",
            LoggedInUser = "fujitec\\suresh.k",
            Hardware =
            {
                Manufacturer = "Dell Inc.",
                Model = "Latitude 5440",
                BiosSerialNumber = "JH9K2L3",
                SystemType = "Laptop",
                ProcessorName = "13th Gen Intel Core i7-1355U",
                TotalMemoryGB = 16m,
                TotalStorageGB = 512m,
            },
            Os =
            {
                Caption = "Microsoft Windows 11 Pro",
                BuildNumber = "22631",
                Architecture = "64-bit",
            },
            Battery = new BatteryInfo { HealthPercent = 94.5m },
        };

        inventory.Software.Add(new InstalledSoftware
        {
            Name = "Microsoft 365 Apps",
            Version = "16.0.17328",
            Publisher = "Microsoft Corporation",
        });

        inventory.AntivirusProducts.Add("Windows Defender");

        NetworkAdapterInfo adapter = new() { MacAddress = "00:11:22:33:44:55" };

        adapter.IpAddresses.Add("10.20.30.40");

        inventory.NetworkAdapters.Add(adapter);

        return inventory;
    }

    /// <summary>Sends it the way the agent does and reads it the way the server does.</summary>
    private static ServerInventory Round(AssetInventory inventory) =>
        JsonSerializer.Deserialize<ServerInventory>(
            JsonSerializer.Serialize(inventory.ToRequest(), Wire),
            Wire)
        ?? throw new InvalidOperationException("The server could not read the agent's payload at all.");
}

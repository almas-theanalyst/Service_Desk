using System.Text.Json;
using AMS.DiscoveryAgent.Collection;
using AMS.DiscoveryAgent.Transport;
using Shouldly;

using ServerHeartbeat = AMS.Api.Modules.Discovery.Features.AgentIntake.AgentHeartbeatRequest;
using ServerInventory = AMS.Api.Modules.Discovery.Features.AgentIntake.AgentInventoryRequest;
using ServerSoftware = AMS.Api.Modules.Discovery.Features.AgentIntake.InstalledSoftwareEntry;

namespace AMS.AgentTests;

/// <summary>
/// That what the agent sends is what the server reads.
/// </summary>
/// <remarks>
/// The agent declares its own payload records rather than sharing the server's.
/// That is deliberate — it is deployed to hundreds of machines and upgraded on
/// its own schedule, so it has to keep working against a server one version
/// ahead, and a shared type would make every field the server adds a forced
/// agent rollout.
/// <para>
/// The cost of that decision is this seam, and it fails in the worst possible
/// way. A renamed or retyped field does not throw: the server's model binder
/// simply leaves it null, records a snapshot of mostly-nothing, and answers 200.
/// The machine reports in, the dashboard shows it reporting, and its
/// specification quietly empties out. These tests are what make the seam
/// visible, and they are the reason declaring the records separately is safe
/// rather than merely convenient.
/// </para>
/// </remarks>
public sealed class WireContractTests
{
    private static readonly JsonSerializerOptions ServerOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void AnInventorySnapshot_ArrivesWithEveryFieldIntact()
    {
        InventorySnapshot sent = new(
            Hostname: "BLR-LAP-0184",
            BiosSerialNumber: "JH9K2L3",
            Manufacturer: "Dell Inc.",
            Model: "Latitude 5440",
            ChassisType: "Laptop",
            Processor: "13th Gen Intel Core i7-1355U",
            MemoryGb: 16,
            StorageGb: 512,
            OperatingSystem: "Microsoft Windows 11 Pro",
            OperatingSystemBuild: "22631",
            Architecture: "64-bit",
            Antivirus: "Windows Defender",
            MacAddress: "001122334455",
            IpAddress: "10.20.30.40",
            BatteryHealthPercent: 94.5m,
            InstalledSoftware:
            [
                new InstalledSoftwareEntry("Microsoft 365 Apps", "16.0.17328", "Microsoft Corporation"),
            ]);

        ServerInventory received = Round<InventorySnapshot, ServerInventory>(sent);

        // Every field, one by one. A loop over reflection would pass while
        // saying nothing about which name on which side was wrong.
        received.Hostname.ShouldBe(sent.Hostname);
        received.BiosSerialNumber.ShouldBe(sent.BiosSerialNumber);
        received.Manufacturer.ShouldBe(sent.Manufacturer);
        received.Model.ShouldBe(sent.Model);
        received.ChassisType.ShouldBe(sent.ChassisType);
        received.Processor.ShouldBe(sent.Processor);
        received.MemoryGb.ShouldBe(sent.MemoryGb);
        received.StorageGb.ShouldBe(sent.StorageGb);
        received.OperatingSystem.ShouldBe(sent.OperatingSystem);
        received.OperatingSystemBuild.ShouldBe(sent.OperatingSystemBuild);
        received.Architecture.ShouldBe(sent.Architecture);
        received.Antivirus.ShouldBe(sent.Antivirus);
        received.MacAddress.ShouldBe(sent.MacAddress);
        received.IpAddress.ShouldBe(sent.IpAddress);

        // The one decimal on this payload. Sent as a JSON number and read as
        // one, so a battery at 94.5% does not arrive as 94 or as 945.
        received.BatteryHealthPercent.ShouldBe(94.5m);
    }

    [Fact]
    public void TheSoftwareList_ArrivesAsSoftwareAndNotAsNull()
    {
        InventorySnapshot sent = Minimal() with
        {
            InstalledSoftware =
            [
                new InstalledSoftwareEntry("AutoCAD", "2026.1", "Autodesk"),
                new InstalledSoftwareEntry("Notepad++", null, null),
            ],
        };

        ServerInventory received = Round<InventorySnapshot, ServerInventory>(sent);

        received.InstalledSoftware.ShouldNotBeNull();
        received.InstalledSoftware.Count.ShouldBe(2);

        ServerSoftware first = received.InstalledSoftware.First();

        // The nested record is the easiest one to get wrong, because a rename
        // inside it leaves the outer list populated with empty entries — the
        // compliance report then shows a machine with two unnamed products.
        first.Name.ShouldBe("AutoCAD");
        first.Version.ShouldBe("2026.1");
        first.Publisher.ShouldBe("Autodesk");
    }

    [Fact]
    public void AMachineWithNothingOptionalToReport_StillBinds()
    {
        ServerInventory received = Round<InventorySnapshot, ServerInventory>(Minimal());

        // A desktop with no battery, a machine whose WMI classes half failed.
        // The hostname is the only thing the server needs to act on, and the
        // rest arriving null is a degraded snapshot rather than a refused one.
        received.Hostname.ShouldBe("BLR-LAP-0184");
        received.BatteryHealthPercent.ShouldBeNull();
        received.InstalledSoftware.ShouldBeNull();
    }

    [Fact]
    public void AHeartbeat_ArrivesWithEveryFieldIntact()
    {
        HeartbeatReading sent = new(
            Hostname: "BLR-LAP-0184",
            BiosSerialNumber: "JH9K2L3",
            CpuPercent: 12.75m,
            MemoryPercent: 63.5m,
            SystemDrivePercent: 8.25m,
            UptimeHours: 742,
            LoggedInUser: "fujitec\\suresh.k");

        ServerHeartbeat received = Round<HeartbeatReading, ServerHeartbeat>(sent);

        received.Hostname.ShouldBe(sent.Hostname);
        received.BiosSerialNumber.ShouldBe(sent.BiosSerialNumber);

        // Three decimals that drive alert thresholds. A drive at 8.25% free
        // rounded to 8 is still an alert; parsed as 825 is not, and nothing
        // would say so.
        received.CpuPercent.ShouldBe(12.75m);
        received.MemoryPercent.ShouldBe(63.5m);
        received.SystemDrivePercent.ShouldBe(8.25m);

        // Uptime crosses the 720-hour threshold the alert rules use, so it has
        // to survive as an integer rather than a rounded double.
        received.UptimeHours.ShouldBe(742);
        received.LoggedInUser.ShouldBe(sent.LoggedInUser);
    }

    [Fact]
    public void TheAgentAndTheServer_AgreeOnEveryPropertyName()
    {
        string[] agent = [.. typeof(InventorySnapshot).GetProperties().Select(p => p.Name).Order()];
        string[] server = [.. typeof(ServerInventory).GetProperties().Select(p => p.Name).Order()];

        // A field the server has gained is not a failure — the agent lags on
        // purpose and the server must treat its own new fields as optional. A
        // field the *agent* sends that the server has never heard of is: it
        // means somebody renamed one side and the data is going nowhere.
        string[] unknownToTheServer = [.. agent.Except(server, StringComparer.Ordinal)];

        unknownToTheServer.ShouldBeEmpty();
    }

    [Fact]
    public void TheAgentAndTheServer_AgreeOnEveryHeartbeatName()
    {
        string[] agent = [.. typeof(HeartbeatReading).GetProperties().Select(p => p.Name)];
        string[] server = [.. typeof(ServerHeartbeat).GetProperties().Select(p => p.Name)];

        agent.Except(server, StringComparer.Ordinal).ShouldBeEmpty();
    }

    [Fact]
    public void TheAgentSerialisesTheWayTheServerParses()
    {
        string json = PendingSnapshots.Serialise(Minimal());

        // Both sides use JsonSerializerDefaults.Web, which is camelCase. If the
        // agent ever stopped, the server would bind nothing and answer 200 —
        // the failure this whole file exists to prevent.
        // Case-sensitively on purpose: Shouldly's string comparison ignores
        // case by default, which would make "Hostname" match "hostname" and the
        // assertion prove the opposite of what it says.
        json.ShouldContain("\"hostname\"", Case.Sensitive);
        json.ShouldNotContain("\"Hostname\"", Case.Sensitive);
    }

    private static InventorySnapshot Minimal() => new(
        "BLR-LAP-0184", null, null, null, null, null, null, null,
        null, null, null, null, null, null, null, null);

    /// <summary>Sends a payload the way the agent does and reads it the way the server does.</summary>
    private static TServer Round<TAgent, TServer>(TAgent payload)
    {
        string json = PendingSnapshots.Serialise(payload);

        return JsonSerializer.Deserialize<TServer>(json, ServerOptions)
            ?? throw new InvalidOperationException("The server could not read the agent's payload at all.");
    }
}

using AMS.DiscoveryAgent.Collection;
using Shouldly;

namespace AMS.AgentTests;

/// <summary>
/// What the agent decides to report, before anything is sent.
/// </summary>
/// <remarks>
/// Both of these feed a report somebody acts on. The software list drives
/// licence compliance, where a missing entry is an unlicensed install nobody
/// sees and a spurious one is a licence somebody buys. Battery health drives
/// replacement on a fleet of laptops, where a fleet-wide error is a procurement
/// conversation.
/// </remarks>
public sealed class InstalledSoftwareReaderTests
{
    [Fact]
    public void RealSoftware_IsReported()
    {
        IReadOnlyList<InstalledSoftwareEntry> kept = InstalledSoftwareReader.Select(
        [
            Entry("Microsoft 365 Apps for enterprise", "16.0.17328", "Microsoft Corporation"),
        ]);

        kept.Count.ShouldBe(1);
        kept[0].Name.ShouldBe("Microsoft 365 Apps for enterprise");
        kept[0].Version.ShouldBe("16.0.17328");
        kept[0].Publisher.ShouldBe("Microsoft Corporation");
    }

    [Fact]
    public void AnEntryWithNoDisplayName_IsDropped()
    {
        // The component GUIDs a suite leaves behind. Nothing a person could
        // recognise, and nothing anybody licences.
        InstalledSoftwareReader.Select([Entry(null, "1.0", "Contoso")]).ShouldBeEmpty();
    }

    [Fact]
    public void AWindowsSystemComponent_IsDropped()
    {
        // Windows' own marker for "do not show in the Programs list". Following
        // it means the agent reports what the machine's own UI reports.
        InstalledSoftwareReader.Select(
        [
            Entry("Microsoft Visual C++ 2015 Redistributable", systemComponent: "1"),
        ]).ShouldBeEmpty();
    }

    [Fact]
    public void AChildOfAnotherProduct_IsDropped()
    {
        // The individual pieces of a suite. The parent is already listed, and
        // counting both makes one installation look like several.
        InstalledSoftwareReader.Select(
        [
            Entry("Office component", parentKeyName: "Microsoft 365"),
        ]).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Security Update")]
    [InlineData("Update")]
    [InlineData("Hotfix")]
    public void AnUpdate_IsDroppedByItsReleaseType(string releaseType)
    {
        InstalledSoftwareReader.Select(
        [
            Entry("Something patched", releaseType: releaseType),
        ]).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Security Update for Microsoft Office (KB5002624)")]
    [InlineData("Update for Windows 11")]
    [InlineData("Hotfix for the thing")]
    [InlineData("Some Product (KB1234567)")]
    public void AnUpdateWithNoReleaseType_IsStillDropped(string displayName)
    {
        // Plenty of update entries carry no ReleaseType at all, so the name is
        // the only signal left. A corporate laptop has hundreds of these and
        // none of them is licensable.
        InstalledSoftwareReader.Select([Entry(displayName)]).ShouldBeEmpty();
    }

    [Fact]
    public void SoftwareNamedLikeAnUpdateButNotOne_IsKept()
    {
        // The heuristic is deliberately narrow. Losing real software from the
        // compliance report is the failure that matters; a longer report is not.
        InstalledSoftwareReader.Select(
        [
            Entry("Windows Update Manager Pro"),
            Entry("Updater for Contoso CRM"),
        ]).Count.ShouldBe(2);
    }

    [Fact]
    public void TheSameProductInBothRegistryViews_IsReportedOnce()
    {
        IReadOnlyList<InstalledSoftwareEntry> kept = InstalledSoftwareReader.Select(
        [
            Entry("AutoCAD", "2026.1", "Autodesk"),
            Entry("AutoCAD", "2026.1", "Autodesk"),
        ]);

        // 32- and 64-bit views list some of the same products. A machine
        // reporting AutoCAD twice reads as two licences consumed, which on that
        // product is a real amount of money.
        kept.Count.ShouldBe(1);
    }

    [Fact]
    public void TwoVersionsOfOneProduct_AreBothReported()
    {
        // Genuinely two installations. Collapsing them would hide the old one,
        // which is usually the one that should have been uninstalled.
        InstalledSoftwareReader.Select(
        [
            Entry("Contoso CAD", "2025.4"),
            Entry("Contoso CAD", "2026.1"),
        ]).Count.ShouldBe(2);
    }

    [Fact]
    public void NamesAreTrimmedAndBlankFieldsBecomeNull()
    {
        InstalledSoftwareEntry kept = InstalledSoftwareReader.Select(
        [
            Entry("  Notepad++  ", "   ", "  "),
        ])[0];

        // A trailing space is enough to make the same product look like two
        // across a fleet, and "" is not a version anybody can compare.
        kept.Name.ShouldBe("Notepad++");
        kept.Version.ShouldBeNull();
        kept.Publisher.ShouldBeNull();
    }

    [Fact]
    public void TheListIsOrderedByName()
    {
        IReadOnlyList<InstalledSoftwareEntry> kept = InstalledSoftwareReader.Select(
        [
            Entry("Zoom"),
            Entry("Adobe Reader"),
            Entry("Microsoft Edge"),
        ]);

        // Stable order means two consecutive snapshots of an unchanged machine
        // are identical, so the audit diff shows nothing rather than everything.
        kept.Select(software => software.Name).ShouldBe(["Adobe Reader", "Microsoft Edge", "Zoom"]);
    }

    private static UninstallEntry Entry(
        string? displayName,
        string? version = "1.0",
        string? publisher = "Contoso",
        string? systemComponent = null,
        string? parentKeyName = null,
        string? releaseType = null) =>
        new(displayName, version, publisher, systemComponent, parentKeyName, releaseType);
}

/// <summary>Battery health, which is a replacement decision on a fleet.</summary>
public sealed class BatteryHealthTests
{
    [Fact]
    public void AHealthyBattery_ReadsNearOneHundred() =>
        BatteryHealth.Percent(fullChargeCapacity: 49_500, designCapacity: 50_000).ShouldBe(99.0m);

    [Fact]
    public void AWornBattery_ReadsLow() =>
        BatteryHealth.Percent(fullChargeCapacity: 31_000, designCapacity: 50_000).ShouldBe(62.0m);

    [Fact]
    public void ANewBatteryAboveItsDesignCapacity_IsCappedAtOneHundred()
    {
        // Routine on a new cell. Reporting 104% makes people ask what it means
        // instead of reading it as a percentage.
        BatteryHealth.Percent(fullChargeCapacity: 52_000, designCapacity: 50_000).ShouldBe(100m);
    }

    [Fact]
    public void AMachineWithNoBattery_ReadsAsUnknown()
    {
        // A desktop. Null says "not known"; zero would say "this battery is
        // dead", which is a replacement somebody would act on.
        BatteryHealth.Percent(null, null).ShouldBeNull();
    }

    [Theory]
    [InlineData(0, 50_000)]
    [InlineData(49_000, 0)]
    [InlineData(-1, 50_000)]
    public void ADriverReportingNonsense_ReadsAsUnknown(int full, int design) =>
        BatteryHealth.Percent(full, design).ShouldBeNull();

    [Fact]
    public void TheFigureIsRoundedToOneDecimal()
    {
        // Two decimals of a ratio between two ACPI readings is precision the
        // underlying numbers do not have.
        BatteryHealth.Percent(fullChargeCapacity: 41_234, designCapacity: 50_000).ShouldBe(82.5m);
    }
}

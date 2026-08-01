using FarImporter.Far;

using Shouldly;

namespace AMS.UnitTests.FarImport;

/// <summary>
/// What the register's columns mean, as opposed to what they are called.
/// </summary>
/// <remarks>
/// Every test here pins a reading of the source data that the column heading
/// actively argues against. They were derived by profiling the real 7,413-row
/// export rather than from the template, because the template says nothing about
/// which columns are populated with anything trustworthy.
/// </remarks>
public sealed class FarRowMapperTests
{
    private static FarRow Row(
        string? assetNumber = "PLM042012-001038",
        string? assetName = "Metal Cutting Machine",
        string? category = "Plant & Machinery",
        string? employeeCode = null,
        string? employeeName = null,
        decimal? disposalQuantity = null,
        DateOnly? disposalDate = null,
        decimal? grossValue = null,
        decimal? originalValue = null) =>
        new()
        {
            RowNumber = 4,
            AssetNumber = assetNumber,
            AssetName = assetName,
            AssetCategory = category,
            Branch = "Fujitec Factory Office",
            EmployeeCode = employeeCode,
            EmployeeName = employeeName,
            DisposalQuantity = disposalQuantity,
            DisposalDate = disposalDate,
            GrossValue = grossValue,
            OriginalValue = originalValue,
        };

    [Fact]
    public void DisposalDateAlone_DoesNotMeanDisposed()
    {
        // The trap this importer exists to avoid. Every one of the 7,413 rows
        // carries a disposal date — clustered in 2032, 2035 and 2027 — because the
        // column is a depreciation horizon wearing a disposal label. Reading it
        // literally marks the entire register terminal: nothing allocatable,
        // nothing movable, and an import that reports success.
        FarRow row = Row(disposalDate: new DateOnly(2032, 9, 8));

        FarRowMapper.IsDisposed(row).ShouldBeFalse();
        FarRowMapper.ResolveStatus(row).ShouldBe(FarRowMapper.StatusInStock);
    }

    [Fact]
    public void DisposalQuantity_IsWhatMeansDisposed()
    {
        // Populated on twelve rows of 7,413, matching the twelve carrying a
        // disposal gross value. Those twelve are the real disposals.
        FarRow row = Row(disposalQuantity: 1, disposalDate: new DateOnly(2024, 8, 27));

        FarRowMapper.IsDisposed(row).ShouldBeTrue();
        FarRowMapper.ResolveStatus(row).ShouldBe(FarRowMapper.StatusDisposed);
    }

    [Fact]
    public void ZeroDisposalQuantity_IsNotADisposal()
    {
        // A quantity column that holds 0 is saying nothing was disposed, not that
        // a disposal of nothing happened.
        FarRowMapper.IsDisposed(Row(disposalQuantity: 0)).ShouldBeFalse();
    }

    [Fact]
    public void AnAssetWithAHolder_IsAllocated()
    {
        FarRow row = Row(employeeCode: "00519", employeeName: "VelmayilK");

        FarRowMapper.ResolveStatus(row).ShouldBe(FarRowMapper.StatusAllocated);
    }

    [Fact]
    public void ADisposedAsset_KeepsNoHolder()
    {
        // The register leaves the last holder on a written-off row. Carrying that
        // through would show people assets they handed back years ago, on a My
        // Assets screen that is supposed to be the thing they can be asked about.
        FarRow row = Row(employeeCode: "00519", employeeName: "VelmayilK", disposalQuantity: 1);

        FarRowMapper.TryMap(row, out MappedAsset mapped, out _).ShouldBeTrue();

        mapped.EmployeeCode.ShouldBeNull();
        mapped.EmployeeName.ShouldBeNull();
        mapped.StatusName.ShouldBe(FarRowMapper.StatusDisposed);
    }

    [Fact]
    public void GrossValue_WinsOverOriginalValue()
    {
        // Gross is original plus capitalised additions, so where they differ it is
        // the figure that reconciles against the balance sheet.
        FarRow row = Row(grossValue: 470112.08m, originalValue: 450000m);

        FarRowMapper.ResolveCost(row).ShouldBe(470112.08m);
    }

    [Fact]
    public void ZeroCost_ReadsAsUnknownRatherThanFree()
    {
        // The register writes 0 where a value was never captured. Storing that as
        // a purchase cost asserts the asset was free, which the source does not say.
        FarRowMapper.ResolveCost(Row(grossValue: 0, originalValue: 0)).ShouldBeNull();
    }

    [Fact]
    public void CostFallsBackToOriginal_WhenGrossIsMissing()
    {
        FarRowMapper.ResolveCost(Row(grossValue: null, originalValue: 4500m)).ShouldBe(4500m);
    }

    [Fact]
    public void AMissingCategory_LandsSomewhereVisible()
    {
        // Rejecting the row would leave AMS holding fewer assets than the
        // spreadsheet it was loaded from — the one discrepancy an asset register
        // must never have. It goes somewhere obvious enough to be corrected.
        FarRowMapper.ResolveCategory(Row(category: null))
            .ShouldBe(FarRowMapper.UncategorisedCategory);
    }

    [Fact]
    public void ARowWithNoAssetNumber_IsRejectedRatherThanInvented()
    {
        FarRowMapper.TryMap(Row(assetNumber: null), out _, out FarRejection? rejection).ShouldBeFalse();

        rejection.ShouldNotBeNull();
        rejection.Reason.ShouldContain("asset number");
    }

    [Fact]
    public void ARowWithNoName_IsRejectedWithItsNumberAttached()
    {
        // The number is what makes the rejection actionable: somebody has to find
        // this row in a spreadsheet of seven thousand.
        FarRowMapper.TryMap(Row(assetName: " "), out _, out FarRejection? rejection).ShouldBeFalse();

        rejection.ShouldNotBeNull();
        rejection.AssetNumber.ShouldBe("PLM042012-001038");
        rejection.RowNumber.ShouldBe(4);
    }

    [Fact]
    public void ThePhysicalSpot_SurvivesIntoRemarks()
    {
        // AMS has one level of location and the register has two. The finer one is
        // what somebody actually uses to walk up to the asset during a physical
        // verification, so it is kept rather than dropped on the way in.
        FarRow row = Row() with { Location = "Building-2_EPL", TechnicalGroup = "Applicators" };

        string? remarks = FarRowMapper.ResolveRemarks(row);

        remarks.ShouldNotBeNull();
        remarks.ShouldContain("Building-2_EPL");
        remarks.ShouldContain("Applicators");
    }

    [Fact]
    public void LongNotes_AreCutToFitTheColumn()
    {
        // The register's longest narration is 1,396 characters against a
        // 1,000-character column. Uncapped, the import fails partway through the
        // first batch — and a dry run that skipped the write reported it clean.
        FarRow row = Row() with
        {
            Location = "Cochin_Install",
            TechnicalGroup = "Rapid inst tool kit",
            Narration = new string('x', 2000),
        };

        string? remarks = FarRowMapper.ResolveRemarks(row);

        remarks.ShouldNotBeNull();
        remarks.Length.ShouldBeLessThanOrEqualTo(FarRowMapper.RemarksLimit);
    }

    [Fact]
    public void WhenNotesAreCut_TheLocationSurvives()
    {
        // The narration gives way, not the location. Losing the tail of a
        // sentence somebody typed is recoverable; losing where the asset is
        // defeats the reason the field is populated at all.
        FarRow row = Row() with
        {
            Location = "Cochin_Install",
            TechnicalGroup = "Rapid inst tool kit",
            Narration = new string('x', 2000),
        };

        string? remarks = FarRowMapper.ResolveRemarks(row);

        remarks.ShouldNotBeNull();
        remarks.ShouldStartWith("Location: Cochin_Install");
        remarks.ShouldContain("Rapid inst tool kit");
        remarks.ShouldEndWith("…");
    }

    [Fact]
    public void ALongLocationAlone_IsStillCut()
    {
        // No narration to give way, so the structured part itself is clipped
        // rather than handed to the database at full length.
        FarRow row = Row() with { Location = new string('y', 1500) };

        FarRowMapper.ResolveRemarks(row)!.Length.ShouldBeLessThanOrEqualTo(FarRowMapper.RemarksLimit);
    }

    [Fact]
    public void NoNotes_MeansNoRemarks()
    {
        // An empty string here would overwrite whatever a person had typed into
        // the field on a later run.
        FarRowMapper.ResolveRemarks(Row()).ShouldBeNull();
    }
}

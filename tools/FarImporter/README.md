# FAR importer

Loads a Fujitec Fixed Asset Register export (`.xlsx`) into the AMS database.

```
dotnet run --project tools/FarImporter -- \
  --file "docs/Fujitec India- FAR as on 18-07-2026.xlsx" \
  --dry-run --report rejections.csv
```

Drop `--dry-run` to commit. `--connection` overrides
`ConnectionStrings:AssetManagement`.

Exit codes: `0` clean, `1` could not run, `2` ran but rejected rows.

## Why a tool and not a seeder

The file is three megabytes of live financial data. Parsing it at application
start would be paid on every start, and a seeder has nowhere to put a dry run or
a rejection report — which an import over seven thousand rows needs before
anyone commits it. A seeder also runs unattended, and this job's failure mode is
a wrong asset register that looks right.

## What the register actually says

These were established by profiling the real 18-07-2026 export, not by reading
the column headings. Several are the opposite of what the headings suggest.

| Column | What it looks like | What it is |
|---|---|---|
| `Disposal Date` | The date an asset left | **Populated on all 7,413 rows**, including assets in daily use, clustered in 2032/2035/2027. A depreciation horizon. Reading it literally marks the whole register disposed. |
| `Disposal Qty` | A quantity | The only trustworthy disposal signal — 12 rows, matching the 12 with a disposal gross value. |
| `Status` | A lifecycle status | Two values, `Post` and `New`: whether the *accounting entry* is posted. Nothing to do with where the asset is. |
| `Orignal Value` | A typo to fix | Spelt this way in the source. Corrected in the reader it matches nothing and every asset imports with no cost. |
| `Depreciation Percentage` | A rate | Present on every row, always `0`. |
| `PhysicalCondition` | A condition | One value across the file, on 48% of rows. |
| `EmpEMailAddress` | Contact details | Filled on three rows. |

Lifecycle status is therefore **derived**: disposed if a disposal quantity is
present, allocated if an employee code is, otherwise in stock.

## Mapping

| Register | AMS |
|---|---|
| `Asset No` | `Asset.AssetNumber` and `SapAssetNumber` (the register is SAP's own export) |
| `Branch` (24) | `Organization.Location` |
| `Location` (526) | `Asset.Remarks` — AMS has one level of location, the register has two, and the finer one is what a person uses to walk up to the asset |
| `Asset Category` (9) | `AssetCategory`, blank falls back to `Uncategorised` |
| `Asset Class` (13) | `Asset.SapAssetClass` |
| `EmployeeUniqueID` (930) | `Employee.EmployeeCode` — keyed on the code, never the name |
| `Vendor Name` (265) | `Vendor`, matched case-insensitively |
| `Gross Value`, else `Orignal Value` | `AssetPurchaseDetail.PurchaseCost`, zero read as unknown |

Reference data is created on the way in. Requiring 24 branches, 9 categories,
265 vendors and 930 employees to exist first means hand-entering them from the
same spreadsheet.

## Re-running

Every write is keyed on something the source owns, so a second run over an
unchanged file reports `assets unchanged` and writes nothing. The whole file is
one transaction: a register half-loaded reconciles against nothing, and finding
which half landed means comparing seven thousand rows by hand.

## Known data issues in the 18-07-2026 export

- Employee `02359` appears as both `Ashish.` and `AshishB`. Keyed on the code, so
  they stay one person; the disagreement is reported as a warning.
- `THE SUPREME INDUSTRIES LIMITED` and `The Supreme Industries Limited` are one
  vendor in two capitalisations. Merged — 265 names, 264 vendors.

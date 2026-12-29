# Tamp.DefectDojo.V2

> Tamp REST client for DefectDojo (API v2) — push SARIF findings and Dependency-Track FPF exports into engagements via import-scan / reimport-scan.

| Package | Status |
|---|---|
| `Tamp.DefectDojo.V2` | [![Tamp.DefectDojo.V2 on nuget.org](https://img.shields.io/nuget/v/Tamp.DefectDojo.V2?label=)](https://www.nuget.org/packages/Tamp.DefectDojo.V2) |

## Install

```bash
dotnet add package Tamp.DefectDojo.V2
```

Multi-targets net10 / net11.

## Which call to use

DefectDojo's two endpoints name their target differently, and so do the methods:

| You have | Call | Target |
|---|---|---|
| An engagement id, first push | `ImportScanAsync` / `ImportSarifAsync` | a new test in that engagement |
| A test id (the `TestId` an earlier push returned) | `ReimportScanIntoTestAsync` / `ReimportSarifIntoTestAsync` | that test |
| Product and engagement names | `ReimportScanAsync` / `ReimportSarifAsync` | the newest test of this scan type in the engagement, or the one with `TestTitle` |

An engagement id cannot be the target of a reimport: `reimport-scan` ignores it. A reimport with neither a test id nor both names throws `ArgumentException` before anything is sent.

For CI, reimport by name on every build. With `AutoCreateContext` (on by default) DefectDojo creates the engagement and the test on the first push:

```csharp
using var dd = new DefectDojoClient(new DefectDojoSettings { BaseUrl = new Uri(url), Token = token });

var result = await dd.ReimportSarifAsync(log, new DefectDojoImportOptions
{
    ProductName = "Shop",
    EngagementName = "CI",
    TestTitle = "Tamp SAST",
    // Only needed if DefectDojo is to create the product as well:
    // ProductTypeName = "Web applications",
});

// Or, with an id kept from an earlier push:
await dd.ReimportSarifIntoTestAsync(result.TestId, log);
```

## Why a satellite repo

This package previously shipped from the main `tamp` repo (up to 1.11.1). It moved to its own satellite at 1.11.2 (TAM-254) so:

- Tool releases don't gate Tamp.Core releases (and vice versa).
- Adopters can pin the wrapper independently of Tamp.Core minors.
- The wrapper's release cadence tracks the wrapped tool instead of the whole framework.

Package ID, namespace, public API, and version line are unchanged — adopters see no break.

## License

MIT — see [LICENSE](LICENSE).

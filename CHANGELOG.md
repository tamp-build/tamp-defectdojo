# Changelog

All notable changes recorded here. [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) format; [SemVer](https://semver.org/spec/v2.0.0.html) versions.

## [Unreleased]

## [1.13.0] - 2026-12-28 - Reimport by test id or by name

### Fixed

- **A reimport given only an engagement id always failed** ([#18](https://github.com/tamp-build/tamp-defectdojo/issues/18)). `ReimportScanAsync` and `ReimportSarifAsync` took an engagement id and sent it as `engagement`, but DefectDojo's `reimport-scan` has no such field and drops it. It finds its target by test id, or by product name and engagement name. So a call without names got HTTP 400 `["product_name parameter missing"]`, also when the engagement held a matching test.

  In a call **with** names the id was ignored without a word: the findings went to the engagement named in `EngagementName`, whatever id was passed.

  `engagement` is no longer sent to `reimport-scan`. A reimport that has neither a test id nor both names now throws `ArgumentException` before anything is sent, and the message says what to pass. `import-scan` does take an engagement id; `ImportScanAsync` and `ImportSarifAsync` are unchanged.

### Added

- **`ReimportScanIntoTestAsync` and `ReimportSarifIntoTestAsync`** reimport into a test by its id: the `TestId` that every import and reimport returns.
- **`ReimportScanAsync` and `ReimportSarifAsync` overloads without an engagement id**, which find the target by `ProductName` and `EngagementName` (and `TestTitle`, if set).
- **`DefectDojoImportOptions.ProductTypeName`.** `AutoCreateContext` could create an engagement and a test but never a product, because DefectDojo refuses to create one without a product type name and there was no way to send it.

### Deprecated

- The `ReimportScanAsync` and `ReimportSarifAsync` overloads that take an engagement id. Calls that set both names keep working as before.

### After upgrading

- A call that sets `ProductName` and `EngagementName`: drop the engagement id argument. Until you do, the compiler reports CS0618, which is an error in a project that treats warnings as errors. If the id and the name meant different engagements, your findings are in the named one.
- A call that passed only an engagement id: set both names, or keep the `TestId` from the first import and use `ReimportSarifIntoTestAsync`.

## [1.12.0] - 2026-11-20 - .NET 11 in, .NET 8 and .NET 9 out

### Changed

- **Multi-targets `net10.0;net11.0`** instead of `net8.0;net9.0;net10.0` ([ADR 0015](https://github.com/tamp-build/tamp/blob/main/docs/adr/0015-target-framework-strategy.md)). .NET 11 shipped 2026-11-10 and .NET 8 and .NET 9 reached end of support the same day; the rule is to add a TFM the day a release ships and drop one the day Microsoft ends its support. `global.json` pins SDK 11.0.100.

  **If you target `net8.0` or `net9.0`, stay on the previous version** — this one carries no assets your project can resolve.

- **`Tamp.*` pinned to 1.21.0**, which carries a SARIF fix worth knowing about if this package's output is read as evidence: before 1.21.0, a SARIF result whose scanner omitted `level` was read as `none` — the least severe value — instead of the declared `warning`, on every runtime before net11 ([tamp#166](https://github.com/tamp-build/tamp/issues/166)).

- **Publishing moved to nuget.org trusted publishing (OIDC).** The `tamp_nuget_api_key` org secret expired 2026-11-01 along with every other pre-2026-08-17 nuget.org key. The publish job now mints a short-lived key from its own OIDC token, so there is no long-lived credential to rotate or leak.

## [1.11.3] — 2026-09-27

### Added

- Package now ships XML documentation files (`.xml`) alongside the assembly, so consumers get IntelliSense and API docs. (Mirrors [tamp-build/tamp#3](https://github.com/tamp-build/tamp/pull/50).)

### Changed

- **TAM-254 — Repository migration.** Moved from the main `tamp` monorepo into this satellite repo. Package ID, namespace, public API, and version line unchanged — adopters see no break.

## [1.11.1] and earlier

Shipped from the main `tamp` monorepo. See [`tamp-build/tamp` CHANGELOG](https://github.com/tamp-build/tamp/blob/main/CHANGELOG.md) for the pre-migration history.

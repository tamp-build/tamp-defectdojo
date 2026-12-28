namespace Tamp.DefectDojo.V2;

/// <summary>
/// Optional flags passed alongside an import or reimport. Defaults match
/// the canonical Wave 1 pattern: active findings, unverified (let humans
/// triage), close-old-findings on reimport so retired CVEs go inactive
/// automatically.
/// </summary>
public sealed record DefectDojoImportOptions
{
    /// <summary>Mark findings active on import.</summary>
    public bool Active { get; init; } = true;

    /// <summary>Mark findings verified on import. Default false — Wave 1 leaves verification to human triage.</summary>
    public bool Verified { get; init; }

    /// <summary>On reimport, retire findings that aren't present in the new scan. Default true (the right answer for our retention model).</summary>
    public bool CloseOldFindings { get; init; } = true;

    /// <summary>Optional ISO-8601 date label for the scan. Defaults to today (UTC) DD-side when omitted.</summary>
    public DateOnly? ScanDate { get; init; }

    /// <summary>Optional build identifier — links the scan back to the CI run.</summary>
    public string? BuildId { get; init; }

    /// <summary>
    /// Product name. Required for every reimport that does not name a test id:
    /// DD finds the target by product name and engagement name, never by an
    /// engagement id. Together with <see cref="AutoCreateContext"/>, lets DD
    /// find-or-create the engagement + test on first push so reimport-scan
    /// works idempotently from build #1. When an id is sent as well (an
    /// engagement id on import, a test id on reimport), DD refuses the push if
    /// the two disagree.
    /// </summary>
    public string? ProductName { get; init; }

    /// <summary>
    /// Product type name. Needed only when <see cref="AutoCreateContext"/> is to create a product that does
    /// not exist yet: DD refuses to create a product without one. When the product exists, it must be of this type.
    /// </summary>
    public string? ProductTypeName { get; init; }

    /// <summary>Engagement name, within <see cref="ProductName"/>. Required with it for a reimport that does not name a test id. If several engagements of the product have this name, DD takes the newest.</summary>
    public string? EngagementName { get; init; }

    /// <summary>Test title (i.e. which scanner produced the findings, e.g. "Tamp SAST", "Tamp SCA"). DD groups reimports by test title within an engagement. Without it a reimport by name goes to the newest test of the scan type.</summary>
    public string? TestTitle { get; init; }

    /// <summary>Let DD auto-create the engagement and test on first push when ProductName / EngagementName / TestTitle are supplied, and the product too when <see cref="ProductTypeName"/> is. Default true — the right answer for CI.</summary>
    public bool AutoCreateContext { get; init; } = true;
}

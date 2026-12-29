using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Tamp.Sarif;

namespace Tamp.DefectDojo.V2;

/// <summary>
/// REST client for DefectDojo API v2. Two operations cover the Wave 1
/// sink leg of the chain:
/// <list type="bullet">
///   <item><see cref="ImportScanAsync"/> — POST <c>/api/v2/import-scan/</c> (first push of a scan into an engagement).</item>
///   <item><see cref="ReimportScanAsync(DefectDojoScanType, string, DefectDojoImportOptions, CancellationToken)"/> and <see cref="ReimportScanIntoTestAsync"/> — POST <c>/api/v2/reimport-scan/</c> (every subsequent push; reconciles against prior scan so triage notes survive).</item>
/// </list>
/// The two endpoints name their target differently. <c>import-scan</c>
/// takes an engagement id. <c>reimport-scan</c> has no engagement id: it
/// takes a test id, or a product name and an engagement name.
/// Auth is <c>Authorization: Token &lt;api-v2-key&gt;</c> (note the
/// <c>Token</c> scheme, not <c>Bearer</c>). Bodies are multipart-form
/// per DD's documented contract.
/// </summary>
public sealed class DefectDojoClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    public DefectDojoClient(DefectDojoSettings settings)
        : this(settings, http: null, ownsHttp: true)
    {
    }

    internal DefectDojoClient(DefectDojoSettings settings, HttpClient? http, bool ownsHttp = false)
    {
        if (settings is null) throw new ArgumentNullException(nameof(settings));

        if (http is null)
        {
            _http = new HttpClient { BaseAddress = settings.BaseUrl };
            _ownsHttp = true;
        }
        else
        {
            _http = http;
            if (_http.BaseAddress is null) _http.BaseAddress = settings.BaseUrl;
            _ownsHttp = ownsHttp;
        }

        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Token", settings.RevealToken());
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    /// <summary>First push of a scan into an engagement. Use a reimport method for subsequent pushes to preserve triage continuity; the returned <see cref="DefectDojoScanResult.TestId"/> is what <see cref="ReimportScanIntoTestAsync"/> takes.</summary>
    public Task<DefectDojoScanResult> ImportScanAsync(
        DefectDojoScanType scanType,
        int engagementId,
        string scanPayload,
        DefectDojoImportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return PostScanAsync(ImportPath, scanType, ("engagement", engagementId), scanPayload, options, cancellationToken);
    }

    /// <summary>
    /// Subsequent push into the test with this id, as returned in <see cref="DefectDojoScanResult.TestId"/>
    /// by an earlier import or reimport. Marks resolved findings inactive, reactivates regressions,
    /// preserves triage notes.
    /// </summary>
    /// <remarks>
    /// No names are needed. If <see cref="DefectDojoImportOptions.ProductName"/> or
    /// <see cref="DefectDojoImportOptions.EngagementName"/> is set, DefectDojo refuses the reimport
    /// when the test does not belong to it. A test id that does not exist is an error, whatever
    /// <see cref="DefectDojoImportOptions.AutoCreateContext"/> says.
    /// </remarks>
    public Task<DefectDojoScanResult> ReimportScanIntoTestAsync(
        DefectDojoScanType scanType,
        int testId,
        string scanPayload,
        DefectDojoImportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        if (testId <= 0) throw new ArgumentOutOfRangeException(nameof(testId), testId, "A DefectDojo test id is a positive number.");
        return PostScanAsync(ReimportPath, scanType, ("test", testId), scanPayload, options, cancellationToken);
    }

    /// <summary>
    /// Subsequent push, with the target found by name: <see cref="DefectDojoImportOptions.ProductName"/> and
    /// <see cref="DefectDojoImportOptions.EngagementName"/>, and <see cref="DefectDojoImportOptions.TestTitle"/>
    /// if set. Without a title DefectDojo takes the newest test of this scan type in the engagement. Marks
    /// resolved findings inactive, reactivates regressions, preserves triage notes.
    /// </summary>
    /// <remarks>
    /// With <see cref="DefectDojoImportOptions.AutoCreateContext"/> (the default) this also works for the first
    /// push: DefectDojo creates what does not exist yet. To let it create the product too, set
    /// <see cref="DefectDojoImportOptions.ProductTypeName"/>.
    /// </remarks>
    /// <exception cref="ArgumentException"><see cref="DefectDojoImportOptions.ProductName"/> or <see cref="DefectDojoImportOptions.EngagementName"/> is not set. Nothing was sent.</exception>
    public Task<DefectDojoScanResult> ReimportScanAsync(
        DefectDojoScanType scanType,
        string scanPayload,
        DefectDojoImportOptions options,
        CancellationToken cancellationToken = default)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        return PostScanAsync(ReimportPath, scanType, targetId: null, scanPayload, options, cancellationToken);
    }

    /// <summary>
    /// Reimport by name; <paramref name="engagementId"/> is not used. DefectDojo's <c>reimport-scan</c> does not
    /// accept an engagement id, so the target is <see cref="DefectDojoImportOptions.ProductName"/> +
    /// <see cref="DefectDojoImportOptions.EngagementName"/>, and a call without both throws before anything is sent.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="DefectDojoImportOptions.ProductName"/> or <see cref="DefectDojoImportOptions.EngagementName"/> is not set. Nothing was sent.</exception>
    [Obsolete(EngagementIdObsolete)]
    public Task<DefectDojoScanResult> ReimportScanAsync(
        DefectDojoScanType scanType,
        int engagementId,
        string scanPayload,
        DefectDojoImportOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return PostScanAsync(ReimportPath, scanType, targetId: null, scanPayload, options, cancellationToken);
    }

    /// <summary>Convenience: serialise a Tamp.Sarif <see cref="SarifLog"/> and import it.</summary>
    public Task<DefectDojoScanResult> ImportSarifAsync(int engagementId, SarifLog log, DefectDojoImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (log is null) throw new ArgumentNullException(nameof(log));
        return ImportScanAsync(DefectDojoScanType.Sarif, engagementId, SarifWriter.Serialize(log), options, cancellationToken);
    }

    /// <summary>Convenience: serialise a Tamp.Sarif <see cref="SarifLog"/> and reimport it into the test with this id. See <see cref="ReimportScanIntoTestAsync"/>.</summary>
    public Task<DefectDojoScanResult> ReimportSarifIntoTestAsync(int testId, SarifLog log, DefectDojoImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (log is null) throw new ArgumentNullException(nameof(log));
        return ReimportScanIntoTestAsync(DefectDojoScanType.Sarif, testId, SarifWriter.Serialize(log), options, cancellationToken);
    }

    /// <summary>Convenience: serialise a Tamp.Sarif <see cref="SarifLog"/> and reimport it, with the target found by name. See <see cref="ReimportScanAsync(DefectDojoScanType, string, DefectDojoImportOptions, CancellationToken)"/>.</summary>
    /// <exception cref="ArgumentException"><see cref="DefectDojoImportOptions.ProductName"/> or <see cref="DefectDojoImportOptions.EngagementName"/> is not set. Nothing was sent.</exception>
    public Task<DefectDojoScanResult> ReimportSarifAsync(SarifLog log, DefectDojoImportOptions options, CancellationToken cancellationToken = default)
    {
        if (log is null) throw new ArgumentNullException(nameof(log));
        return ReimportScanAsync(DefectDojoScanType.Sarif, SarifWriter.Serialize(log), options, cancellationToken);
    }

    /// <summary>
    /// Reimport by name; <paramref name="engagementId"/> is not used, because DefectDojo's <c>reimport-scan</c> does
    /// not accept one. A call without <see cref="DefectDojoImportOptions.ProductName"/> and
    /// <see cref="DefectDojoImportOptions.EngagementName"/> throws before anything is sent.
    /// </summary>
    /// <exception cref="ArgumentException"><see cref="DefectDojoImportOptions.ProductName"/> or <see cref="DefectDojoImportOptions.EngagementName"/> is not set. Nothing was sent.</exception>
    [Obsolete(EngagementIdObsolete)]
    public Task<DefectDojoScanResult> ReimportSarifAsync(int engagementId, SarifLog log, DefectDojoImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        if (log is null) throw new ArgumentNullException(nameof(log));
        return ReimportScanAsync(DefectDojoScanType.Sarif, engagementId, SarifWriter.Serialize(log), options, cancellationToken);
    }

    private const string ImportPath = "api/v2/import-scan/";
    private const string ReimportPath = "api/v2/reimport-scan/";

    private const string EngagementIdObsolete =
        "DefectDojo's reimport-scan ignores an engagement id. Use the overload without one and set ProductName and EngagementName, " +
        "or use ReimportScanIntoTestAsync / ReimportSarifIntoTestAsync with a test id.";

    private async Task<DefectDojoScanResult> PostScanAsync(
        string path,
        DefectDojoScanType scanType,
        (string Field, int Id)? targetId,
        string scanPayload,
        DefectDojoImportOptions? options,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(scanPayload)) throw new ArgumentException("Scan payload must be non-empty.", nameof(scanPayload));

        options ??= new DefectDojoImportOptions();

        // Without a test id, DefectDojo refuses every reimport that lacks one of the two names.
        if (targetId is null && (string.IsNullOrEmpty(options.ProductName) || string.IsNullOrEmpty(options.EngagementName)))
        {
            throw new ArgumentException(
                "A DefectDojo reimport needs a target, and an engagement id is not one: reimport-scan ignores it. " +
                "Set ProductName and EngagementName (and TestTitle, if the engagement holds more than one test of this scan type), " +
                "or reimport by test id with ReimportScanIntoTestAsync / ReimportSarifIntoTestAsync. " +
                "The test id is the TestId that ImportScanAsync / ImportSarifAsync returned. Nothing was sent.",
                nameof(options));
        }

        using var form = new MultipartFormDataContent
        {
            { new StringContent(scanType.ToWireValue(), Encoding.UTF8), "scan_type" },
            { new StringContent(options.Active ? "true" : "false", Encoding.UTF8), "active" },
            { new StringContent(options.Verified ? "true" : "false", Encoding.UTF8), "verified" },
            { new StringContent(options.CloseOldFindings ? "true" : "false", Encoding.UTF8), "close_old_findings" },
        };

        if (targetId is { } target)
            form.Add(new StringContent(target.Id.ToString(CultureInfo.InvariantCulture), Encoding.UTF8), target.Field);
        if (options.ScanDate is { } scanDate)
            form.Add(new StringContent(scanDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), "scan_date");
        if (!string.IsNullOrEmpty(options.BuildId))
            form.Add(new StringContent(options.BuildId, Encoding.UTF8), "build_id");
        if (!string.IsNullOrEmpty(options.ProductName))
            form.Add(new StringContent(options.ProductName, Encoding.UTF8), "product_name");
        if (!string.IsNullOrEmpty(options.ProductTypeName))
            form.Add(new StringContent(options.ProductTypeName, Encoding.UTF8), "product_type_name");
        if (!string.IsNullOrEmpty(options.EngagementName))
            form.Add(new StringContent(options.EngagementName, Encoding.UTF8), "engagement_name");
        if (!string.IsNullOrEmpty(options.TestTitle))
            form.Add(new StringContent(options.TestTitle, Encoding.UTF8), "test_title");
        if (options.AutoCreateContext)
            form.Add(new StringContent("true", Encoding.UTF8), "auto_create_context");

        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(scanPayload));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        form.Add(fileContent, "file", scanType.ToUploadFilename());

        using var response = await _http.PostAsync(path, form, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"DefectDojo {path} failed with HTTP {(int)response.StatusCode} {response.ReasonPhrase}. Body: {body}");
        }

        var parsed = JsonSerializer.Deserialize(body, DefectDojoJsonContext.Default.ImportScanResponse);
        var testId = parsed?.TestId ?? parsed?.Test ?? 0;
        if (testId == 0)
            throw new InvalidOperationException($"DefectDojo {path} returned no test id. Body: {body}");

        return new DefectDojoScanResult
        {
            TestId = testId,
            FindingsCreated = parsed?.Statistics?.After?.Total?.Created,
            FindingsClosed = parsed?.Statistics?.After?.Total?.Closed,
        };
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}

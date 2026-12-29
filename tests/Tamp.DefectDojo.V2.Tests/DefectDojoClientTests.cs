using System.Net;
using Tamp.Sarif;
using Xunit;

namespace Tamp.DefectDojo.V2.Tests;

public class DefectDojoClientTests
{
    private static DefectDojoSettings DefaultSettings() => new()
    {
        BaseUrl = new Uri("https://dd.example.test"),
        Token = new Secret("dd-test-token", "dd-token-value-abcdef"),
    };

    private static (DefectDojoClient Client, RecordingHandler Handler) BuildClient(Action<RecordingHandler> routes)
    {
        var handler = new RecordingHandler();
        routes(handler);
        var http = new HttpClient(handler);
        var client = new DefectDojoClient(DefaultSettings(), http, ownsHttp: true);
        return (client, handler);
    }

    [Fact]
    public async Task ImportScan_Sends_Post_To_Import_Scan_Endpoint()
    {
        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.Created,
            """{ "test_id": 42, "statistics": { "after": { "total": { "created": 7, "closed": 0 } } } }"""));

        using var _ = client;
        var result = await client.ImportScanAsync(DefectDojoScanType.Sarif, engagementId: 99, scanPayload: """{ "version": "2.1.0", "runs": [] }""");

        Assert.Equal(42, result.TestId);
        Assert.Equal(7, result.FindingsCreated);
        Assert.Equal(0, result.FindingsClosed);

        var recorded = Assert.Single(handler.Recorded);
        Assert.Equal(HttpMethod.Post, recorded.Method);
        Assert.EndsWith("/api/v2/import-scan/", recorded.Uri.AbsolutePath);
        Assert.StartsWith("multipart/form-data", recorded.ContentType);
    }

    private const string EmptySarif = """{ "version": "2.1.0", "runs": [] }""";

    private static readonly DefectDojoImportOptions Named = new() { ProductName = "Shop", EngagementName = "CI" };

    /// <summary>
    /// A DefectDojo that resolves a reimport's target the way DefectDojo 3.6.300 does: by <c>test</c>, or by
    /// <c>product_name</c> + <c>engagement_name</c>. It never looks at <c>engagement</c>.
    /// </summary>
    private static (DefectDojoClient Client, RecordingHandler Handler) BuildReimportClient(int testId = 100) =>
        BuildClient(h => h.WhenForm(HttpMethod.Post, "/api/v2/reimport-scan/", form =>
            form.ContainsKey("test") ? (HttpStatusCode.Created, $$"""{ "test_id": {{form["test"]}} }""")
            : !form.ContainsKey("product_name") ? (HttpStatusCode.BadRequest, """["product_name parameter missing"]""")
            : !form.ContainsKey("engagement_name") ? (HttpStatusCode.BadRequest, """["engagement_name parameter missing"]""")
            : (HttpStatusCode.Created, $$"""{ "test_id": {{testId}} }""")));

    [Fact]
    public async Task Reimport_Into_Test_Sends_The_Test_Id_And_No_Engagement()
    {
        var (client, handler) = BuildReimportClient();
        using var _ = client;

        var result = await client.ReimportScanIntoTestAsync(DefectDojoScanType.Sarif, testId: 77, EmptySarif);

        Assert.Equal(77, result.TestId);
        var form = Assert.Single(handler.Recorded).Form;
        Assert.Equal("77", form["test"]);
        Assert.Equal(
            ["active", "auto_create_context", "close_old_findings", "file", "scan_type", "test", "verified"],
            form.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Reimport_Into_Test_Rejects_An_Id_That_Is_Not_Positive(int testId)
    {
        var (client, handler) = BuildReimportClient();
        using var _ = client;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ReimportScanIntoTestAsync(DefectDojoScanType.Sarif, testId, EmptySarif));

        Assert.Empty(handler.Recorded);
    }

    [Fact]
    public async Task Reimport_By_Name_Sends_The_Names_And_No_Id()
    {
        var (client, handler) = BuildReimportClient();
        using var _ = client;

        await client.ReimportScanAsync(DefectDojoScanType.Sarif, EmptySarif, Named with { TestTitle = "Tamp SAST", ProductTypeName = "Web" });

        var form = Assert.Single(handler.Recorded).Form;
        Assert.Equal("Shop", form["product_name"]);
        Assert.Equal("Web", form["product_type_name"]);
        Assert.Equal("CI", form["engagement_name"]);
        Assert.Equal("Tamp SAST", form["test_title"]);
        Assert.Equal("true", form["auto_create_context"]);
        Assert.DoesNotContain("engagement", form.Keys);
        Assert.DoesNotContain("test", form.Keys);
    }

    [Fact]
    public async Task Optional_Name_Fields_Are_Absent_When_Not_Set()
    {
        var (client, handler) = BuildReimportClient();
        using var _ = client;

        await client.ReimportScanAsync(DefectDojoScanType.Sarif, EmptySarif, Named with { AutoCreateContext = false });

        Assert.Equal(
            ["active", "close_old_findings", "engagement_name", "file", "product_name", "scan_type", "verified"],
            Assert.Single(handler.Recorded).Form.Keys.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Shop", null)]
    [InlineData(null, "CI")]
    [InlineData("", "CI")]
    public async Task Reimport_Without_A_Target_Fails_Before_Sending_And_Says_What_To_Pass(string? product, string? engagement)
    {
        var (client, handler) = BuildReimportClient();
        using var _ = client;
        var options = new DefectDojoImportOptions { ProductName = product, EngagementName = engagement };

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => client.ReimportScanAsync(DefectDojoScanType.Sarif, EmptySarif, options));

        Assert.Contains("ProductName", ex.Message);
        Assert.Contains("EngagementName", ex.Message);
        Assert.Contains("ReimportScanIntoTestAsync", ex.Message);
        Assert.Empty(handler.Recorded);
    }

    [Fact]
    public async Task Reimport_By_Name_Rejects_Null_Options()
    {
        var (client, _) = BuildReimportClient();
        using var _2 = client;
        await Assert.ThrowsAsync<ArgumentNullException>(() => client.ReimportScanAsync(DefectDojoScanType.Sarif, EmptySarif, null!));
    }

#pragma warning disable CS0618 // the overloads that take an engagement id
    [Fact]
    public async Task Old_Reimport_With_Only_An_Engagement_Id_Fails_Before_Sending()
    {
        var (client, handler) = BuildReimportClient();
        using var _ = client;

        var scan = await Assert.ThrowsAsync<ArgumentException>(() => client.ReimportScanAsync(DefectDojoScanType.Sarif, engagementId: 12, EmptySarif));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ReimportSarifAsync(engagementId: 12, new SarifLog { Runs = [] }));

        Assert.Contains("engagement id", scan.Message);
        Assert.Empty(handler.Recorded);
    }

    [Fact]
    public async Task Old_Reimport_With_Names_Still_Works_And_Does_Not_Send_The_Engagement_Id()
    {
        var (client, handler) = BuildReimportClient(testId: 100);
        using var _ = client;

        var scan = await client.ReimportScanAsync(DefectDojoScanType.Sarif, engagementId: 12, EmptySarif, Named);
        var sarif = await client.ReimportSarifAsync(engagementId: 12, new SarifLog { Runs = [] }, Named);

        Assert.Equal(100, scan.TestId);
        Assert.Equal(100, sarif.TestId);
        Assert.Equal(2, handler.Recorded.Count);
        Assert.All(handler.Recorded, r => Assert.DoesNotContain("engagement", r.Form.Keys));
        Assert.All(handler.Recorded, r => Assert.Equal("CI", r.Form["engagement_name"]));
    }
#pragma warning restore CS0618

    [Fact]
    public async Task ReimportScan_Sends_Post_To_Reimport_Scan_Endpoint()
    {
        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/reimport-scan/", HttpStatusCode.Created, """{ "test_id": 100 }"""));

        using var _ = client;
        var result = await client.ReimportScanAsync(DefectDojoScanType.Sarif, EmptySarif, Named);

        Assert.Equal(100, result.TestId);
        Assert.EndsWith("/api/v2/reimport-scan/", handler.Recorded[0].Uri.AbsolutePath);
    }

    [Fact]
    public async Task Authorization_Header_Uses_Token_Scheme_Not_Bearer()
    {
        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.Created, """{ "test_id": 1 }"""));

        using var _ = client;
        await client.ImportScanAsync(DefectDojoScanType.Sarif, 1, """{ "version": "2.1.0", "runs": [] }""");

        Assert.Equal("Token dd-token-value-abcdef", handler.Recorded[0].Authorization);
    }

    [Theory]
    [InlineData(DefectDojoScanType.Sarif, "SARIF")]
    [InlineData(DefectDojoScanType.DependencyTrackFpf, "Dependency Track Finding Packaging Format (FPF) Export")]
    public async Task Scan_Type_Wire_Value_Matches_DefectDojo_Convention(DefectDojoScanType scanType, string expectedWireValue)
    {
        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.Created, """{ "test_id": 1 }"""));

        using var _ = client;
        await client.ImportScanAsync(scanType, 1, """{ "anything": true }""");

        AssertHasFormField(handler.Recorded[0].BodyText!, "scan_type");
        Assert.Contains(expectedWireValue, handler.Recorded[0].BodyText);
    }

    private static void AssertHasFormField(string body, string fieldName)
    {
        // .NET's MultipartFormDataContent may or may not quote simple field names
        // depending on runtime version. Accept both forms.
        var quoted = $"name=\"{fieldName}\"";
        var unquoted = $"name={fieldName}";
        Assert.True(
            body.Contains(quoted, StringComparison.Ordinal) || body.Contains(unquoted, StringComparison.Ordinal),
            $"Multipart form field '{fieldName}' not found in body (looked for {quoted} or {unquoted}).\nBody:\n{body}");
    }

    [Fact]
    public async Task Multipart_Body_Contains_All_Required_Form_Fields()
    {
        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.Created, """{ "test_id": 1 }"""));

        using var _ = client;
        await client.ImportScanAsync(DefectDojoScanType.Sarif, engagementId: 314, scanPayload: """{ "version": "2.1.0", "runs": [] }""");

        var body = handler.Recorded[0].BodyText!;
        AssertHasFormField(body, "scan_type");
        Assert.Equal("314", handler.Recorded[0].Form["engagement"]);
        Assert.DoesNotContain("test", handler.Recorded[0].Form.Keys);
        AssertHasFormField(body, "active");
        AssertHasFormField(body, "verified");
        AssertHasFormField(body, "close_old_findings");
        AssertHasFormField(body, "file");
        Assert.Contains("scan.sarif", body);
    }

    [Fact]
    public async Task Options_Override_Default_Form_Values_When_Provided()
    {
        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.Created, """{ "test_id": 1 }"""));

        using var _ = client;
        var options = new DefectDojoImportOptions
        {
            Active = false,
            Verified = true,
            CloseOldFindings = false,
            ScanDate = new DateOnly(2026, 5, 17),
            BuildId = "ci-run-12345",
        };

        await client.ImportScanAsync(DefectDojoScanType.Sarif, 1, """{ "anything": true }""", options);

        var body = handler.Recorded[0].BodyText!;
        Assert.Contains("2026-05-17", body);
        Assert.Contains("ci-run-12345", body);
        // Per-field value placement: each form part's value follows the empty line after its Content-Disposition.
        // Match either quoted or unquoted name= form, and accept any whitespace between header end and value.
        Assert.Matches(@"name=""?active""?\s*\r?\n\s*\r?\n\s*false", body);
        Assert.Matches(@"name=""?verified""?\s*\r?\n\s*\r?\n\s*true", body);
        Assert.Matches(@"name=""?close_old_findings""?\s*\r?\n\s*\r?\n\s*false", body);
    }

    [Fact]
    public async Task Empty_Payload_Throws()
    {
        var (client, _) = BuildClient(_ => { });
        using var _2 = client;
        await Assert.ThrowsAsync<ArgumentException>(() => client.ImportScanAsync(DefectDojoScanType.Sarif, 1, ""));
    }

    [Fact]
    public async Task Http_Error_Throws_With_Body_Detail()
    {
        var (client, _) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.BadRequest,
            """{ "scan_type": ["This field is required."] }"""));

        using var _2 = client;
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.ImportScanAsync(DefectDojoScanType.Sarif, 1, """{ "version": "2.1.0", "runs": [] }"""));

        Assert.Contains("400", ex.Message);
        Assert.Contains("scan_type", ex.Message);
    }

    [Fact]
    public async Task Missing_Test_Id_In_Response_Throws()
    {
        var (client, _) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.Created, """{ "statistics": {} }"""));

        using var _ = client;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ImportScanAsync(DefectDojoScanType.Sarif, 1, """{ "version": "2.1.0", "runs": [] }"""));
    }

    [Fact]
    public async Task Falls_Back_To_Test_Field_When_TestId_Not_Returned()
    {
        // DD versions vary: some return "test", some "test_id". Accept either.
        var (client, _) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.Created, """{ "test": 77 }"""));

        using var _ = client;
        var result = await client.ImportScanAsync(DefectDojoScanType.Sarif, 1, """{ "version": "2.1.0", "runs": [] }""");

        Assert.Equal(77, result.TestId);
    }

    [Fact]
    public async Task ImportSarifAsync_Serialises_Log_And_Uses_Sarif_Scan_Type()
    {
        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/import-scan/", HttpStatusCode.Created, """{ "test_id": 1 }"""));

        using var _ = client;
        var log = new SarifLog
        {
            Runs = [new SarifRun
            {
                Tool = new SarifTool { Driver = new SarifToolComponent { Name = "opengrep" } },
                Results = [new SarifResult { RuleId = "r1", Level = SarifLevel.Error, Message = new SarifMessage { Text = "issue" } }],
            }],
        };

        await client.ImportSarifAsync(engagementId: 50, log);

        var body = handler.Recorded[0].BodyText!;
        Assert.Contains("SARIF", body);
        Assert.Contains("opengrep", body);
        Assert.Contains("scan.sarif", body);
    }

    [Fact]
    public async Task ReimportSarifAsync_Hits_Reimport_Endpoint_With_Sarif_Body()
    {
        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/reimport-scan/", HttpStatusCode.Created, """{ "test_id": 7 }"""));

        using var _ = client;
        var log = new SarifLog
        {
            Runs = [new SarifRun { Tool = new SarifTool { Driver = new SarifToolComponent { Name = "trivy" } } }],
        };

        var result = await client.ReimportSarifAsync(log, Named);
        var intoTest = await client.ReimportSarifIntoTestAsync(testId: 7, log);

        Assert.Equal(7, result.TestId);
        Assert.EndsWith("/api/v2/reimport-scan/", handler.Recorded[0].Uri.AbsolutePath);
        Assert.Contains("trivy", handler.Recorded[0].BodyText);
        Assert.Equal("SARIF", handler.Recorded[0].Form["scan_type"]);

        Assert.Equal(7, intoTest.TestId);
        Assert.Equal("7", handler.Recorded[1].Form["test"]);
        Assert.Contains("trivy", handler.Recorded[1].Form["file"]);
    }

    [Fact]
    public async Task Fpf_Passthrough_Preserves_Raw_Body_Verbatim()
    {
        // The whole point of the FPF passthrough: whatever DT exports goes to DD
        // unmodified so VEX-suppression rationale survives. Verify we don't
        // re-serialise / re-format the bytes.
        const string rawFpf = """{"version":"1.2","findings":[{"vulnerability":{"id":"CVE-2024-21907"},"analysis":{"state":"not_affected","detail":"verbatim text from DT"}}]}""";

        var (client, handler) = BuildClient(h => h.When(
            HttpMethod.Post, "/api/v2/reimport-scan/", HttpStatusCode.Created, """{ "test_id": 1 }"""));

        using var _ = client;
        await client.ReimportScanAsync(DefectDojoScanType.DependencyTrackFpf, rawFpf, Named);

        var body = handler.Recorded[0].BodyText!;
        Assert.Contains(rawFpf, body);
        Assert.Contains("findings.fpf.json", body);
        Assert.Contains("Dependency Track Finding Packaging Format (FPF) Export", body);
    }

    [Fact]
    public void Settings_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new DefectDojoClient(null!));
    }
}

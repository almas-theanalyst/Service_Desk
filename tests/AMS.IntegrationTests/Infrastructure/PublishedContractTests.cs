using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Shouldly;

namespace AMS.IntegrationTests.Infrastructure;

/// <summary>
/// That the OpenAPI document the mobile client is checked against is still the
/// one this build serves.
/// </summary>
/// <remarks>
/// The mobile models are hand-written and guarded by a Dart test that reads a
/// committed copy of the API's schema. That guard is only as good as the copy:
/// a snapshot nobody regenerates keeps passing against a contract that no longer
/// exists, which is worse than no guard at all because it reads as green.
/// <para>
/// This is the other half. Change a schema the mobile client uses without
/// refreshing the file and the failure happens here, in the suite that already
/// runs, rather than months later on somebody's phone.
/// </para>
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class PublishedContractTests(AmsApiFactory factory)
{
    /// <summary>Where the committed copy lives, relative to the repository root.</summary>
    private const string SnapshotPath = "src/Mobile/ams_mobile/test/support/ams-openapi.json";

    /// <summary>
    /// The schemas the mobile client binds to.
    /// </summary>
    /// <remarks>
    /// Only these are compared. The document as a whole changes whenever any
    /// endpoint anywhere gains a field, and a test that failed on all of that
    /// would be regenerated reflexively rather than read — which is how a guard
    /// stops being one.
    /// </remarks>
    private static readonly string[] MobileSchemas =
    [
        "SignInResponse",
        "CycleProgress",
        "VerificationRow",
        "RecordVerificationRequest",
        "PhotoUploadResponse",
    ];

    [Fact]
    public async Task TheCommittedSchemaMatchesWhatThisBuildServes()
    {
        JsonObject published = await PublishedSchemasAsync();
        JsonObject committed = CommittedSchemas();

        List<string> drifted = [];

        foreach (string name in MobileSchemas)
        {
            string? live = Properties(published, name);
            string? snapshot = Properties(committed, name);

            if (!string.Equals(live, snapshot, StringComparison.Ordinal))
            {
                drifted.Add($"{name}: serves [{live}] but the snapshot says [{snapshot}]");
            }
        }

        drifted.ShouldBeEmpty(
            "The mobile client is checked against a stale contract. Regenerate it: "
            + "curl http://localhost:1600/openapi/v1.json -o " + SnapshotPath);
    }

    [Fact]
    public async Task EverySchemaTheMobileClientUsesIsStillPublished()
    {
        JsonObject published = await PublishedSchemasAsync();

        foreach (string name in MobileSchemas)
        {
            // A schema removed outright is the loudest version of this failure
            // and the easiest to miss, because the Dart guard would report every
            // field of it as unknown rather than saying the shape had gone.
            published.ContainsKey(name).ShouldBeTrue($"{name} is no longer published.");
        }
    }

    /// <summary>The property names of one schema, ordered, as a comparable string.</summary>
    private static string? Properties(JsonObject schemas, string name)
    {
        if (schemas[name] is not JsonObject schema || schema["properties"] is not JsonObject properties)
        {
            return null;
        }

        // Names only. Comparing whole schema objects would fail on a description
        // being reworded, which tells the mobile client nothing.
        return string.Join(",", properties.Select(property => property.Key).Order(StringComparer.Ordinal));
    }

    private async Task<JsonObject> PublishedSchemasAsync()
    {
        using HttpClient client = factory.CreateAnonymousClient();

        JsonObject? document = await client.GetFromJsonAsync<JsonObject>(
            new Uri("/openapi/v1.json", UriKind.Relative));

        document.ShouldNotBeNull();

        return document["components"]!["schemas"]!.AsObject();
    }

    private static JsonObject CommittedSchemas()
    {
        string path = Path.Combine(RepositoryRoot(), SnapshotPath);

        File.Exists(path).ShouldBeTrue($"{SnapshotPath} is missing.");

        JsonObject document = JsonNode.Parse(File.ReadAllText(path))!.AsObject();

        return document["components"]!["schemas"]!.AsObject();
    }

    /// <summary>Walks up from the test binary until the solution file appears.</summary>
    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AMS.slnx")))
        {
            directory = directory.Parent;
        }

        directory.ShouldNotBeNull("Could not find the repository root from the test output directory.");

        return directory.FullName;
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AMS.IntegrationTests.Infrastructure;
using Shouldly;

namespace AMS.IntegrationTests.Verification;

/// <summary>
/// Uploading the photograph a verifier took.
/// </summary>
/// <remarks>
/// Separate from recording the verification on purpose: the capture happens in a
/// stock room with no signal and syncs later, and the photo is the largest part
/// of it by two orders of magnitude. Uploading it on its own means a failed image
/// transfer costs the image and not the verification.
/// <para>
/// It is also the only endpoint in the application that writes a file, which
/// makes the checks around it — a size cap, an allowlist of content types and a
/// generated name — the ones worth having pinned.
/// </para>
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class VerificationPhotoTests(AmsApiFactory factory)
{
    private sealed record PhotoUploadResponse(string PhotoPath);

    [Fact]
    public async Task Upload_StoresTheFileAndReturnsItsPath()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await UploadAsync(client, Jpeg(), "image/jpeg");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        PhotoUploadResponse? body = await response.Content.ReadFromJsonAsync<PhotoUploadResponse>();

        body.ShouldNotBeNull();

        // The path goes straight into the capture's PhotoPath, so a row that
        // points at nothing is a verification with no evidence behind it.
        File.Exists(Path.Combine(factory.FileStorageRoot, body.PhotoPath)).ShouldBeTrue();
    }

    [Fact]
    public async Task Upload_ReturnsARelativePath()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await UploadAsync(client, Jpeg(), "image/jpeg");

        PhotoUploadResponse body = (await response.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        // Relative, so moving the storage root does not invalidate every row
        // that points into it. Forward slashes, so the stored value reads the
        // same whichever OS wrote it.
        Path.IsPathRooted(body.PhotoPath).ShouldBeFalse();
        body.PhotoPath.ShouldNotContain(@"\");
        body.PhotoPath.ShouldStartWith("verification/");
    }

    [Fact]
    public async Task Upload_FilesThePhotoUnderItsCycleAndAsset()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await UploadAsync(
            client, Jpeg(), "image/jpeg", cycleId: 7, assetId: 42);

        PhotoUploadResponse body = (await response.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        // The layout is what makes a cycle's evidence retrievable years later
        // without a database to join against.
        body.PhotoPath.ShouldStartWith("verification/7/42/");
    }

    [Fact]
    public async Task Upload_NamesTheFileItself()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await UploadAsync(
            client, Jpeg(), "image/jpeg", fileName: "../../../etc/passwd");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        PhotoUploadResponse body = (await response.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        // A client controls the filename it sends, and a filename is the
        // shortest path from "user uploaded a photo" to writing outside the
        // storage root. The stored name is generated and the extension comes
        // from the content type, never from what was sent.
        body.PhotoPath.ShouldNotContain("..");
        body.PhotoPath.ShouldNotContain("passwd");
        body.PhotoPath.ShouldEndWith(".jpg");
    }

    [Fact]
    public async Task Upload_GivesTwoPhotosOfTheSameAssetDifferentNames()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage first = await UploadAsync(client, Jpeg(), "image/jpeg", assetId: 9);
        using HttpResponseMessage second = await UploadAsync(client, Jpeg(), "image/jpeg", assetId: 9);

        string one = (await first.Content.ReadFromJsonAsync<PhotoUploadResponse>())!.PhotoPath;
        string two = (await second.Content.ReadFromJsonAsync<PhotoUploadResponse>())!.PhotoPath;

        // A re-take must not overwrite the first attempt. Both are evidence, and
        // which one the auditor meant is not this endpoint's decision.
        one.ShouldNotBe(two);
    }

    [Theory]
    [InlineData("image/png", ".png")]
    [InlineData("image/webp", ".webp")]
    [InlineData("IMAGE/JPEG", ".jpg")]
    public async Task Upload_AcceptsTheImageTypesAPhoneProduces(string contentType, string extension)
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await UploadAsync(client, Jpeg(), contentType);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        PhotoUploadResponse body = (await response.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;

        // Matched case-insensitively, because a client that sends "IMAGE/JPEG"
        // is sending a JPEG.
        body.PhotoPath.ShouldEndWith(extension);
    }

    [Fact]
    public async Task Upload_OfAnEmptyFile_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await UploadAsync(client, [], "image/jpeg");

        // A zero-byte upload is a failed capture on the phone, not a photo.
        // Storing it would leave a row pointing at an empty file.
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Upload_OfSomethingThatIsNotAnImage_IsRefused()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await UploadAsync(
            client, "MZ\0"u8.ToArray(), "application/octet-stream");

        // An allowlist rather than a blocklist: the interesting uploads are the
        // ones nobody thought to exclude.
        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Upload_LargerThanTheCap_IsRefusedWithoutBeingStored()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int filesBefore = CountStoredFiles();

        using HttpResponseMessage response = await UploadAsync(
            client, new byte[(10 * 1024 * 1024) + 1], "image/jpeg");

        // A phone JPEG is well under this; anything above it is a video, a
        // burst, or somebody pointing the endpoint at a file share.
        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);

        CountStoredFiles().ShouldBe(filesBefore);
    }

    [Fact]
    public async Task Upload_WithoutTheRecordCapability_ReturnsForbidden()
    {
        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await UploadAsync(client, Jpeg(), "image/jpeg");

        response.StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
    }

    /// <summary>Four bytes of JPEG header. Enough to be a file; nothing reads it.</summary>
    private static byte[] Jpeg() => [0xFF, 0xD8, 0xFF, 0xE0];

    private int CountStoredFiles() =>
        Directory.Exists(factory.FileStorageRoot)
            ? Directory.GetFiles(factory.FileStorageRoot, "*", SearchOption.AllDirectories).Length
            : 0;

    private static async Task<HttpResponseMessage> UploadAsync(
        HttpClient client,
        byte[] content,
        string contentType,
        int cycleId = 1,
        int assetId = 1,
        string fileName = "photo.jpg")
    {
        using MultipartFormDataContent form = [];

        ByteArrayContent file = new(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        form.Add(file, "file", fileName);

        return await client.PostAsync(
            new Uri($"/api/verification/photo?cycleId={cycleId}&assetId={assetId}", UriKind.Relative),
            form);
    }
}

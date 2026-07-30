using System.Globalization;
using AMS.Api.Common.Auth;
using AMS.Api.Common.Configuration;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace AMS.Api.Modules.Verification.Features.UploadPhoto;

/// <summary>Where the stored photo lives. Goes straight into the capture's <c>PhotoPath</c>.</summary>
public sealed record PhotoUploadResponse(string PhotoPath);

/// <summary>
/// Accepts the photograph a verifier took, and returns the path to store against
/// the capture.
/// </summary>
/// <remarks>
/// Separate from recording the verification, deliberately. The capture happens
/// in a stock room with no signal and syncs later; the photo is the largest part
/// of it by two orders of magnitude. Uploading it on its own means a failed
/// image transfer costs the image, not the verification — and the mobile client
/// can retry the upload without re-submitting a capture the server may already
/// have accepted.
/// </remarks>
internal static class UploadVerificationPhotoEndpoint
{
    /// <summary>
    /// Cap on one photo. A phone camera JPEG is well under this; anything above
    /// it is a video, a burst, or someone pointing the endpoint at a file share.
    /// </summary>
    private const long MaxBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Content types accepted. An allowlist rather than a blocklist, because the
    /// interesting uploads are the ones nobody thought to exclude.
    /// </summary>
    private static readonly Dictionary<string, string> AllowedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = ".jpg",
        ["image/png"] = ".png",
        ["image/webp"] = ".webp",
    };

    public static RouteGroupBuilder MapUploadPhoto(this RouteGroupBuilder group)
    {
        group.MapPost("/photo", HandleAsync)
             .RequireCapability(Capabilities.VerificationRecord)
             .DisableAntiforgery()
             .WithName("UploadVerificationPhoto")
             .WithSummary("Upload a verification photograph and get its stored path.");

        return group;
    }

    private static async Task<Results<Ok<PhotoUploadResponse>, ProblemHttpResult>> HandleAsync(
        IFormFile file,
        int cycleId,
        int assetId,
        IOptions<AmsOptions> options,
        IUserContext caller,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);

        if (file.Length == 0)
        {
            return TypedResults.Problem("The photo is empty.", statusCode: StatusCodes.Status400BadRequest);
        }

        if (file.Length > MaxBytes)
        {
            return TypedResults.Problem(
                "That photo is larger than 10 MB.",
                statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        if (!AllowedTypes.TryGetValue(file.ContentType ?? string.Empty, out string? extension))
        {
            return TypedResults.Problem(
                "Only JPEG, PNG and WebP images are accepted.",
                statusCode: StatusCodes.Status415UnsupportedMediaType);
        }

        // The stored name is generated, never taken from the upload. A client
        // controls the filename it sends, and a filename is the shortest path
        // from "user uploaded a photo" to writing outside the storage root.
        string fileName = string.Create(
            CultureInfo.InvariantCulture,
            $"{Guid.NewGuid():N}{extension}");

        string relativeDirectory = Path.Combine(
            "verification",
            cycleId.ToString(CultureInfo.InvariantCulture),
            assetId.ToString(CultureInfo.InvariantCulture));

        string absoluteDirectory = Path.Combine(options.Value.FileStorageRoot, relativeDirectory);

        Directory.CreateDirectory(absoluteDirectory);

        string absolutePath = Path.Combine(absoluteDirectory, fileName);

        await using (FileStream target = File.Create(absolutePath))
        {
            await file.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
        }

        // A relative path, so moving the storage root does not invalidate every
        // row that points into it.
        string storedPath = Path.Combine(relativeDirectory, fileName).Replace('\\', '/');

        return TypedResults.Ok(new PhotoUploadResponse(storedPath));
    }
}

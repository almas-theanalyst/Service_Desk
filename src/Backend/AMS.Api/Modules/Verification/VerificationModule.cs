using AMS.Api.Common.Abstractions;
using AMS.Api.Modules.Verification.Features.ManageCycles;
using AMS.Api.Modules.Verification.Features.RecordVerification;
using AMS.Api.Modules.Verification.Features.UploadPhoto;

namespace AMS.Api.Modules.Verification;

/// <summary>
/// Physical verification cycles and the captures that fill them.
/// </summary>
/// <remarks>
/// The capture is the mobile app's job — QR, GPS, photo, condition — and this
/// module is the desktop half plus the endpoint the app posts to. One
/// verification per asset per cycle is a unique index, which is what makes the
/// app's offline queue safe to flush twice after a flaky connection.
/// </remarks>
internal sealed class VerificationModule : IModule
{
    public string Name => "Verification";

    public void RegisterServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapGroup("/api/verification")
                 .WithTags("Verification")
                 .MapVerification()
                 .MapUploadPhoto()
                 .MapCycles();
    }
}

using AMS.Api.Common.Auth;
using AMS.Api.Modules.SapSync.Data;
using AMS.Api.Modules.SapSync.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;

namespace AMS.Api.Modules.SapSync.Features.RunSync;

/// <summary>
/// Running a sync on demand.
/// </summary>
/// <remarks>
/// The same two services the worker schedules, exposed so somebody can run one
/// now. That is the difference between "SAP was down last night, we will see
/// tomorrow" and "SAP is back, drain it".
/// </remarks>
internal static class RunSyncEndpoints
{
    public static RouteGroupBuilder MapRunSync(this RouteGroupBuilder group)
    {
        group.MapPost("/pull", PullAsync)
             .RequireCapability(Capabilities.SapManage)
             .WithName("RunSapAssetPull")
             .WithSummary("Pull assets changed in SAP since the watermark.");

        group.MapPost("/drain", DrainAsync)
             .RequireCapability(Capabilities.SapManage)
             .WithName("RunSapTransferDrain")
             .WithSummary("Post pending completed transfers to SAP.");

        return group;
    }

    private static async Task<Results<Ok<SapPullResult>, ProblemHttpResult>> PullAsync(
        SapAssetPullService pull,
        IOptions<SapOptions> options,
        CancellationToken cancellationToken)
    {
        if (Disabled(options, out ProblemHttpResult? problem))
        {
            return problem;
        }

        try
        {
            return TypedResults.Ok(await pull.RunAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (SapException exception)
        {
            // 502, not 500. The failure is in a system upstream of this one, and
            // saying so is the difference between somebody paging the SAP team
            // and somebody reading these logs.
            return TypedResults.Problem(exception.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<Results<Ok<SapDrainResult>, ProblemHttpResult>> DrainAsync(
        SapTransferDrainService drain,
        IOptions<SapOptions> options,
        CancellationToken cancellationToken)
    {
        if (Disabled(options, out ProblemHttpResult? problem))
        {
            return problem;
        }

        // The drain does not throw on a SAP failure: it marks the record failed
        // and carries on, because one unpostable transfer must not stop the
        // other ninety-nine.
        return TypedResults.Ok(await drain.RunAsync(cancellationToken).ConfigureAwait(false));
    }

    private static bool Disabled(IOptions<SapOptions> options, out ProblemHttpResult problem)
    {
        if (options.Value.Enabled)
        {
            problem = TypedResults.Problem("unused");

            return false;
        }

        problem = TypedResults.Problem(
            "The SAP integration is switched off in configuration.",
            statusCode: StatusCodes.Status409Conflict);

        return true;
    }
}

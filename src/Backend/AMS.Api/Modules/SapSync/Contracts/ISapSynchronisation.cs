using AMS.Api.Modules.SapSync.Domain;

namespace AMS.Api.Modules.SapSync.Contracts;

/// <summary>Pulls assets changed in SAP since the watermark and applies them.</summary>
public interface ISapAssetPull
{
    Task<SapPullResult> RunAsync(CancellationToken cancellationToken);
}

/// <summary>Posts completed transfers to SAP.</summary>
public interface ISapTransferDrain
{
    Task<SapDrainResult> RunAsync(CancellationToken cancellationToken);
}

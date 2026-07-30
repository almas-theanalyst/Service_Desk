namespace AMS.Api.Modules.Assets.Contracts;

/// <summary>
/// How many assets sit at each branch and are held by each employee.
/// </summary>
/// <remarks>
/// The Assets module's published port. The Organization screen shows these
/// counts beside branches and employees, and this interface is the only way it
/// is allowed to ask — reaching into <c>Assets.Domain</c> from another module
/// would tie the two together permanently, and an architecture test fails the
/// build if one tries.
/// </remarks>
public interface IAssetHoldingReads
{
    /// <summary>Asset count per <c>Organization.Location.Id</c>.</summary>
    Task<IReadOnlyDictionary<int, int>> CountByLocationAsync(CancellationToken cancellationToken);

    /// <summary>Asset count per <c>Organization.Employee.Id</c>, counting only current holdings.</summary>
    Task<IReadOnlyDictionary<int, int>> CountByEmployeeAsync(CancellationToken cancellationToken);
}

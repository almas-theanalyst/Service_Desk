namespace AMS.Api.Common.Abstractions;

/// <summary>
/// A vertical slice of the application. Implementations are discovered by
/// reflection at startup, so adding a module never requires editing
/// <c>Program.cs</c>.
/// </summary>
/// <remarks>
/// Implementations must have a public parameterless constructor and must not
/// depend on another module's internals — only on its <c>Contracts</c>
/// namespace. An architecture test enforces this.
/// </remarks>
public interface IModule
{
    /// <summary>
    /// Route prefix this module owns, e.g. <c>/api/assets</c>. Used only for
    /// diagnostics and the module listing endpoint; mapping itself happens in
    /// <see cref="MapEndpoints"/>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Registers this module's services. Called once at startup, before the
    /// container is built.
    /// </summary>
    void RegisterServices(IServiceCollection services, IConfiguration configuration);

    /// <summary>
    /// Maps this module's endpoints. Called once after the application is built.
    /// </summary>
    void MapEndpoints(IEndpointRouteBuilder endpoints);
}

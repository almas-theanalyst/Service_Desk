using System.Reflection;
using AMS.Api.Common.Abstractions;
using NetArchTest.Rules;
using Shouldly;

namespace AMS.UnitTests.Architecture;

/// <summary>
/// The module boundary, enforced.
/// </summary>
/// <remarks>
/// This is the test that justifies the rule. During this system's construction
/// the boundary was crossed four separate times — Organization joining into
/// Assets, Assets joining back into Organization, Verification enumerating
/// assets directly, SapSync reading a transfer's sync column. Every one felt
/// reasonable while being written. A boundary nobody checks does not exist in
/// six months, so it is checked here.
/// </remarks>
public sealed class ModuleBoundaryTests
{
    private static readonly Assembly Api = typeof(IModule).Assembly;

    /// <summary>Every module folder under <c>Modules/</c>.</summary>
    private static readonly string[] ModuleNames =
    [
        "Identity", "Organization", "Assets", "Allocations", "Movements",
        "Transfers", "ServiceDesk", "Contracts", "Verification",
        "Notifications", "Reporting", "SapSync", "Discovery",
    ];

    public static TheoryData<string> Modules
    {
        get
        {
            TheoryData<string> data = new();

            foreach (string module in ModuleNames)
            {
                data.Add(module);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_DoesNotDependOnAnotherModulesDomain(string module)
    {
        string[] foreignDomains =
        [
            .. ModuleNames
                      .Where(other => !string.Equals(other, module, StringComparison.Ordinal))
                      .Select(other => $"AMS.Api.Modules.{other}.Domain")
        ];

        TestResult result = Types.InAssembly(Api)
            .That().ResideInNamespace($"AMS.Api.Modules.{module}")
            .ShouldNot().HaveDependencyOnAny(foreignDomains)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            $"{module} reaches into another module's Domain. Cross-module reads go through " +
            $"a Contracts interface. Offenders: {Describe(result)}");
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_DoesNotDependOnAnotherModulesData(string module)
    {
        // Data holds the EF configurations and the port implementations. Naming
        // a concrete implementation from another module defeats the interface
        // even when the interface exists.
        string[] foreignData =
        [
            .. ModuleNames
                      .Where(other => !string.Equals(other, module, StringComparison.Ordinal))
                      .Select(other => $"AMS.Api.Modules.{other}.Data")
        ];

        TestResult result = Types.InAssembly(Api)
            .That().ResideInNamespace($"AMS.Api.Modules.{module}")
            .ShouldNot().HaveDependencyOnAny(foreignData)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            $"{module} names another module's Data namespace. Depend on the Contracts " +
            $"interface, not the implementation. Offenders: {Describe(result)}");
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_DoesNotDependOnAnotherModulesFeatures(string module)
    {
        // Features are endpoints and their request/response records. One module
        // reusing another's DTO couples two HTTP contracts together, and they
        // then have to change in lockstep forever.
        string[] foreignFeatures =
        [
            .. ModuleNames
                      .Where(other => !string.Equals(other, module, StringComparison.Ordinal))
                      .Select(other => $"AMS.Api.Modules.{other}.Features")
        ];

        TestResult result = Types.InAssembly(Api)
            .That().ResideInNamespace($"AMS.Api.Modules.{module}")
            .ShouldNot().HaveDependencyOnAny(foreignFeatures)
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            $"{module} depends on another module's Features. Offenders: {Describe(result)}");
    }

    [Fact]
    public void Common_DoesNotDependOnAnyModule()
    {
        // The dependency runs one way. Common providing something a module needs
        // is fine; Common knowing which modules exist is how a shared kernel
        // turns into a second copy of the application.
        TestResult result = Types.InAssembly(Api)
            .That().ResideInNamespace("AMS.Api.Common")
            .ShouldNot().HaveDependencyOn("AMS.Api.Modules")
            .GetResult();

        result.IsSuccessful.ShouldBeTrue(
            $"Common depends on a module. Offenders: {Describe(result)}");
    }

    [Fact]
    public void EveryModule_ImplementsIModule()
    {
        // Modules are discovered by reflection, so a module class that does not
        // implement the interface is not registered and not mapped — and the
        // symptom is a 404 on every one of its routes, with nothing in the log.
        IEnumerable<Type> moduleClasses = Api.GetTypes()
            .Where(type => type.Name.EndsWith("Module", StringComparison.Ordinal)
                        && type is { IsClass: true, IsAbstract: false }
                        && type.Namespace?.StartsWith("AMS.Api.Modules", StringComparison.Ordinal) == true);

        foreach (Type moduleClass in moduleClasses)
        {
            typeof(IModule).IsAssignableFrom(moduleClass).ShouldBeTrue(
                $"{moduleClass.Name} looks like a module but does not implement IModule, " +
                "so none of its endpoints would be mapped.");
        }
    }

    [Fact]
    public void EveryModule_IsDiscoverable()
    {
        int discovered = Api.GetTypes()
            .Count(type => type is { IsClass: true, IsAbstract: false } && typeof(IModule).IsAssignableFrom(type));

        discovered.ShouldBe(ModuleNames.Length);
    }

    private static string Describe(TestResult result) =>
        result.FailingTypeNames is null
            ? "none reported"
            : string.Join(", ", result.FailingTypeNames);
}

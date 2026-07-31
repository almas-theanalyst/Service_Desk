using AMS.Api.Modules.Identity.Domain;
using Shouldly;

namespace AMS.UnitTests.Identity;

/// <summary>
/// Precedence is deny → grant → roles.
/// </summary>
/// <remarks>
/// The highest-priority tests in the suite. Every authorisation decision in the
/// system is downstream of this function, and its failure mode is silent: too
/// many capabilities and nothing errors, too few and a screen is merely empty.
/// </remarks>
public sealed class CapabilityResolverTests
{
    [Fact]
    public void Resolve_WithNoRolesAndNoOverrides_GrantsNothing()
    {
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve([], []);

        result.ShouldBeEmpty();
    }

    [Fact]
    public void Resolve_WithOneRole_GrantsThatRolesCapabilities()
    {
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve(
            [["asset.view", "asset.edit"]],
            []);

        result.ShouldBe(["asset.edit", "asset.view"]);
    }

    [Fact]
    public void Resolve_WithSeveralRoles_GrantsTheUnion()
    {
        // The reason a user may hold many roles at all: the branch lead who is
        // also a technician gets both sets, not the larger of the two.
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve(
            [
                ["asset.view", "allocation.approve"],
                ["request.assign", "asset.view"],
            ],
            []);

        result.ShouldBe(["allocation.approve", "asset.view", "request.assign"]);
    }

    [Fact]
    public void Resolve_WithOverlappingRoles_DoesNotDuplicate()
    {
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve(
            [["asset.view"], ["asset.view"], ["asset.view"]],
            []);

        result.ShouldBe(["asset.view"]);
    }

    [Fact]
    public void Resolve_WithUserGrant_AddsCapabilityNoRoleProvides()
    {
        // The whole reason per-user grants exist: one person needing one extra
        // permission must not become a role that then accumulates members.
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve(
            [["asset.view"]],
            [new UserCapabilityOverride { CapabilityName = "contract.manage", IsGranted = true }]);

        result.ShouldBe(["asset.view", "contract.manage"]);
    }

    [Fact]
    public void Resolve_WithUserDeny_RemovesCapabilityTheRoleGrants()
    {
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve(
            [["asset.view", "asset.scrap"]],
            [new UserCapabilityOverride { CapabilityName = "asset.scrap", IsGranted = false }]);

        result.ShouldBe(["asset.view"]);
    }

    [Fact]
    public void Resolve_WhenDenyAndGrantCollide_DenyWins()
    {
        // Deny beating grant is the direction a mistake should fail in. The
        // alternative silently restores access somebody deliberately removed.
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve(
            [],
            [
                new UserCapabilityOverride { CapabilityName = "asset.scrap", IsGranted = true },
                new UserCapabilityOverride { CapabilityName = "asset.scrap", IsGranted = false },
            ]);

        result.ShouldBeEmpty();
    }

    [Fact]
    public void Resolve_WhenDeniedCapabilityIsGrantedByAnotherRole_StillDenies()
    {
        // The case the precedence exists for: revoking someone's access must not
        // quietly fail the moment they are added to another role.
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve(
            [
                ["allocation.approve"],
                ["allocation.approve", "asset.view"],
            ],
            [new UserCapabilityOverride { CapabilityName = "allocation.approve", IsGranted = false }]);

        result.ShouldBe(["asset.view"]);
    }

    [Fact]
    public void Resolve_WithDenyForCapabilityNobodyHas_ChangesNothing()
    {
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve(
            [["asset.view"]],
            [new UserCapabilityOverride { CapabilityName = "sap.manage", IsGranted = false }]);

        result.ShouldBe(["asset.view"]);
    }

    [Fact]
    public void Resolve_ReturnsCapabilitiesInStableOrder()
    {
        // Ordered so the claim set a token carries is deterministic — two
        // sign-ins by the same user should not produce different tokens for
        // reasons nobody can see.
        IReadOnlyCollection<string> first = CapabilityResolver.Resolve(
            [["report.view", "asset.view"], ["allocation.view"]],
            []);

        IReadOnlyCollection<string> second = CapabilityResolver.Resolve(
            [["allocation.view"], ["asset.view", "report.view"]],
            []);

        first.ShouldBe(second);
    }

    [Fact]
    public void Resolve_WithInactiveRoleAlreadyFilteredOut_ReflectsOnlyWhatWasPassed()
    {
        // Guards the contract rather than the implementation: filtering inactive
        // roles is the caller's job, and this documents that the resolver does
        // not silently second-guess it.
        IReadOnlyCollection<string> result = CapabilityResolver.Resolve([["asset.view"]], []);

        result.ShouldNotContain("asset.edit");
    }
}

using AMS.Api.Modules.ServiceDesk.Domain;
using Shouldly;

namespace AMS.UnitTests.ServiceDesk;

/// <summary>
/// The ticket workflow, exhaustively.
/// </summary>
/// <remarks>
/// The interesting property is not that legal transitions work — it is that
/// every illegal one is refused, and there are far more of those. This walks the
/// whole matrix rather than sampling it.
/// </remarks>
public sealed class RequestStatusMachineTests
{
    private static readonly string[] AllStatuses =
    [
        RequestStatusMachine.Open,
        RequestStatusMachine.Assigned,
        RequestStatusMachine.InProgress,
        RequestStatusMachine.OnHold,
        RequestStatusMachine.Resolved,
        RequestStatusMachine.Closed,
        RequestStatusMachine.Rejected,
    ];

    /// <summary>Every legal pairing, written out rather than derived from the implementation.</summary>
    private static readonly HashSet<(string From, RequestTransition Transition)> Legal =
    [
        (RequestStatusMachine.Open, RequestTransition.Assign),
        (RequestStatusMachine.Assigned, RequestTransition.Assign),
        (RequestStatusMachine.InProgress, RequestTransition.Assign),
        (RequestStatusMachine.OnHold, RequestTransition.Assign),

        (RequestStatusMachine.Assigned, RequestTransition.Start),
        (RequestStatusMachine.OnHold, RequestTransition.Start),

        (RequestStatusMachine.InProgress, RequestTransition.Hold),
        (RequestStatusMachine.OnHold, RequestTransition.Resume),

        (RequestStatusMachine.InProgress, RequestTransition.Resolve),
        (RequestStatusMachine.OnHold, RequestTransition.Resolve),

        (RequestStatusMachine.Resolved, RequestTransition.Close),

        (RequestStatusMachine.Open, RequestTransition.Reject),
        (RequestStatusMachine.Assigned, RequestTransition.Reject),

        (RequestStatusMachine.Resolved, RequestTransition.Reopen),
        (RequestStatusMachine.Closed, RequestTransition.Reopen),
        (RequestStatusMachine.Rejected, RequestTransition.Reopen),
    ];

    public static TheoryData<string, RequestTransition> WholeMatrix
    {
        get
        {
            TheoryData<string, RequestTransition> data = new();

            foreach (string status in AllStatuses)
            {
                foreach (RequestTransition transition in Enum.GetValues<RequestTransition>())
                {
                    data.Add(status, transition);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(WholeMatrix))]
    public void CanTransition_MatchesTheDeclaredMatrixExactly(string status, RequestTransition transition)
    {
        // 7 statuses × 8 transitions = 56 assertions, of which 40 are refusals.
        // Written against an independently declared table, so a change to the
        // implementation that widens the workflow fails here rather than
        // agreeing with itself.
        bool expected = Legal.Contains((status, transition));

        RequestStatusMachine.CanTransition(status, transition).ShouldBe(
            expected,
            $"{transition} from {status} should be {(expected ? "legal" : "refused")}");
    }

    [Fact]
    public void Resolve_FromOpen_IsRefused()
    {
        // A ticket nobody ever picked up must not be closable as "resolved", or
        // the queue can be emptied without any work happening.
        RequestStatusMachine.CanTransition(RequestStatusMachine.Open, RequestTransition.Resolve)
            .ShouldBeFalse();
    }

    [Fact]
    public void Close_FromAnythingButResolved_IsRefused()
    {
        foreach (string status in AllStatuses.Where(name => name != RequestStatusMachine.Resolved))
        {
            RequestStatusMachine.CanTransition(status, RequestTransition.Close).ShouldBeFalse();
        }
    }

    [Fact]
    public void Reopen_IsAvailableFromEveryTerminalState()
    {
        // What makes "resolved" safe to use: a resolution the requester
        // disagrees with goes back to the queue rather than needing a duplicate
        // ticket that loses the history.
        RequestStatusMachine.CanTransition(RequestStatusMachine.Resolved, RequestTransition.Reopen).ShouldBeTrue();
        RequestStatusMachine.CanTransition(RequestStatusMachine.Closed, RequestTransition.Reopen).ShouldBeTrue();
        RequestStatusMachine.CanTransition(RequestStatusMachine.Rejected, RequestTransition.Reopen).ShouldBeTrue();
    }

    [Theory]
    [InlineData(RequestTransition.Start, RequestStatusMachine.Assigned, RequestStatusMachine.InProgress)]
    [InlineData(RequestTransition.Hold, RequestStatusMachine.InProgress, RequestStatusMachine.OnHold)]
    [InlineData(RequestTransition.Resolve, RequestStatusMachine.InProgress, RequestStatusMachine.Resolved)]
    [InlineData(RequestTransition.Close, RequestStatusMachine.Resolved, RequestStatusMachine.Closed)]
    [InlineData(RequestTransition.Reopen, RequestStatusMachine.Closed, RequestStatusMachine.Open)]
    public void Target_LandsInTheExpectedStatus(RequestTransition transition, string from, string expected)
    {
        RequestStatusMachine.Target(from, transition).ShouldBe(expected);
    }

    [Fact]
    public void Target_ForAnIllegalTransition_IsNull()
    {
        RequestStatusMachine.Target(RequestStatusMachine.Closed, RequestTransition.Start).ShouldBeNull();
    }

    [Fact]
    public void Target_ForAnUnknownStatus_IsNull()
    {
        // An administrator can add statuses. One the workflow does not know
        // about must not accidentally satisfy a transition.
        RequestStatusMachine.Target("Awaiting Vendor", RequestTransition.Resolve).ShouldBeNull();
    }

    [Fact]
    public void LegalSources_ListsSomethingActionableForTheErrorMessage()
    {
        IReadOnlyCollection<string> sources = RequestStatusMachine.LegalSources(RequestTransition.Close);

        sources.ShouldBe([RequestStatusMachine.Resolved]);
    }
}

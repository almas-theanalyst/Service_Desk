using AMS.Api.Common.Auth;
using AMS.Api.Modules.Identity.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace AMS.Api.Modules.Identity.Features.SignIn;

/// <summary>Credentials posted by the sign-in screen.</summary>
public sealed record SignInRequest(string Username, string Password);

/// <summary>What the web client needs to render the shell after a successful sign-in.</summary>
/// <param name="Token">Bearer token for subsequent calls.</param>
/// <param name="ExpiresOnUtc">When the token stops being accepted.</param>
/// <param name="DisplayName">Shown in the user chip.</param>
/// <param name="Roles">Every role held — the chip shows the first, the rest matter for what renders.</param>
/// <param name="Capabilities">Effective set. The client uses it to hide what the server would refuse anyway.</param>
/// <param name="BranchIds">Branches in scope; empty when <paramref name="HasAllBranches"/> is true.</param>
/// <param name="HasAllBranches">True when scope is every branch, including future ones.</param>
/// <param name="MustChangePassword">Client routes straight to the change-password screen.</param>
/// <param name="MfaRequired">True when a second factor is outstanding — everything else is empty and <paramref name="ChallengeToken"/> is set.</param>
/// <param name="ChallengeToken">Short-lived token exchanged with an authenticator or recovery code at <c>/api/identity/mfa/verify</c>.</param>
/// <param name="UserId">
/// Who the caller is. The token carries it as a claim, but a client that parses
/// its own JWT to find out who it is has started depending on the token's
/// internal shape — and "assign this to me" needs the id.
/// </param>
public sealed record SignInResponse(
    string Token,
    DateTime ExpiresOnUtc,
    int UserId,
    string DisplayName,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Capabilities,
    IReadOnlyCollection<int> BranchIds,
    bool HasAllBranches,
    bool MustChangePassword,
    bool MfaRequired = false,
    string? ChallengeToken = null);

/// <summary>Exchanges a username and password for a bearer token.</summary>
internal static class SignInEndpoint
{
    public static RouteGroupBuilder MapSignIn(this RouteGroupBuilder group)
    {
        group.MapPost("/login", HandleAsync)
             .AllowAnonymous()
             .WithName("SignIn")
             .WithSummary("Exchange credentials for an access token.");

        return group;
    }

    private static async Task<Results<Ok<SignInResponse>, ProblemHttpResult>> HandleAsync(
        [FromBody] SignInRequest request,
        SignInService signIn,
        CancellationToken cancellationToken)
    {
        Data.SignInResult result = await signIn
            .SignInAsync(request.Username, request.Password, cancellationToken)
            .ConfigureAwait(false);

        if (result.MfaRequired)
        {
            // 200, not 401: the credentials were accepted. The client is being
            // asked to continue the flow, not to try again.
            return TypedResults.Ok(new SignInResponse(
                Token: string.Empty,
                ExpiresOnUtc: default,
                UserId: 0,
                DisplayName: string.Empty,
                Roles: [],
                Capabilities: [],
                BranchIds: [],
                HasAllBranches: false,
                MustChangePassword: result.MustChangePassword,
                MfaRequired: true,
                ChallengeToken: result.ChallengeToken));
        }

        if (!result.Succeeded)
        {
            // A locked account is worth saying out loud — the user cannot fix it
            // by trying harder, and the alternative is a support call. Unknown
            // user and wrong password stay indistinguishable.
            string detail = result.Failure switch
            {
                SignInFailure.Locked => "This account is locked. Ask an administrator to unlock it.",
                SignInFailure.Inactive => "This account is no longer active.",
                _ => "Username or password is incorrect.",
            };

            return TypedResults.Problem(detail, statusCode: StatusCodes.Status401Unauthorized);
        }

        AccessToken token = result.Token!;
        AccessTokenSubject subject = result.Subject!;

        return TypedResults.Ok(new SignInResponse(
            token.Token,
            token.ExpiresOnUtc,
            subject.UserId,
            subject.DisplayName,
            subject.Roles,
            subject.Capabilities,
            subject.BranchIds,
            subject.HasAllBranches,
            result.MustChangePassword));
    }
}

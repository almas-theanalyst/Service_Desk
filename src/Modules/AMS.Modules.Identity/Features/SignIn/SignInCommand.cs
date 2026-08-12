using AMS.SharedKernel.Messaging;

namespace AMS.Modules.Identity.Features.SignIn;

/// <summary>
/// Authenticate a username and password. Catalogue: Sign in, Forced password change, Account lockout.
/// </summary>
public sealed record SignInCommand(
    string Username,
    string Password) : ICommand<SignInResponse>;

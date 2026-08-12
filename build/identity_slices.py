"""
Slice specifications for AMS.Modules.Identity.

Every screen and feature the catalogue lists for the Identity module maps to a
slice here. Run:

    python build/identity_slices.py            # all
    python build/identity_slices.py SignIn     # one

Handlers are never generated - they hold the logic and are written by hand.
"""
from slices import main

NS = "AMS.Modules.Identity"
PROJECT = "AMS.Modules.Identity"
MANAGE = "Capabilities.Identity.UserManage"
VIEW = "Capabilities.Identity.UserView"
ROLES = "Capabilities.Identity.RoleManage"

SPECS = [
    # ---------------------------------------------------------------- Sign In
    {
        "name": "SignIn", "kind": "command", "ns": NS, "project": PROJECT,
        "summary": "Authenticate a username and password. Catalogue: Sign in, "
                   "Forced password change, Account lockout.",
        "anonymous": True,
        "verb": "Post", "route": "/sign-in",
        "command": [("string", "Username"), ("string", "Password")],
        "request": [("string", "Username"), ("string", "Password")],
        "response": [("int", "UserId"), ("string", "Username"), ("string", "DisplayName"),
                     ("bool", "MustChangePassword"), ("bool", "MfaRequired"),
                     ("string?", "MfaChallengeToken")],
        "responseSummary": "The outcome of a sign-in attempt. Never says WHY it failed.",
        "responseDocs": {
            "UserId": "The signed-in user.",
            "Username": "As stored.",
            "DisplayName": "For the application header.",
            "MustChangePassword": "True for a new or admin-reset account; the client must "
                                  "route to the password change screen before anything else.",
            "MfaRequired": "True when the user is enrolled. The session is NOT usable until "
                           "VerifyMfaCode succeeds.",
            "MfaChallengeToken": "Short-lived token identifying this half-finished sign-in. "
                                 "Null when MFA is not required.",
        },
        "rules": [
            "RuleFor(x => x.Username).NotEmpty().MaximumLength(100);",
            "RuleFor(x => x.Password).NotEmpty().MaximumLength(256);",
        ],
        "mapArgs": ["request.Username.Trim()", "request.Password"],
        "mapCall": "request",
        "bind": "                SignInRequest request,\n",
        "otherStatuses": ["Status401Unauthorized"],
    },
    {
        "name": "VerifyMfaCode", "kind": "command", "ns": NS, "project": PROJECT,
        "summary": "Complete a sign-in with an authenticator code or a single-use "
                   "recovery code. Catalogue: Multi-factor authentication.",
        "anonymous": True,
        "verb": "Post", "route": "/sign-in/mfa",
        "command": [("string", "MfaChallengeToken"), ("string", "Code")],
        "request": [("string", "MfaChallengeToken"), ("string", "Code")],
        "response": [("int", "UserId"), ("string", "Username"), ("string", "DisplayName"),
                     ("bool", "MustChangePassword"), ("bool", "UsedRecoveryCode"),
                     ("int", "RemainingRecoveryCodes")],
        "responseSummary": "A completed sign-in.",
        "responseDocs": {
            "UserId": "The signed-in user.",
            "Username": "As stored.",
            "DisplayName": "For the application header.",
            "MustChangePassword": "Carried through from the password step.",
            "UsedRecoveryCode": "True when a recovery code was spent rather than an "
                                "authenticator code. The client should say so.",
            "RemainingRecoveryCodes": "How many are left. Prompts regeneration near zero.",
        },
        "rules": [
            "RuleFor(x => x.MfaChallengeToken).NotEmpty().MaximumLength(500);",
            "// Six digits for an authenticator code, longer for a recovery code.",
            "RuleFor(x => x.Code).NotEmpty().MinimumLength(6).MaximumLength(64);",
        ],
        "mapArgs": ["request.MfaChallengeToken", "request.Code.Trim()"],
        "mapCall": "request",
        "bind": "                VerifyMfaCodeRequest request,\n",
        "otherStatuses": ["Status401Unauthorized"],
    },
]

if __name__ == "__main__":
    main(SPECS)

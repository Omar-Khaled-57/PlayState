using PlayState.Core.Models;
using PlayState.Core.Parsing;

namespace PlayState.Core.Examples;

/// <summary>A built-in example machine: display name + DSL source.</summary>
public sealed record FsmExample(string Name, string Source);

/// <summary>
/// Built-in, parser-tested FSM examples (Login, SignUp, AdminSignIn,
/// PasswordReset, TwoFactorSignIn). FSM demos only — not authentication.
/// Seeded once into a workspace; see `WorkspaceState.SeedBuiltInExamplesOnce`.
/// </summary>
public static class FsmExampleLibrary
{
    /// <summary>All examples, in display order.</summary>
    public static IReadOnlyList<FsmExample> All { get; } =
    [
        new("Login", """
            fsm Login {
              [*] --> NotSignedIn

              state NotSignedIn: "No active session"
              state SignInPage: "Enter account credentials"
              state SignUpPage: "Create a new account"
              state AdminSignInPage: "Request administrator access"
              state Authenticating: "Verify submitted credentials"
              state Authenticated: "User session is active"
              state AdminDashboard: "Administrator session is active"
              state AccessDenied: "Account is not an administrator"
              state SignInError: "Credentials were rejected"

              NotSignedIn --> SignInPage : open_sign_in
              NotSignedIn --> SignUpPage : open_sign_up
              NotSignedIn --> AdminSignInPage : open_admin_sign_in
              SignInPage --> Authenticating : submit_credentials
              SignInPage --> SignUpPage : choose_sign_up
              SignInPage --> AdminSignInPage : choose_admin_sign_in
              SignUpPage --> Authenticated : account_created
              SignUpPage --> SignUpPage : validation_failed
              AdminSignInPage --> Authenticating : submit_admin_credentials
              Authenticating --> Authenticated : user_authorized
              Authenticating --> AdminDashboard : admin_authorized
              Authenticating --> SignInError : credentials_invalid
              Authenticating --> AccessDenied : admin_denied
              SignInError --> SignInPage : retry
              AccessDenied --> AdminSignInPage : retry
              Authenticated --> NotSignedIn : sign_out
              AdminDashboard --> NotSignedIn : sign_out
            }
            """),
        new("SignUp", """
            fsm SignUp {
              [*] --> SignUpPage

              state SignUpPage: "Enter account details"
              state Validating: "Check fields and password rules"
              state ValidationError: "Show field validation errors"
              state UsernameUnavailable: "Choose a different username"
              state AccountCreated: "Account is ready to use"
              state SignInPage: "Continue to sign in"

              SignUpPage --> Validating : submit
              SignUpPage --> SignInPage : cancel
              Validating --> AccountCreated : details_valid
              Validating --> ValidationError : invalid_details
              Validating --> UsernameUnavailable : username_taken
              ValidationError --> SignUpPage : edit_details
              UsernameUnavailable --> SignUpPage : choose_another_username
              AccountCreated --> SignInPage : continue_to_sign_in
            }
            """),
        new("AdminSignIn", """
            fsm AdminSignIn {
              [*] --> NotSignedIn

              state NotSignedIn: "No active session"
              state AdminSignInPage: "Enter administrator credentials"
              state VerifyingAccess: "Verify credentials and role"
              state AdminDashboard: "Administrator access granted"
              state AccessDenied: "Account lacks administrator access"
              state SignInError: "Credentials were rejected"

              NotSignedIn --> AdminSignInPage : open_admin_sign_in
              AdminSignInPage --> VerifyingAccess : submit_credentials
              AdminSignInPage --> NotSignedIn : cancel
              VerifyingAccess --> AdminDashboard : admin_authorized
              VerifyingAccess --> AccessDenied : user_not_admin
              VerifyingAccess --> SignInError : credentials_invalid
              AccessDenied --> AdminSignInPage : retry
              AccessDenied --> NotSignedIn : cancel
              SignInError --> AdminSignInPage : retry
              AdminDashboard --> NotSignedIn : sign_out
            }
            """),
        new("PasswordReset", """
            fsm PasswordReset {
              [*] --> ResetRequest

              state ResetRequest: "Enter the account identifier"
              state SendingLink: "Request password reset"
              state CheckInbox: "Wait for a reset link or code"
              state VerifyToken: "Validate the reset token"
              state NewPassword: "Choose a replacement password"
              state ResetComplete: "Password has been changed"
              state ResetError: "Show request or password error"
              state LinkExpired: "Request a fresh reset link"

              ResetRequest --> SendingLink : submit_request
              SendingLink --> CheckInbox : request_accepted
              SendingLink --> ResetError : request_failed
              CheckInbox --> VerifyToken : open_reset_link
              VerifyToken --> NewPassword : token_valid
              VerifyToken --> LinkExpired : token_expired
              NewPassword --> ResetComplete : password_saved
              NewPassword --> ResetError : password_rejected
              ResetError --> ResetRequest : retry
              LinkExpired --> ResetRequest : request_new_link
            }
            """),
        new("TwoFactorSignIn", """
            fsm TwoFactorSignIn {
              [*] --> PasswordAccepted

              state PasswordAccepted: "Primary credentials were accepted"
              state SendingCode: "Send a one-time verification code"
              state WaitingForCode: "Enter the verification code"
              state VerifyingCode: "Check the submitted code"
              state SignedIn: "Second factor was accepted"
              state InvalidCode: "Code is invalid or expired"
              state Locked: "Too many attempts; wait before retrying"

              PasswordAccepted --> SendingCode : request_code
              SendingCode --> WaitingForCode : code_sent
              SendingCode --> InvalidCode : delivery_failed
              WaitingForCode --> VerifyingCode : submit_code
              WaitingForCode --> SendingCode : resend_code
              VerifyingCode --> SignedIn : code_valid
              VerifyingCode --> InvalidCode : code_invalid
              InvalidCode --> WaitingForCode : retry
              InvalidCode --> Locked : attempts_exceeded
              Locked --> WaitingForCode : lockout_elapsed
            }
            """)
    ];

    /// <summary>
    /// Builds an `FsmDocument` from <paramref name="example"/>, verifying it
    /// parses (throws if not) and assigning per-state colors from `StateColorPalette`.
    /// </summary>
    public static FsmDocument CreateMachine(FsmExample example)
    {
        var result = new FsmParser().Parse(example.Source);
        if (!result.Success || result.Definition is null)
        {
            throw new InvalidOperationException(
                $"Built-in FSM example '{example.Name}' is invalid: {string.Join("; ", result.Issues)}");
        }

        var colors = StateColorPalette.Options
            .Select(option => option.Hex)
            .OfType<string>()
            .ToArray();
        if (colors.Length == 0)
        {
            throw new InvalidOperationException("The state color palette has no usable colors.");
        }

        var machine = new FsmDocument { Name = example.Name, Source = example.Source };
        for (var index = 0; index < result.Definition.States.Count; index++)
        {
            machine.StateColors[result.Definition.States[index].Name] = colors[index % colors.Length];
        }

        return machine;
    }
}

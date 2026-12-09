using Microsoft.AspNetCore.Authentication;

namespace CARDIS.Services
{
    /// <summary>
    /// Where sign-in with an external account would be plugged in. Nothing is wired up yet: the
    /// method is called from Program.cs so that adding a provider later is a change in one place
    /// and not a rewrite of the authentication setup.
    ///
    /// A provider would be added here, for example
    ///     builder.AddOpenIdConnect("entra", options &#61;&gt; { ... })
    /// and the account it returns linked to an ApplicationUser through AspNetUserLogins, which
    /// migration 016 already creates. The CARDIS roles and rights stay where they are: an
    /// external account only proves who the person is, it does not decide what they may do.
    /// </summary>
    public static class ExternalSignInExtensions
    {
        public static AuthenticationBuilder AddCardisExternalSignIn(
            this AuthenticationBuilder builder,
            IConfiguration configuration)
        {
            // Intentionally empty - the extension point exists, the providers do not.
            return builder;
        }
    }
}

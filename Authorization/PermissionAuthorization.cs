using CARDIS.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace CARDIS.Authorization
{
    /// <summary>
    /// Guards an action with one permission code, e.g. [HasPermission(Permissions.SalesOrderPost)].
    /// Posting, deleting, receiving and shipping always carry their own code rather than leaning
    /// on the View right of the page they sit on.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HasPermissionAttribute : AuthorizeAttribute
    {
        public const string PolicyPrefix = "perm:";

        public HasPermissionAttribute(string permissionCode)
            : base(PolicyPrefix + permissionCode)
        {
            PermissionCode = permissionCode;
        }

        public string PermissionCode { get; }
    }

    public class PermissionRequirement : IAuthorizationRequirement
    {
        public PermissionRequirement(string permissionCode)
        {
            PermissionCode = permissionCode;
        }

        public string PermissionCode { get; }
    }

    /// <summary>
    /// Checks the requirement against the effective rights of the signed-in user, which
    /// PermissionService keeps cached.
    /// </summary>
    public class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly ICurrentUserService _currentUser;

        public PermissionAuthorizationHandler(ICurrentUserService currentUser)
        {
            _currentUser = currentUser;
        }

        protected override Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            PermissionRequirement requirement)
        {
            if (_currentUser.IsSignedIn && _currentUser.HasPermission(requirement.PermissionCode))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// Turns the policy name [HasPermission] produced ("perm:Sales.Order.Post") into a policy,
    /// so permissions do not have to be registered one by one at startup - the catalogue lives
    /// in the database and grows there.
    /// </summary>
    public class PermissionPolicyProvider : DefaultAuthorizationPolicyProvider
    {
        public PermissionPolicyProvider(IOptions<AuthorizationOptions> options)
            : base(options)
        {
        }

        public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
        {
            if (!policyName.StartsWith(HasPermissionAttribute.PolicyPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return await base.GetPolicyAsync(policyName);
            }

            var permissionCode = policyName[HasPermissionAttribute.PolicyPrefix.Length..];

            return new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new PermissionRequirement(permissionCode))
                .Build();
        }
    }
}

using CARDIS.Models;
using CARDIS.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CARDIS.Authorization
{
    /// <summary>
    /// The right for a document page whose kind is only known from the request: the document
    /// controllers serve quotes, orders, invoices and credit memos from the same actions, told
    /// apart by documentType. The attribute builds the code - Sales.Order.Post and the like -
    /// from the module, the document type in the request and the action given here.
    ///
    /// Without the right the user lands on the same "Nemáte oprávnění" page as anywhere else.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
    public class HasDocumentPermissionAttribute : Attribute, IFilterFactory
    {
        public HasDocumentPermissionAttribute(string module, string action)
        {
            Module = module;
            Action = action;
        }

        /// <summary>Sales, Purchase or Service.</summary>
        public string Module { get; }

        /// <summary>View, Edit, Post or Delete.</summary>
        public string Action { get; }

        public bool IsReusable => false;

        public IFilterMetadata CreateInstance(IServiceProvider serviceProvider) =>
            new DocumentPermissionFilter(
                serviceProvider.GetRequiredService<ICurrentUserService>(), Module, Action);

        private sealed class DocumentPermissionFilter : IAuthorizationFilter
        {
            private readonly ICurrentUserService _currentUser;
            private readonly string _module;
            private readonly string _action;

            public DocumentPermissionFilter(ICurrentUserService currentUser, string module, string action)
            {
                _currentUser = currentUser;
                _module = module;
                _action = action;
            }

            public void OnAuthorization(AuthorizationFilterContext context)
            {
                var documentType = ReadDocumentType(context.HttpContext);
                var permission = Permissions.Document(_module, documentType, _action);

                if (!_currentUser.IsSignedIn || !_currentUser.HasPermission(permission))
                {
                    context.Result = new ForbidResult();
                }
            }

            /// <summary>
            /// The document type travels as a route value, a query string or a posted field,
            /// depending on the page; without one the document is an order, which is what
            /// Permissions.Document falls back to as well.
            /// </summary>
            private static string? ReadDocumentType(HttpContext context)
            {
                if (context.Request.RouteValues.TryGetValue("documentType", out var fromRoute)
                    && fromRoute is string routeValue && !string.IsNullOrWhiteSpace(routeValue))
                {
                    return routeValue;
                }

                var fromQuery = context.Request.Query["documentType"].ToString();

                if (!string.IsNullOrWhiteSpace(fromQuery))
                {
                    return fromQuery;
                }

                if (context.Request.HasFormContentType)
                {
                    var fromForm = context.Request.Form["Document_Type"].ToString();

                    if (string.IsNullOrWhiteSpace(fromForm))
                    {
                        fromForm = context.Request.Form["documentType"].ToString();
                    }

                    if (!string.IsNullOrWhiteSpace(fromForm))
                    {
                        return fromForm;
                    }
                }

                return null;
            }
        }
    }
}

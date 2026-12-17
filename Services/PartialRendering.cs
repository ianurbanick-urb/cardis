using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CARDIS.Services
{
    /// <summary>
    /// Rendering one partial to a string, so an action can answer a fetch with the piece of
    /// the page that changed instead of asking the browser to reload all of it.
    ///
    /// The services come out of the request rather than the constructor: this is used by one
    /// kind of action on a handful of controllers, and threading a renderer through every
    /// constructor that might one day want it is more plumbing than the job is worth.
    /// </summary>
    public static class PartialRendering
    {
        /// <summary>
        /// The partial's own markup, with <paramref name="model"/> as its model and the
        /// controller's ViewData and TempData behind it, exactly as a normal render would
        /// have them. <paramref name="viewName"/> is resolved the same way
        /// <c>&lt;partial name="…"&gt;</c> resolves it.
        /// </summary>
        public static async Task<string> RenderPartialToStringAsync(
            this Controller controller, string viewName, object model)
        {
            var services = controller.HttpContext.RequestServices;
            var engine = services.GetRequiredService<ICompositeViewEngine>();

            var found = engine.FindView(controller.ControllerContext, viewName, isMainPage: false);

            if (!found.Success || found.View == null)
            {
                throw new InvalidOperationException(
                    $"Partial '{viewName}' nebyl nalezen (hledáno v: "
                    + string.Join(", ", found.SearchedLocations ?? Array.Empty<string>()) + ").");
            }

            await using var writer = new StringWriter();

            var viewData = new ViewDataDictionary(controller.ViewData) { Model = model };

            var viewContext = new ViewContext(
                controller.ControllerContext,
                found.View,
                viewData,
                controller.TempData,
                writer,
                new HtmlHelperOptions());

            await found.View.RenderAsync(viewContext);

            return writer.ToString();
        }

        /// <summary>
        /// Whether the browser asked with fetch. The same header document-autosave.js and
        /// document-card.js send, and the one thing that decides whether an action answers
        /// with JSON or with the redirect it has always answered with - so a form posted
        /// without JavaScript behaves exactly as before.
        /// </summary>
        public static bool IsFetchRequest(this Controller controller) =>
            controller.Request.Headers["X-Requested-With"] == "fetch";
    }
}

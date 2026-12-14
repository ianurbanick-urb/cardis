using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace CARDIS.TagHelpers
{
    /// <summary>
    /// Marks the form that holds a document card's header, and names the action that takes
    /// one changed field:
    /// <c>&lt;form asp-action="Card" document-header="SaveHeader" editable="true"&gt;</c>.
    ///
    /// Every editable card says this one way, because the header and the lines are separate
    /// forms on the same page: the lines' own form carries nothing of the header, so unless
    /// the header saves itself, pressing Add Line throws away whatever was typed above it and
    /// the card comes back from the database as it was. The attributes rendered here are what
    /// wwwroot/js/document-autosave.js looks for:
    ///
    /// - <c>data-document-header</c> says which form is the header, so the script knows which
    ///   one saves itself and which forms (the lines, the actions) must wait for it;
    /// - <c>data-autosave-url</c> is where a change is sent. Empty on a document that can no
    ///   longer be edited, and then nothing starts.
    ///
    /// The form itself still posts to its action (<c>asp-action</c>) without JavaScript, so a
    /// card whose script did not run keeps working.
    /// </summary>
    [HtmlTargetElement("form", Attributes = DocumentHeaderAttributeName)]
    public class DocumentHeaderFormTagHelper : TagHelper
    {
        private const string DocumentHeaderAttributeName = "document-header";

        private readonly IUrlHelperFactory _urlHelperFactory;

        public DocumentHeaderFormTagHelper(IUrlHelperFactory urlHelperFactory)
        {
            _urlHelperFactory = urlHelperFactory;
        }

        [HtmlAttributeNotBound]
        [ViewContext]
        public ViewContext ViewContext { get; set; } = null!;

        /// <summary>
        /// The action that takes one changed field and answers with JSON - every card's is
        /// called SaveHeader. The controller comes from the page being rendered unless
        /// save-controller says otherwise.
        /// </summary>
        [HtmlAttributeName(DocumentHeaderAttributeName)]
        public string SaveAction { get; set; } = "SaveHeader";

        [HtmlAttributeName("save-controller")]
        public string? SaveController { get; set; }

        /// <summary>
        /// Whether the header may still be changed. A document that cannot be edited gets no
        /// autosave URL - the script then does not start, and the card is read-only.
        /// </summary>
        [HtmlAttributeName("editable")]
        public bool Editable { get; set; } = true;

        /// <summary>
        /// Runs after the built-in form tag helper, so asp-controller/asp-action have already
        /// become the form's action and the antiforgery token is in place.
        /// </summary>
        public override int Order => 100;

        public override void Process(TagHelperContext context, TagHelperOutput output)
        {
            output.Attributes.RemoveAll(DocumentHeaderAttributeName);
            output.Attributes.RemoveAll("save-controller");
            output.Attributes.RemoveAll("editable");

            output.Attributes.SetAttribute("data-document-header", "");

            var controller = SaveController
                ?? ViewContext.RouteData.Values["controller"]?.ToString();

            var url = Editable && controller != null
                ? _urlHelperFactory.GetUrlHelper(ViewContext)
                    .Action(new UrlActionContext { Action = SaveAction, Controller = controller })
                : null;

            // Rendered even when empty - that is what "not editable" looks like to the
            // script, and it keeps the attribute's absence from meaning "card not converted".
            output.Attributes.SetAttribute("data-autosave-url", url ?? string.Empty);
        }
    }
}

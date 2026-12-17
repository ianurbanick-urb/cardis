using Microsoft.AspNetCore.Razor.TagHelpers;

namespace CARDIS.TagHelpers
{
    /// <summary>
    /// One white card of a document page - the chrome every panel repeats, so a card writes
    /// only what goes inside it:
    ///
    /// <code>
    /// &lt;document-panel title="Hlavička" collapsible="true" storage-key="sales-order-header"&gt;
    ///     &lt;div data-panel-summary&gt;…one line, shown while collapsed…&lt;/div&gt;
    ///     &lt;div data-panel-content&gt;…the fields…&lt;/div&gt;
    /// &lt;/document-panel&gt;
    /// </code>
    ///
    /// A tag helper rather than a partial because the body is markup, and a partial cannot
    /// take markup as a parameter - it would have to take a view model describing every
    /// field, which is exactly the generality that makes a shared piece unusable.
    ///
    /// Collapsing is the browser's business (wwwroot/js/document-card.js reads
    /// <c>data-panel-key</c> and remembers the state under it). The panel renders expanded,
    /// so a page without JavaScript shows everything rather than nothing.
    /// </summary>
    [HtmlTargetElement("document-panel")]
    public class DocumentPanelTagHelper : TagHelper
    {
        [HtmlAttributeName("title")]
        public string Title { get; set; } = "";

        /// <summary>Draws the Sbalit/Rozbalit button and the collapsed summary row.</summary>
        [HtmlAttributeName("collapsible")]
        public bool Collapsible { get; set; }

        /// <summary>
        /// Under what name the collapsed state is remembered. Required for a collapsible
        /// panel; without it the state would be shared by every panel on every page.
        /// </summary>
        [HtmlAttributeName("storage-key")]
        public string? StorageKey { get; set; }

        /// <summary>
        /// Keeps the panel under the top bar while the page scrolls. Used by the header, so
        /// the customer and the totals stay readable while rows are being added below.
        /// </summary>
        [HtmlAttributeName("sticky")]
        public bool Sticky { get; set; }

        /// <summary>
        /// Whether the panel starts collapsed the first time it is seen. It is still
        /// rendered open and closed by the script, so a page without JavaScript shows every
        /// field rather than hiding some behind a button that would not work.
        /// </summary>
        [HtmlAttributeName("collapsed")]
        public bool Collapsed { get; set; }

        /// <summary>
        /// Marks the panel that takes whatever height is left over, and scrolls inside
        /// itself rather than lengthening the page. One panel per card - the lines - and
        /// only in a framed card (see cardis-framed in document-card.css); elsewhere it
        /// changes nothing.
        /// </summary>
        [HtmlAttributeName("grow")]
        public bool Grow { get; set; }

        [HtmlAttributeName("test-id")]
        public string? TestId { get; set; }

        public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
        {
            var body = await output.GetChildContentAsync();

            output.TagName = "section";
            output.TagMode = TagMode.StartTagAndEndTag;

            var classes = "cardis-panel";

            if (Sticky)
            {
                classes += " cardis-panel-sticky";
            }

            if (Grow)
            {
                classes += " cardis-panel-grow";
            }

            output.Attributes.SetAttribute("class", classes);

            if (Collapsible && !string.IsNullOrWhiteSpace(StorageKey))
            {
                output.Attributes.SetAttribute("data-panel-key", StorageKey);

                if (Collapsed)
                {
                    output.Attributes.SetAttribute("data-panel-default-collapsed", "1");
                }
            }

            if (!string.IsNullOrWhiteSpace(TestId))
            {
                output.Attributes.SetAttribute("data-test", TestId);
            }

            output.Content.AppendHtml("<header class=\"cardis-panel-head\">");
            output.Content.AppendHtml("<h2 class=\"cardis-panel-title\">");
            output.Content.Append(Title);
            output.Content.AppendHtml("</h2>");

            if (Collapsible)
            {
                // aria-expanded says what the button reports, and the script keeps it in
                // step; the text changes with it, because an icon alone does not say which
                // way pressing it goes.
                output.Content.AppendHtml(
                    "<button type=\"button\" class=\"cardis-panel-toggle\" data-panel-toggle"
                    + " aria-expanded=\"true\" data-test=\"panel-toggle\">"
                    + "<i class=\"bi bi-chevron-up\" aria-hidden=\"true\"></i>"
                    + "<span data-panel-toggle-text>Sbalit</span></button>");
            }

            output.Content.AppendHtml("</header>");
            output.Content.AppendHtml("<div class=\"cardis-panel-body\">");
            output.Content.AppendHtml(body);
            output.Content.AppendHtml("</div>");
        }
    }
}

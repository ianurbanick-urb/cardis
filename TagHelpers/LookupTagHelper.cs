using CARDIS.Models;
using CARDIS.Services;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using System.Globalization;
using System.Text.Encodings.Web;

namespace CARDIS.TagHelpers
{
    /// <summary>
    /// One element for every field filled from a lookup table:
    /// <c>&lt;lookup asp-for="Buy_from_Vendor_No" entity="Vendor" /&gt;</c>.
    ///
    /// It renders either a type-ahead with a search window behind it, or - for tables short
    /// enough to show whole - a plain select. Which one is the lookup's own business, set
    /// once in <see cref="LookupService"/>, so a table that outgrows a dropdown changes in
    /// one place and every page that uses it follows.
    ///
    /// Attributes it does not recognise are passed through to the input, so placeholder,
    /// style, hidden, disabled and data-* keep working as on a plain input.
    /// </summary>
    [HtmlTargetElement("lookup", Attributes = EntityAttributeName)]
    public class LookupTagHelper : TagHelper
    {
        private const string EntityAttributeName = "entity";
        private const string ForAttributeName = "asp-for";

        private readonly LookupService _lookups;
        private readonly IHtmlGenerator _generator;

        public LookupTagHelper(LookupService lookups, IHtmlGenerator generator)
        {
            _lookups = lookups;
            _generator = generator;
        }

        [HtmlAttributeNotBound]
        [ViewContext]
        public ViewContext ViewContext { get; set; } = null!;

        /// <summary>The lookup's key, as registered in <see cref="LookupService"/>.</summary>
        [HtmlAttributeName(EntityAttributeName)]
        public string Entity { get; set; } = "";

        [HtmlAttributeName(ForAttributeName)]
        public ModelExpression? For { get; set; }

        /// <summary>Field name, for a field that is not bound to the model.</summary>
        [HtmlAttributeName("name")]
        public string? Name { get; set; }

        [HtmlAttributeName("value")]
        public string? Value { get; set; }

        /// <summary>A fixed narrowing of the lookup, e.g. one make's models.</summary>
        [HtmlAttributeName("filter")]
        public string? Filter { get; set; }

        /// <summary>
        /// CSS selector of the field this lookup's filter comes from, read when the user
        /// opens it - the make field, for a model lookup.
        /// </summary>
        [HtmlAttributeName("filter-from")]
        public string? FilterFrom { get; set; }

        /// <summary>CSS selector of an input to write the picked row's description into.</summary>
        [HtmlAttributeName("description-target")]
        public string? DescriptionTarget { get; set; }

        /// <summary>
        /// Drops the description box. For lookups inside a table row, where there is no
        /// width for it and the row below already shows what was picked.
        /// </summary>
        [HtmlAttributeName("compact")]
        public bool Compact { get; set; }

        /// <summary>Extra classes for the input itself (form-control-sm in tables).</summary>
        [HtmlAttributeName("input-class")]
        public string? InputClass { get; set; }

        public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
        {
            var definition = LookupService.Find(Entity)
                ?? throw new InvalidOperationException(
                    $"<lookup entity=\"{Entity}\"> - takový číselník není registrován v LookupService.");

            var name = For != null
                ? ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name)
                : Name;

            if (string.IsNullOrEmpty(name))
            {
                throw new InvalidOperationException("<lookup> potřebuje asp-for nebo name.");
            }

            var value = For != null ? For.Model?.ToString() : Value;

            output.TagName = "div";
            output.TagMode = TagMode.StartTagAndEndTag;
            output.Attributes.SetAttribute("class", "lookup");

            // Everything the element did not claim belongs on the input, not on the wrapper.
            var passThrough = output.Attributes
                .Where(a => !a.Name.Equals("class", StringComparison.OrdinalIgnoreCase))
                .ToList();

            foreach (var attribute in passThrough)
            {
                output.Attributes.Remove(attribute);
            }

            if (definition.Mode == LookupMode.Select)
            {
                output.Content.SetHtmlContent(await RenderSelectAsync(definition, name, value, passThrough));
                return;
            }

            output.Content.SetHtmlContent(await RenderLookupAsync(definition, name, value, passThrough));
        }

        private async Task<string> RenderLookupAsync(
            LookupDefinition definition, string name, string? value, List<TagHelperAttribute> passThrough)
        {
            var id = TagBuilder.CreateSanitizedId(name, "_");
            var listId = id + "__list";
            var encode = (string? text) => HtmlEncoder.Default.Encode(text ?? "");

            var input = BuildInput(name, value, id);
            input.AddCssClass("form-control lookup-input");

            if (!string.IsNullOrWhiteSpace(InputClass))
            {
                input.AddCssClass(InputClass);
            }

            input.MergeAttribute("autocomplete", "off", replaceExisting: true);
            input.MergeAttribute("role", "combobox", replaceExisting: true);
            input.MergeAttribute("aria-autocomplete", "list", replaceExisting: true);
            input.MergeAttribute("aria-expanded", "false", replaceExisting: true);
            input.MergeAttribute("aria-controls", listId, replaceExisting: true);
            input.MergeAttribute("aria-haspopup", "listbox", replaceExisting: true);

            ApplyPassThrough(input, passThrough);

            // The field arrives holding a code; the description beside it has to come from
            // the same place the suggestions do, or the two could disagree.
            var description = await _lookups.DescribeAsync(definition.Key, value, Filter);

            var html = new System.Text.StringBuilder();

            html.Append($"<div class=\"input-group lookup-group\" data-lookup data-lookup-entity=\"{encode(definition.Key)}\"");
            html.Append($" data-lookup-title=\"{encode(definition.Title)}\"");
            html.Append($" data-lookup-min=\"{definition.MinChars}\"");

            if (!string.IsNullOrWhiteSpace(Filter))
            {
                html.Append($" data-lookup-filter=\"{encode(Filter)}\"");
            }

            if (!string.IsNullOrWhiteSpace(FilterFrom))
            {
                html.Append($" data-lookup-filter-from=\"{encode(FilterFrom)}\"");
            }

            if (!string.IsNullOrWhiteSpace(DescriptionTarget))
            {
                html.Append($" data-lookup-description-target=\"{encode(DescriptionTarget)}\"");
            }

            html.Append('>');

            // The code decides how wide its own box is. A lookup sized by a stylesheet fits
            // whatever was typical when the stylesheet was written, and clips the first
            // customer whose number is longer - so the control carries the measurement and
            // the stylesheet only says how narrow it may get.
            input.MergeAttribute(
                "size",
                Math.Max(8, (value?.Length ?? 0) + 1).ToString(CultureInfo.InvariantCulture),
                replaceExisting: false);

            html.Append(Render(input));

            if (!Compact)
            {
                html.Append($"<span class=\"input-group-text lookup-description\" data-lookup-description>{encode(description)}</span>");
            }

            // The suggestion list goes before the button, not after it. It is positioned
            // absolutely, so where it sits in the markup changes nothing on screen - but
            // Bootstrap rounds an input group by asking who is :last-child, and with the
            // list standing after it the search button counted as a middle piece and came
            // out square on both sides.
            html.Append($"<ul class=\"lookup-suggestions\" id=\"{listId}\" role=\"listbox\" hidden></ul>");

            html.Append($"<button class=\"btn btn-outline-secondary lookup-open\" type=\"button\" tabindex=\"-1\"");
            html.Append($" aria-label=\"Najít - {encode(definition.Title)}\"><i class=\"bi bi-search\" aria-hidden=\"true\"></i></button>");
            html.Append("</div>");

            return html.ToString();
        }

        private async Task<string> RenderSelectAsync(
            LookupDefinition definition, string name, string? value, List<TagHelperAttribute> passThrough)
        {
            var rows = await _lookups.AllAsync(definition, Filter);
            var id = TagBuilder.CreateSanitizedId(name, "_");
            var encode = (string? text) => HtmlEncoder.Default.Encode(text ?? "");

            var select = new TagBuilder("select");
            select.AddCssClass("form-select");

            if (!string.IsNullOrWhiteSpace(InputClass))
            {
                select.AddCssClass(InputClass);
            }

            select.MergeAttribute("name", name);
            select.MergeAttribute("id", id);
            select.MergeAttribute("data-lookup-select", definition.Key);

            ApplyPassThrough(select, passThrough);

            var options = new System.Text.StringBuilder();
            options.Append("<option value=\"\"></option>");

            // A value the list no longer offers is kept rather than quietly dropped -
            // saving the form must not change data the user never touched.
            if (!string.IsNullOrWhiteSpace(value)
                && !rows.Any(r => string.Equals(r.Code, value, StringComparison.OrdinalIgnoreCase)))
            {
                options.Append($"<option value=\"{encode(value)}\" selected>{encode(value)} - mimo nabídku</option>");
            }

            foreach (var row in rows)
            {
                var selected = string.Equals(row.Code, value, StringComparison.OrdinalIgnoreCase) ? " selected" : "";
                var label = string.IsNullOrWhiteSpace(row.Description)
                    ? row.Code
                    : $"{row.Code} - {row.Description}";

                options.Append($"<option value=\"{encode(row.Code)}\"{selected}>{encode(label)}</option>");
            }

            select.InnerHtml.AppendHtml(options.ToString());

            return Render(select);
        }

        private TagBuilder BuildInput(string name, string? value, string id)
        {
            if (For != null)
            {
                // Through the generator, so the field keeps the unobtrusive validation
                // attributes its model annotations give it.
                var generated = _generator.GenerateTextBox(
                    ViewContext, For.ModelExplorer, For.Name, value, format: null, htmlAttributes: null);

                generated.MergeAttribute("id", id, replaceExisting: true);

                return generated;
            }

            var input = new TagBuilder("input");
            input.TagRenderMode = TagRenderMode.SelfClosing;
            input.MergeAttribute("type", "text");
            input.MergeAttribute("name", name);
            input.MergeAttribute("id", id);
            input.MergeAttribute("value", value ?? "");

            return input;
        }

        private static void ApplyPassThrough(TagBuilder builder, List<TagHelperAttribute> attributes)
        {
            foreach (var attribute in attributes)
            {
                var text = attribute.Value?.ToString() ?? "";

                if (attribute.Name.Equals("class", StringComparison.OrdinalIgnoreCase))
                {
                    builder.AddCssClass(text);
                    continue;
                }

                builder.MergeAttribute(attribute.Name, text, replaceExisting: true);
            }
        }

        private static string Render(TagBuilder builder)
        {
            using var writer = new StringWriter();
            builder.WriteTo(writer, HtmlEncoder.Default);
            return writer.ToString();
        }
    }
}

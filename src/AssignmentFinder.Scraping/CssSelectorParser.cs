using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AssignmentFinder.Domain;

namespace AssignmentFinder.Scraping;

/// <summary>
/// Shared CSS-selector-based extraction logic (see <see cref="CssSelectorConfig"/>), used by any
/// connector that turns a listing page's markup into <see cref="ScrapedAssignment"/> rows -
/// currently <see cref="Connectors.GenericSelectorConnector"/> (anonymous HTTP fetch) and
/// <see cref="Connectors.EAvropConnector"/> (Playwright fetch, with optional login).
/// </summary>
public static class CssSelectorParser
{
    public static IReadOnlyList<ScrapedAssignment> Parse(Broker broker, IDocument document, CssSelectorConfig config)
    {
        var results = new List<ScrapedAssignment>();

        foreach (var item in document.QuerySelectorAll(config.ItemSelector))
        {
            var linkElement = item.QuerySelector(config.LinkSelector);
            var href = linkElement?.GetAttribute("href");
            if (string.IsNullOrWhiteSpace(href))
            {
                continue;
            }

            var url = MakeAbsolute(href, broker);
            var title = NormalizeWhitespace(item.QuerySelector(config.TitleSelector)?.TextContent);
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            results.Add(new ScrapedAssignment(
                ExternalId: url,
                Title: title,
                Url: url,
                Description: GetOptionalText(item, config.DescriptionSelector),
                Area: GetOptionalText(item, config.AreaSelector),
                Skills: GetOptionalText(item, config.SkillsSelector)));
        }

        return results;
    }

    public static string? GetOptionalText(IElement item, string? selector) =>
        string.IsNullOrWhiteSpace(selector) ? null : NormalizeWhitespace(item.QuerySelector(selector)?.TextContent);

    public static string? NormalizeWhitespace(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : Regex.Replace(text.Trim(), @"\s+", " ");

    public static string MakeAbsolute(string href, Broker broker)
    {
        // A root-relative path like "/en/Login?x=1" parses as a valid absolute file:// URI on
        // Linux, so TryCreate alone isn't enough - only trust it for actual http(s) URLs.
        if (Uri.TryCreate(href, UriKind.Absolute, out var absolute) &&
            (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
        {
            return absolute.ToString();
        }

        var baseUri = new Uri(broker.AssignmentPortalUrl ?? broker.WebsiteUrl);
        return new Uri(baseUri, href).ToString();
    }
}

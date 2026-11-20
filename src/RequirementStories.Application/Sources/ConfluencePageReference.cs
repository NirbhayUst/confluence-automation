namespace RequirementStories.Application.Sources;

// FR-SRC-10: a page given by its full URL, in the form https://<configured host>/wiki/spaces/<KEY>/pages/<digits>[/slug].
// Bare page ids and short links are rejected: the space cannot be checked before the page is read (FR-SRC-07).
public sealed record ConfluencePageReference(string SpaceKey, string PageId)
{
    public static bool TryParse(string url, string configuredHost, out ConfluencePageReference? reference)
    {
        reference = null;
        if (string.IsNullOrWhiteSpace(configuredHost)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, configuredHost, StringComparison.OrdinalIgnoreCase))
            return false;

        // Segments: wiki / spaces / KEY / pages / digits [/ slug...]
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 5
            || segments[0] != "wiki"
            || segments[1] != "spaces"
            || segments[3] != "pages")
            return false;

        var spaceKey = Uri.UnescapeDataString(segments[2]);
        var pageId = segments[4];
        if (spaceKey.Length == 0 || pageId.Length == 0 || !pageId.All(char.IsAsciiDigit))
            return false;

        reference = new ConfluencePageReference(spaceKey, pageId);
        return true;
    }
}

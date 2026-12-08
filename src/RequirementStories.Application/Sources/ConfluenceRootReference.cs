namespace RequirementStories.Application.Sources;

// The project's root folder, given by its full URL:
//   https://<configured host>/wiki/spaces/<KEY>/folder/<digits>[/slug]
// A page URL (/pages/<digits>) is accepted too, so a page can act as the root.
// Bare ids are rejected: the space cannot be checked before the folder is read.
public sealed record ConfluenceRootReference(string SpaceKey, string RootId)
{
    public static bool TryParse(string url, string configuredHost, out ConfluenceRootReference? reference)
    {
        reference = null;
        if (string.IsNullOrWhiteSpace(configuredHost)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, configuredHost, StringComparison.OrdinalIgnoreCase))
            return false;

        // Segments: wiki / spaces / KEY / folder|pages / digits [/ slug...]
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 5 || segments[0] != "wiki" || segments[1] != "spaces")
            return false;
        if (segments[3] is not ("folder" or "pages"))
            return false;

        var spaceKey = Uri.UnescapeDataString(segments[2]);
        var rootId = segments[4];
        if (spaceKey.Length == 0 || rootId.Length == 0 || !rootId.All(char.IsAsciiDigit))
            return false;

        reference = new ConfluenceRootReference(spaceKey, rootId);
        return true;
    }
}

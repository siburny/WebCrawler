namespace WebCrawler.ViewModels;

/// <summary>What the Link Information window shows about one address.</summary>
public sealed class InfoViewModel
{
    public InfoViewModel(URL url)
    {
        Link = url.Url;
        LinkedFrom = string.Join(Environment.NewLine, url.GetLinksFrom());
        LinksTo = string.Join(Environment.NewLine, url.GetLinksTo());
        // The path ends with the link itself, which is already shown in the Link box.
        FirstFoundPath = string.Join(" -> ", url.GetDiscoveryPath().SkipLast(1));
    }

    /// <summary>The pages the crawler went through to first reach this link, not including the link itself,
    /// e.g. "https://a.com/ -> https://a.com/b". Empty for a starting address.</summary>
    public string FirstFoundPath { get; }

    public string Link { get; }
    public string LinkedFrom { get; }
    public string LinksTo { get; }
}

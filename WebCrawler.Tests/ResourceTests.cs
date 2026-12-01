using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace WebCrawler.Tests;

[Collection("Settings")]
public class ResourceTests : IClassFixture<TestServer>, IDisposable
{
    private readonly TestServer server;

    // These tests change the global settings; leave them as they were found.
    public void Dispose()
    {
        Settings.Instance = Settings.CreateDefaults();
    }

    public ResourceTests(TestServer server)
    {
        this.server = server;
    }

    private async Task<Crawl> Scan(bool checkResources, int? depth = null)
    {
        Settings.Instance = Settings.CreateDefaults();
        if (depth.HasValue)
            Settings.Instance.MaxDepth = depth.Value;
        Settings.Instance.CheckResources = checkResources;
        Settings.Instance.RequestDelayMs = 0;
        Crawl crawl = new Crawl(server.BaseUrl + "resources");
        Assert.True(await crawl.WaitUntilDoneAsync());
        return crawl;
    }

    [Fact]
    public void ResourcesAreNotCheckedByDefault()
    {
        Assert.False(Settings.CreateDefaults().CheckResources);
    }

    [Fact]
    public async Task OnlyLinksAreFollowedWhenTheOptionIsOff()
    {
        using Crawl crawl = await Scan(false);

        Assert.Equal(new[] { server.BaseUrl + "ok2", server.BaseUrl + "resources" }, crawl.Urls.Snapshot().Select(u => u.Url).OrderBy(x => x).ToArray());
    }

    [Fact]
    public async Task ResourcesOfPagesAtTheDepthLimitAreStillChecked()
    {
        using Crawl crawl = await Scan(true, depth: 0);
        string b = server.BaseUrl;

        // The start page is at the limit: its links (/ok2) are not followed, its resources are.
        Assert.Null(crawl.Find(b + "ok2"));
        Assert.NotNull(crawl.Find(b + "style.css"));
        Assert.NotNull(crawl.Find(b + "image.png"));
        Assert.NotNull(crawl.Find(b + "app.js"));
    }

    [Fact]
    public async Task NothingBeyondTheStartPageAtDepthZeroWithoutTheOption()
    {
        using Crawl crawl = await Scan(false, depth: 0);

        Assert.Equal(1, crawl.Urls.Count());
    }

    [Fact]
    public async Task ResourcesAreCheckedWhenTheOptionIsOn()
    {
        using Crawl crawl = await Scan(true);
        string b = server.BaseUrl;

        string[] urls = crawl.Urls.Snapshot().Select(u => u.Url).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { b + "app.js", b + "image.png", b + "ok2", b + "poster.png", b + "resources", b + "style.css", b + "video.mp4" }
            .OrderBy(x => x).ToArray(), urls);

        Assert.Equal(URLStatus.Done, crawl.Find(b + "style.css").Status);
        // The server has no such files: a missing resource is an error like a broken link.
        Assert.Equal(URLStatus.Error, crawl.Find(b + "app.js").Status);
        Assert.Equal(URLStatus.Error, crawl.Find(b + "video.mp4").Status);
        // A srcset only lists the same picture in other sizes, so it is not followed.
        Assert.Null(crawl.Find(b + "image2.png?w=1,h=2"));
        // A canonical link is not a resource, and a data: image is no address at all.
        Assert.Null(crawl.Find(b + "ok"));
    }
}

using Xunit;

namespace WebCrawler.Tests;

public class DiscoveryPathTests
{
    [Fact]
    public void StartingAddressHasOnlyItselfInThePath()
    {
        URLCollection urls = new();
        URL start = urls.Add("http://site/")!;
        Assert.Equal(new[] { "http://site/" }, start.GetDiscoveryPath());
    }

    [Fact]
    public void UrlWithoutOwnerHasOnlyItselfInThePath()
    {
        URL url = new("http://site/a", 1);
        url.AddLinkFrom("http://site/");
        Assert.Equal(new[] { "http://site/a" }, url.GetDiscoveryPath());
    }

    [Fact]
    public void PathListsEveryPageFromTheStartDownToTheUrl()
    {
        URLCollection urls = new();
        urls.Add("http://site/");
        urls.Add("http://site/2nd", 1, "http://site/");
        URL third = urls.Add("http://site/2nd/3rd", 2, "http://site/2nd")!;

        Assert.Equal(new[] { "http://site/", "http://site/2nd", "http://site/2nd/3rd" }, third.GetDiscoveryPath());
    }

    [Fact]
    public void PathFollowsTheFirstPageThatLinkedToTheUrl()
    {
        URLCollection urls = new();
        urls.Add("http://site/");
        urls.Add("http://site/a", 1, "http://site/");
        urls.Add("http://site/b", 1, "http://site/");
        urls.Add("http://site/target", 2, "http://site/a");
        URL target = urls.Add("http://site/target", 3, "http://site/b")!; // found again later, from another page

        Assert.Equal(new[] { "http://site/", "http://site/a", "http://site/target" }, target.GetDiscoveryPath());
    }

    [Fact]
    public void PathStopsWhenTheReferrerIsNotInTheCollection()
    {
        URLCollection urls = new();
        URL url = urls.Add("http://site/a", 1, "http://elsewhere/")!;

        Assert.Equal(new[] { "http://elsewhere/", "http://site/a" }, url.GetDiscoveryPath());
    }

    [Fact]
    public void ReferrerCyclesDoNotLoopForever()
    {
        URLCollection urls = new();
        URL a = urls.Add("http://site/a", 0, "http://site/b")!;
        URL b = urls.Add("http://site/b", 0, "http://site/a")!;

        Assert.Equal(new[] { "http://site/b", "http://site/a" }, a.GetDiscoveryPath());
        Assert.Equal(new[] { "http://site/a", "http://site/b" }, b.GetDiscoveryPath());
    }
}

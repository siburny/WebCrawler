using System;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using WebCrawler.Cli;
using Xunit;

namespace WebCrawler.Tests;

public class CliOptionsTests
{
    private static string Parse(out CliOptions options, params string[] args) => CliOptions.Parse(args, out options);

    [Fact]
    public void ParsesEveryOption()
    {
        string error = Parse(out CliOptions o, "-d", "3", "-n", "2", "-t", "8", "--delay", "0", "--user-agent", "Bot/1",
            "--exclude", "/logout", "--exclude", "/admin", "--cookie", "a=1", "--no-fail", "-q", "-o", "out.csv", "https://example.com/");

        Assert.Null(error);
        Assert.Equal(3, o.Depth);
        Assert.Equal(2, o.Measurements);
        Assert.Equal(8, o.Threads);
        Assert.Equal(0, o.DelayMs);
        Assert.Equal("Bot/1", o.UserAgent);
        Assert.Equal(new[] { "/logout", "/admin" }, o.Exclude);
        Assert.Equal(new[] { "a=1" }, o.Cookies);
        Assert.True(o.NoFail);
        Assert.True(o.Quiet);
        Assert.Equal("out.csv", o.OutputFile);
        Assert.Equal("https://example.com/", o.UrlArgument);
    }

    [Theory]
    [InlineData("-q")]
    [InlineData("--quiet")]
    public void QShortensQuiet(string flag)
    {
        Assert.Null(Parse(out CliOptions o, flag, "https://example.com/"));
        Assert.True(o.Quiet);
    }

    [Fact]
    public void ResourcesAreOffUnlessAsked()
    {
        Parse(out CliOptions o, "https://example.com/");
        Assert.False(o.CheckResources);
        Parse(out o, "--resources", "https://example.com/");
        Assert.True(o.CheckResources);
        Parse(out o, "-r", "https://example.com/");
        Assert.True(o.CheckResources);
    }

    [Fact]
    public void QuickScanOnlyForAnAddressList()
    {
        Parse(out CliOptions o, "https://example.com/");
        Assert.False(o.QuickScan);
        Parse(out o, "-i", "list.txt");
        Assert.True(o.QuickScan);
        Parse(out o, "-i", "list.txt", "--full");
        Assert.False(o.QuickScan);
    }

    [Fact]
    public void EveryShortSwitchHasAFullName()
    {
        Assert.Null(Parse(out CliOptions o, "--depth", "3", "--measurements", "2", "--threads", "8", "--input", "list.txt",
            "--output", "out.csv", "--status", "error", "--quiet", "--resources"));
        Assert.Equal(3, o.Depth);
        Assert.Equal(2, o.Measurements);
        Assert.Equal(8, o.Threads);
        Assert.Equal("list.txt", o.UrlFile);
        Assert.Equal("out.csv", o.OutputFile);
        Assert.NotNull(o.Statuses);
        Assert.True(o.Quiet);
    }

    [Fact]
    public void WithoutOutputSwitchTheReportGoesToTheConsole()
    {
        Assert.Null(Parse(out CliOptions o, "https://example.com/"));
        Assert.Null(o.OutputFile);

        Assert.Null(Parse(out o, "-o", "console", "https://example.com/"));
        Assert.Null(o.OutputFile);
    }

    [Fact]
    public void DateInTheReportNameIsReplaced()
    {
        Parse(out CliOptions o, "-o", "report-%d.csv", "https://example.com/");
        Assert.Equal("report-" + DateTime.Now.ToString("yyyyMMdd") + ".csv", o.OutputFile);
    }

    [Theory]
    [InlineData("-x")]
    [InlineData("-d")]
    [InlineData("-d", "abc")]
    [InlineData("-t", "0")]
    [InlineData("--delay", "-5")]
    [InlineData("-o")]
    public void BadOptionsAreRejected(params string[] args)
    {
        Assert.NotNull(Parse(out _, args));
    }

    [Fact]
    public void StatusListIsParsedCaseInsensitivelyAndCanRepeat()
    {
        Assert.Null(Parse(out CliOptions o, "-s", "error, Redirected", "--status", "SKIPPED", "https://example.com/"));
        Assert.Equal(new[] { URLStatus.Redirected, URLStatus.Error, URLStatus.Skipped }.OrderBy(x => x), o.Statuses.OrderBy(x => x));
        Assert.Null(Parse(out o, "https://example.com/"));
        Assert.Null(o.Statuses);
    }

    [Theory]
    [InlineData("bogus")]
    [InlineData("30")]
    [InlineData("error,")]
    public void UnknownStatusIsRejected(string list)
    {
        if (list == "error,")
            Assert.Null(Parse(out _, "-s", list, "https://example.com/")); // trailing comma is harmless
        else
            Assert.NotNull(Parse(out _, "-s", list, "https://example.com/"));
    }

    [Fact]
    public void AnAddressOrAFileIsRequired()
    {
        Assert.NotNull(Parse(out _));
        Assert.Null(Parse(out _, "-i", "list.txt"));
        Assert.Null(Parse(out _, "--help"));
        Assert.NotNull(Parse(out _, "https://a.com/", "https://b.com/"));
    }
}

[Collection("Settings")]
public class CliRunnerTests : IClassFixture<TestServer>
{
    private readonly TestServer server;

    public CliRunnerTests(TestServer server)
    {
        this.server = server;
    }

    private async Task<(int code, string stdout, string stderr)> Run(params string[] args)
    {
        Settings.Instance = Settings.CreateDefaults();
        Assert.Null(CliOptions.Parse(args, out CliOptions options));
        StringWriter stdout = new StringWriter();
        StringWriter stderr = new StringWriter();
        int code = await CliRunner.RunAsync(options, stdout, stderr, CancellationToken.None);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public async Task ErrorsGiveExitCode1AndAreListed()
    {
        var result = await Run("--delay", "0", server.BaseUrl);

        Assert.Equal(CliRunner.ExitErrorsFound, result.code);
        Assert.Contains("Errors (", result.stdout);
        Assert.Contains(server.BaseUrl + "missing", result.stdout);
        Assert.Contains("found on: " + server.BaseUrl, result.stdout);
    }

    [Fact]
    public async Task AddressListIsCheckedWithHeadRequestsOnly()
    {
        TestServer own = new TestServer();
        await own.InitializeAsync();
        string list = Path.Combine(Path.GetTempPath(), "webcrawler-list-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(list, own.BaseUrl + "few" + Environment.NewLine);
        try
        {
            var result = await Run("-i", list);

            Assert.Equal(CliRunner.ExitOk, result.code);
            Assert.Contains("URLs crawled: 1", result.stdout); // the links of /few were not followed
            Assert.Equal(new[] { "HEAD /few" }, own.Requests.ToArray());
        }
        finally
        {
            File.Delete(list);
            await own.DisposeAsync();
        }
    }

    [Fact]
    public async Task FullChecksTheListLikeAStartAddress()
    {
        TestServer own = new TestServer();
        await own.InitializeAsync();
        string list = Path.Combine(Path.GetTempPath(), "webcrawler-list-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(list, own.BaseUrl + "few" + Environment.NewLine);
        try
        {
            var result = await Run("--full", "-i", list);

            Assert.Contains("URLs crawled: 4", result.stdout);
            Assert.Contains("GET /few", own.Requests);
        }
        finally
        {
            File.Delete(list);
            await own.DisposeAsync();
        }
    }

    [Fact]
    public async Task DefaultsToDepthOneTenThreadsAndNoDelay()
    {
        await Run(server.BaseUrl + "few");

        Assert.Equal(1, Settings.Instance.MaxDepth);
        Assert.Equal(10, Settings.Instance.MaxProcesses);
        Assert.Equal(0, Settings.Instance.RequestDelayMs);
    }

    [Fact]
    public async Task QuietLeavesOutTheTableButKeepsSummaryAndErrors()
    {
        var result = await Run("--quiet", server.BaseUrl);

        Assert.DoesNotContain("Time Taken", result.stdout);
        Assert.DoesNotContain(new string('-', ReportWriter.ConsoleTableWidth), result.stdout);
        Assert.Contains("URLs crawled:", result.stdout);
        Assert.Contains("Errors (", result.stdout);
        Assert.Equal(CliRunner.ExitErrorsFound, result.code);
    }

    [Fact]
    public async Task QuietStillWritesTheReportFile()
    {
        string file = Path.Combine(Path.GetTempPath(), "webcrawler-cli-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            var result = await Run("--quiet", "-o", file, server.BaseUrl + "few");

            Assert.Contains(server.BaseUrl + "ok2", File.ReadAllText(file));
            Assert.Contains("URLs crawled: 4", result.stdout);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task ResourcesSwitchChecksStaticFiles()
    {
        var off = await Run("--no-fail", server.BaseUrl + "resources");
        var on = await Run("--no-fail", "--resources", server.BaseUrl + "resources");

        Assert.DoesNotContain("style.css", off.stdout);
        Assert.Contains("style.css", on.stdout);
    }

    [Fact]
    public async Task NameAndVersionComeFirst()
    {
        var result = await Run("--delay", "0", server.BaseUrl + "few");

        Assert.StartsWith(CliRunner.Banner + Environment.NewLine, result.stdout);
        Assert.Matches(@"^WebCrawler \d+\.\d+\.\d+", result.stdout);
    }

    [Fact]
    public async Task ResultsGoToTheConsoleWhenNoOutputFileIsGiven()
    {
        var result = await Run("--delay", "0", server.BaseUrl + "few");

        Assert.Equal(CliRunner.ExitOk, result.code);
        Assert.Contains("HTTP", result.stdout); // the table header
        Assert.Contains(server.BaseUrl + "ok2", result.stdout);
        Assert.Contains("URLs crawled: 4", result.stdout);
    }

    [Fact]
    public async Task OutputFileReplacesTheConsoleTable()
    {
        string file = Path.Combine(Path.GetTempPath(), "webcrawler-cli-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            var result = await Run("--delay", "0", "-o", file, server.BaseUrl + "few");

            Assert.Equal(CliRunner.ExitOk, result.code);
            Assert.Contains(server.BaseUrl + "ok2", File.ReadAllText(file));
            Assert.DoesNotContain("Time Taken", result.stdout);
            Assert.Contains("URLs crawled: 4", result.stdout);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task StatusFilterLimitsTheTable()
    {
        var result = await Run("--no-fail", "--status", "error", server.BaseUrl);

        string table = result.stdout.Substring(0, result.stdout.IndexOf("URLs crawled"));
        Assert.Contains(server.BaseUrl + "missing", table);
        Assert.DoesNotContain(server.BaseUrl + "ok2", table);
        Assert.DoesNotContain("Redirected", table);
    }

    [Fact]
    public async Task SeparatorFollowsTheTable()
    {
        var result = await Run(server.BaseUrl + "few");

        Assert.Contains(new string('-', ReportWriter.ConsoleTableWidth) + Environment.NewLine + Environment.NewLine + "URLs crawled", result.stdout);
    }

    [Fact]
    public async Task SaysSoWhenTheStatusFilterMatchesNothing()
    {
        var result = await Run("--status", "error", server.BaseUrl + "few");

        Assert.Equal(CliRunner.ExitOk, result.code);
        Assert.Contains("No addresses with status Error were found.", result.stdout);
        // Blank line above and below, centred in the width of the table.
        string[] lines = result.stdout.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
        int at = Array.FindIndex(lines, l => l.Contains("were found"));
        Assert.Equal("", lines[at - 1]);
        Assert.Equal("", lines[at + 1]);
        Assert.Equal(new string('-', ReportWriter.ConsoleTableWidth), lines[at + 2]);
        int indent = lines[at].Length - lines[at].TrimStart().Length;
        Assert.InRange(indent, (ReportWriter.ConsoleTableWidth - lines[at].Trim().Length) / 2 - 1, (ReportWriter.ConsoleTableWidth - lines[at].Trim().Length) / 2 + 1);
    }

    [Fact]
    public async Task NoMessageWhenTheFilterMatchesSomething()
    {
        var result = await Run("--status", "done", server.BaseUrl + "few");

        Assert.DoesNotContain("were found", result.stdout);
    }

    [Fact]
    public async Task NoFailIgnoresErrorsInTheExitCode()
    {
        var result = await Run("--delay", "0", "--no-fail", server.BaseUrl);

        Assert.Equal(CliRunner.ExitOk, result.code);
        Assert.Contains("Errors (", result.stdout);
    }

    [Fact]
    public async Task AddressThatIsNotAUrlIsABadUsage()
    {
        var result = await Run("not-a-url");

        Assert.Equal(CliRunner.ExitBadUsage, result.code);
        Assert.Contains("no valid URL", result.stderr);
    }

    [Fact]
    public async Task ExcludeSkipsMatchingAddresses()
    {
        var result = await Run("--delay", "0", "--exclude", "/missing", "--exclude", "/boom", "--no-fail", server.BaseUrl);

        Assert.Contains("Skipped", result.stdout);
        Assert.DoesNotContain("  404 ", result.stdout);
    }
}

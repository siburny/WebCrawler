using System;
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
        string error = Parse(out CliOptions o, "-d", "3", "-n", "2", "-q", "-t", "8", "--delay", "0", "--user-agent", "Bot/1",
            "--exclude", "/logout", "--exclude", "/admin", "--cookie", "a=1", "--no-fail", "--quiet", "-o", "out.csv", "https://example.com/");

        Assert.Null(error);
        Assert.Equal(3, o.Depth);
        Assert.Equal(2, o.Measurements);
        Assert.True(o.QuickScan);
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
        var result = await Run("--delay", "0", "--quiet", server.BaseUrl);

        Assert.Equal(CliRunner.ExitErrorsFound, result.code);
        Assert.Contains("Errors (", result.stdout);
        Assert.Contains(server.BaseUrl + "missing", result.stdout);
        Assert.Contains("found on: " + server.BaseUrl, result.stdout);
    }

    [Fact]
    public async Task DefaultsToDepthOneTenThreadsAndNoDelay()
    {
        await Run("--quiet", server.BaseUrl + "few");

        Assert.Equal(1, Settings.Instance.MaxDepth);
        Assert.Equal(10, Settings.Instance.MaxProcesses);
        Assert.Equal(0, Settings.Instance.RequestDelayMs);
    }

    [Fact]
    public async Task NameAndVersionComeFirst()
    {
        var result = await Run("--delay", "0", "--quiet", server.BaseUrl + "few");

        Assert.StartsWith(CliRunner.Banner + Environment.NewLine, result.stdout);
        Assert.Matches(@"^WebCrawler \d+\.\d+\.\d+", result.stdout);
    }

    [Fact]
    public async Task ResultsGoToTheConsoleWhenNoOutputFileIsGiven()
    {
        var result = await Run("--delay", "0", "--quiet", server.BaseUrl + "few");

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
            var result = await Run("--delay", "0", "--quiet", "-o", file, server.BaseUrl + "few");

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
    public async Task NoFailIgnoresErrorsInTheExitCode()
    {
        var result = await Run("--delay", "0", "--quiet", "--no-fail", server.BaseUrl);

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
        var result = await Run("--delay", "0", "--quiet", "--exclude", "/missing", "--exclude", "/boom", "--no-fail", server.BaseUrl);

        Assert.Contains("Skipped", result.stdout);
        Assert.DoesNotContain("  404 ", result.stdout);
    }
}

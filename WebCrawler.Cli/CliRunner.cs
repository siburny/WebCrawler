using System.Diagnostics;

namespace WebCrawler.Cli;

/// <summary>Runs one scan from the command line. Kept apart from Main so tests can run it with their own writers.</summary>
public static class CliRunner
{
    public const int ExitOk = 0;
    public const int ExitErrorsFound = 1;
    public const int ExitBadUsage = 2;
    public const int ExitInterrupted = 130;

    /// <summary>The name and version of the program, the first thing a run prints.</summary>
    public static string Banner { get; } = "WebCrawler " + (typeof(CliRunner).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    private static readonly TimeSpan ProgressInterval = TimeSpan.FromSeconds(5);

    /// <summary>Scans, prints the results to <paramref name="stdout"/> (progress goes to <paramref name="stderr"/>) and returns the exit code.</summary>
    public static async Task<int> RunAsync(CliOptions options, TextWriter stdout, TextWriter stderr, CancellationToken cancel)
    {
        stdout.WriteLine(Banner);
        stdout.WriteLine();

        string? settingsError = Apply(options);
        if (settingsError != null)
        {
            stderr.WriteLine(settingsError);
            return ExitBadUsage;
        }

        URLCollection collection = new();
        if (options.UrlArgument != "")
            collection.Add(options.UrlArgument);
        if (options.UrlFile != null)
        {
            try
            {
                foreach (string line in File.ReadAllLines(options.UrlFile))
                    collection.Add(line.Trim());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                stderr.WriteLine("Cannot read the file '" + options.UrlFile + "': " + e.Message);
                return ExitBadUsage;
            }
        }

        Uri? startingUri = collection.GetStartingUri();
        if (startingUri == null)
        {
            stderr.WriteLine("There is no valid URL to crawl. Please use absolute URLs starting with http:// or https://");
            return ExitBadUsage;
        }

        Stopwatch watch = Stopwatch.StartNew();
        bool interrupted = false;
        using (Crawler crawler = new(collection, new CrawlOptions(startingUri)))
        {
            crawler.Start();

            TimeSpan nextProgress = ProgressInterval;
            while (!collection.IsAllDone())
            {
                try
                {
                    await Task.Delay(100, cancel);
                }
                catch (OperationCanceledException)
                {
                    interrupted = true;
                    break;
                }

                if (!options.Quiet && watch.Elapsed >= nextProgress)
                {
                    nextProgress = watch.Elapsed + ProgressInterval;
                    URLCounts counts = collection.GetCounts();
                    stderr.WriteLine($"[{watch.Elapsed:hh\\:mm\\:ss}] URLs: {counts.Total} | Processed: {counts.Processed} | Errors: {counts.Errors}");
                }
            }
        }
        watch.Stop();

        URL[] urls = collection.Snapshot();

        URL[] listed = options.Statuses == null ? urls : urls.Where(u => options.Statuses.Contains(u.Status)).ToArray();

        if (options.OutputFile == null && !options.Quiet)
        {
            ReportWriter.WriteConsole(listed, stdout);
            if (listed.Length == 0 && options.Statuses != null)
            {
                // In the middle of the table's width, with a blank line above and below.
                string message = NoMatchMessage(options);
                stdout.WriteLine();
                stdout.WriteLine(new string(' ', Math.Max(0, (ReportWriter.ConsoleTableWidth - message.Length) / 2)) + message);
                stdout.WriteLine();
            }
            stdout.WriteLine(new string('-', ReportWriter.ConsoleTableWidth));
            stdout.WriteLine();
        }
        else if (options.OutputFile != null)
        {
            try
            {
                ReportWriter.WriteFile(listed, options.OutputFile);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                stderr.WriteLine("Cannot write the report '" + options.OutputFile + "': " + e.Message);
                return ExitBadUsage;
            }
        }

        if (options.OutputFile != null && listed.Length == 0 && options.Statuses != null)
        {
            stdout.WriteLine(NoMatchMessage(options));
            stdout.WriteLine();
        }

        stdout.WriteLine(ReportWriter.Summary(urls, watch.Elapsed));
        if (interrupted)
            stdout.WriteLine("The scan was interrupted before it finished.");

        URL[] errors = urls.Where(u => u.Status == URLStatus.Error).ToArray();
        if (errors.Length > 0)
        {
            stdout.WriteLine();
            stdout.WriteLine("Errors (" + errors.Length + "):");
            foreach (URL url in errors)
            {
                string code = url.StatusCode.HasValue ? url.StatusCode.Value.ToString() : "-";
                string reason = url.Notes.Split('\n')[0].Trim();
                stdout.WriteLine($"  {code} {url.Url}");
                if (reason != "")
                    stdout.WriteLine("      " + reason);
                string[] from = url.GetLinksFrom();
                if (from.Length > 0)
                    stdout.WriteLine("      found on: " + from[0]);
            }
        }

        if (interrupted)
            return ExitInterrupted;
        return errors.Length > 0 && !options.NoFail ? ExitErrorsFound : ExitOk;
    }

    private static string NoMatchMessage(CliOptions options)
    {
        return "No addresses with status " + string.Join(", ", options.Statuses!.OrderBy(x => x)) + " were found.";
    }

    // The command line decides everything for this run; the program's settings file is not read, so a scan in CI
    // behaves the same on every machine.
    private static string? Apply(CliOptions options)
    {
        Settings settings = Settings.Instance;
        settings.MaxDepth = options.Depth ?? CliOptions.DefaultDepth;
        settings.QuickScan = options.QuickScan;
        settings.CheckResources = options.CheckResources;
        if (options.Measurements.HasValue)
            settings.MaxMeasurements = options.Measurements.Value;
        // A pipeline wants speed by default: no delay and more connections than the window program.
        settings.MaxProcesses = options.Threads ?? CliOptions.DefaultThreads;
        settings.RequestDelayMs = options.DelayMs ?? CliOptions.DefaultDelayMs;
        if (options.UserAgent != null)
            settings.UserAgent = options.UserAgent;
        settings.ExcludeRules = options.Exclude.ToList();

        string cookies = string.Join(Environment.NewLine, options.Cookies);
        CookieList.Parse(cookies, out string? cookieError);
        if (cookieError != null)
            return "Invalid --cookie (use NAME=VALUE): " + cookieError;
        settings.Cookies = cookies;
        return null;
    }
}

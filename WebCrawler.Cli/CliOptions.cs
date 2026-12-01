using System.Globalization;

namespace WebCrawler.Cli;

/// <summary>What the command line asked for. <see cref="Parse"/> never throws: a bad command line comes back as an error text.</summary>
public sealed class CliOptions
{
    public const string Usage = """
        Usage: webcrawler [options] [url]

        Checks every link of a web site and reports the status of each address.
        Without -o the results are printed to the console. The exit code is 0 when no
        address ended in an error, 1 when there were errors, 2 for a bad command line.

        Options:
          url                   Address to start from; it defines which addresses count as part of the site.
          -i <file>             Read addresses from a text file, one per line.
          -d <n>                Maximum depth of link following (default 1).
          -n <n>                Measurements per address (default 1).
          -t, --threads <n>     Number of simultaneous requests (default 10).
          --delay <ms>          Least time between two requests to the same site (default 0 = none).
          --user-agent <text>   User-Agent header to send.
          --exclude <text>      Skip addresses containing this text (can be repeated).
          --cookie <NAME=VALUE> Cookie to send with every request (can be repeated).
          -o <file>             Save the report to a file instead of printing it: CSV for .csv, tab-separated
                                otherwise. %d in the name becomes today's date (yyyyMMdd). "-o console" prints it.
          -s, --status <list>   Only list addresses with these statuses (comma separated, can be repeated):
                                Done, Redirected, Warning, Error, External, Skipped. Applies to the table or the
                                report file; the summary and the error list always cover the whole scan.
          --no-fail             Exit with 0 even when there are errors.
          -q, --quiet           No progress lines on the error output.
          -h, --help            Show this text.
          --version             Show the version.
        """;

    public const int DefaultDepth = 1;
    public const int DefaultThreads = 10;
    public const int DefaultDelayMs = 0;

    public string UrlArgument { get; private set; } = "";
    public string? UrlFile { get; private set; }
    public int? Depth { get; private set; }
    public int? Measurements { get; private set; }
    public int? Threads { get; private set; }
    public int? DelayMs { get; private set; }
    public string? UserAgent { get; private set; }
    public List<string> Exclude { get; } = new();
    public List<string> Cookies { get; } = new();

    /// <summary>The report file, or null to print the report to the console.</summary>
    public string? OutputFile { get; private set; }

    /// <summary>Only addresses with one of these statuses are listed; null = all.</summary>
    public HashSet<URLStatus>? Statuses { get; private set; }

    public bool NoFail { get; private set; }
    public bool Quiet { get; private set; }
    public bool ShowHelp { get; private set; }
    public bool ShowVersion { get; private set; }

    /// <summary>Returns null on success, otherwise the message to show.</summary>
    public static string? Parse(string[] args, out CliOptions options)
    {
        options = new CliOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            string? Value()
            {
                i++;
                return i < args.Length ? args[i] : null;
            }

            switch (arg)
            {
                case "-h":
                case "--help":
                    options.ShowHelp = true;
                    break;
                case "--version":
                    options.ShowVersion = true;
                    break;
                case "--no-fail":
                    options.NoFail = true;
                    break;
                case "-q":
                case "--quiet":
                    options.Quiet = true;
                    break;
                case "-i":
                    options.UrlFile = Value() ?? "";
                    if (options.UrlFile == "")
                        return "No file specified for option '-i'.";
                    break;
                case "-o":
                    options.OutputFile = Value();
                    if (string.IsNullOrEmpty(options.OutputFile))
                        return "No file specified for option '-o'.";
                    if (options.OutputFile == "console")
                        options.OutputFile = null;
                    else
                        options.OutputFile = options.OutputFile.Replace("%d", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
                    break;
                case "-s":
                case "--status":
                    string? statusList = Value();
                    if (string.IsNullOrWhiteSpace(statusList))
                        return "No statuses specified for option '" + arg + "'.";
                    options.Statuses ??= new HashSet<URLStatus>();
                    foreach (string name in statusList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        if (!Enum.TryParse(name, true, out URLStatus status) || !Enum.IsDefined(status) || name.All(char.IsDigit))
                            return "Unknown status '" + name + "'. Use: " + string.Join(", ", Enum.GetNames<URLStatus>()) + ".";
                        options.Statuses.Add(status);
                    }
                    break;
                case "-d":
                    if (!TryInt(Value(), 0, 100, out int depth))
                        return "Option '-d' needs a number from 0 to 100.";
                    options.Depth = depth;
                    break;
                case "-n":
                    if (!TryInt(Value(), 1, 100, out int measurements))
                        return "Option '-n' needs a number from 1 to 100.";
                    options.Measurements = measurements;
                    break;
                case "-t":
                case "--threads":
                    if (!TryInt(Value(), 1, 200, out int threads))
                        return "Option '" + arg + "' needs a number from 1 to 200.";
                    options.Threads = threads;
                    break;
                case "--delay":
                    if (!TryInt(Value(), 0, 600000, out int delay))
                        return "Option '--delay' needs a number of milliseconds from 0 to 600000.";
                    options.DelayMs = delay;
                    break;
                case "--user-agent":
                    options.UserAgent = Value();
                    if (string.IsNullOrWhiteSpace(options.UserAgent))
                        return "No text specified for option '--user-agent'.";
                    break;
                case "--exclude":
                    string? exclude = Value();
                    if (string.IsNullOrEmpty(exclude))
                        return "No text specified for option '--exclude'.";
                    options.Exclude.Add(exclude);
                    break;
                case "--cookie":
                    string? cookie = Value();
                    if (string.IsNullOrEmpty(cookie))
                        return "No cookie specified for option '--cookie'.";
                    options.Cookies.Add(cookie);
                    break;
                default:
                    if (arg.StartsWith('-') && arg.Length > 1)
                        return "Unknown option: " + arg;
                    if (options.UrlArgument != "")
                        return "Only one starting address can be given; use -i for a list. Unexpected: " + arg;
                    options.UrlArgument = arg;
                    break;
            }
        }

        if (options.ShowHelp || options.ShowVersion)
            return null;
        if (options.UrlArgument == "" && options.UrlFile == null)
            return "Give an address to start from, or a file of addresses with -i.";
        return null;
    }

    private static bool TryInt(string? text, int min, int max, out int value)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;
    }
}

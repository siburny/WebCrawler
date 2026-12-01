using System.Reflection;
using System.Runtime.InteropServices;

namespace WebCrawler.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        string? error = CliOptions.Parse(args, out CliOptions options);
        if (error != null)
        {
            Console.Error.WriteLine(error);
            Console.Error.WriteLine();
            Console.Error.WriteLine(CliOptions.Usage);
            return CliRunner.ExitBadUsage;
        }
        if (options.ShowHelp)
        {
            Console.WriteLine(CliOptions.Usage);
            return CliRunner.ExitOk;
        }
        if (options.ShowVersion)
        {
            Console.WriteLine(Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0");
            return CliRunner.ExitOk;
        }

        // Ctrl+C and the termination signal of a CI job end the scan early but still print what was found.
        using CancellationTokenSource cancel = new();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancel.Cancel();
        };
        using PosixSignalRegistration sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
        {
            context.Cancel = true;
            cancel.Cancel();
        });

        return await CliRunner.RunAsync(options, Console.Out, Console.Error, cancel.Token);
    }
}

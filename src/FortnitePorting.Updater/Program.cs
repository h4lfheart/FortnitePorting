using System.CommandLine;
using Serilog;
using FortnitePorting.Updater.Models;

namespace FortnitePorting.Updater;

internal static class Program
{
    public static int Main(string[] args)
    {
        var logPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FortnitePorting",
            "Updates",
            "updater.log");
        
        Log.Logger = new LoggerConfiguration()
            .WriteTo.File(logPath)
            .CreateLogger();

        try
        {
            var pidOption = new Option<int>("--pid") { Required = true };
            var sourceOption = new Option<string>("--source") { Required = true };
            var targetOption = new Option<string>("--target") { Required = true };
            var elevatedOption = new Option<bool>("--elevated");

            var root = new RootCommand
            {
                pidOption,
                sourceOption,
                targetOption,
                elevatedOption
            };

            root.SetAction(parseResult => ExecutableSwap.Execute(new SwapRequest(
                parseResult.GetValue(pidOption),
                parseResult.GetValue(sourceOption)!,
                parseResult.GetValue(targetOption)!,
                parseResult.GetValue(elevatedOption))
                )
            );

            return root.Parse(args).Invoke();
        }
        catch (Exception exception)
        {
            Log.Fatal(exception, "Updater failed");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }
}

using System;
using System.Text;
using MacLike.Core.Infrastructure.Composition;

namespace MacLike.Core.Cli;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
        }
        catch
        {
            // 某些重定向场景设置编码会失败，忽略即可。
        }

        CliOptions options;
        try
        {
            options = CliOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }

        if (options.Help || args.Length == 0 || options.Command.Length == 0)
        {
            Commands.PrintHelp();
            return 0;
        }

        try
        {
            var core = CoreContainer.CreateDefault(options.PackageRoot, options.DataRoot, options.LicenseBaseUrl);
            return Commands.Run(core, options);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("MacLike Core 启动失败：" + ex.Message);
            Console.Error.WriteLine(ex);
            return 3;
        }
    }
}

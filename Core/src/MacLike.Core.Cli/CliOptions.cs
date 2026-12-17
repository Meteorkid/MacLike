using System;
using System.Collections.Generic;

namespace MacLike.Core.Cli;

internal sealed class CliOptions
{
    public string Command { get; private set; } = string.Empty;

    public List<string> Arguments { get; } = new();

    public bool Json { get; private set; }

    public bool Yes { get; private set; }

    public bool DryRun { get; private set; }

    public bool Latest { get; private set; }

    public bool Zip { get; private set; }

    public bool Help { get; private set; }

    public bool RequireSignature { get; private set; }

    public string? Out { get; private set; }

    public string? SnapshotFile { get; private set; }

    public string? PackageRoot { get; private set; }

    public string? IconPack { get; private set; }

    public string? KeyPath { get; private set; }

    public string? PublicKeyPath { get; private set; }

    public string? KeyId { get; private set; }

    public string? Fingerprint { get; private set; }

    public string? DataRoot { get; private set; }

    public string? LicenseBaseUrl { get; private set; }

    public static CliOptions Parse(string[] args)
    {
        var options = new CliOptions();

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--json":
                    options.Json = true;
                    break;
                case "--yes":
                case "-y":
                    options.Yes = true;
                    break;
                case "--dry-run":
                    options.DryRun = true;
                    break;
                case "--latest":
                    options.Latest = true;
                    break;
                case "--zip":
                    options.Zip = true;
                    break;
                case "-h":
                case "--help":
                    options.Help = true;
                    break;
                case "--require-signature":
                    options.RequireSignature = true;
                    break;
                case "--out":
                    options.Out = Next(args, ref i, arg);
                    break;
                case "--snapshot":
                    options.SnapshotFile = Next(args, ref i, arg);
                    break;
                case "--package-root":
                    options.PackageRoot = Next(args, ref i, arg);
                    break;
                case "--icon-pack":
                    options.IconPack = Next(args, ref i, arg);
                    break;
                case "--key":
                    options.KeyPath = Next(args, ref i, arg);
                    break;
                case "--pubkey":
                    options.PublicKeyPath = Next(args, ref i, arg);
                    break;
                case "--key-id":
                    options.KeyId = Next(args, ref i, arg);
                    break;
                case "--fingerprint":
                    options.Fingerprint = Next(args, ref i, arg);
                    break;
                case "--data-root":
                    options.DataRoot = Next(args, ref i, arg);
                    break;
                case "--license-base-url":
                    options.LicenseBaseUrl = Next(args, ref i, arg);
                    break;
                default:
                    if (arg.StartsWith("--license-base-url=", StringComparison.Ordinal))
                    {
                        options.LicenseBaseUrl = arg["--license-base-url=".Length..];
                        break;
                    }

                    if (arg.StartsWith('-'))
                    {
                        throw new ArgumentException($"未知参数：{arg}");
                    }

                    if (options.Command.Length == 0)
                    {
                        options.Command = arg.ToLowerInvariant();
                    }
                    else
                    {
                        options.Arguments.Add(arg);
                    }

                    break;
            }
        }

        return options;
    }

    private static string Next(string[] args, ref int i, string flag)
    {
        if (i + 1 >= args.Length)
        {
            throw new ArgumentException($"{flag} 缺少值");
        }

        return args[++i];
    }
}

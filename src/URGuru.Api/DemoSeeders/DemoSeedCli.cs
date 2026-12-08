using Microsoft.Extensions.DependencyInjection;

namespace URGuru.Api.DemoSeeders;

public static class DemoSeedCli
{
    private static readonly string[] Commands =
    [
        "seed-demo",
        "seed-teacher",
        "seed-student",
        "seed-xact",
        "seed-payments",
        "seed-demo-status",
        "reset-demo"
    ];

    public static bool IsDemoSeedCommand(string[] args) =>
        args.Length > 0 && Commands.Contains(args[0], StringComparer.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(
        IServiceProvider services,
        string[] args,
        TextWriter? stdoutOverride = null,
        TextWriter? stderrOverride = null,
        CancellationToken ct = default)
    {
        var stdout = stdoutOverride ?? Console.Out;
        var stderr = stderrOverride ?? Console.Error;

        if (args.Length == 0)
        {
            return 1;
        }

        var cmd = args[0].ToLowerInvariant();
        if (args.Any(a => a is "--help" or "-h"))
        {
            await PrintUsageAsync(stdout);
            return 0;
        }

        await using var scope = services.CreateAsyncScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DemoDataSeeder>();

        var resetPw = args.Any(a => a.Equals("--reset-password", StringComparison.OrdinalIgnoreCase) ||
                                    a.Equals("--reset-passwords", StringComparison.OrdinalIgnoreCase));

        switch (cmd)
        {
            case "seed-demo":
            {
                var res = await seeder.SeedAllAsync(resetPasswords: resetPw, ct: ct);
                await WriteDemoResultAsync(res, stdout, stderr);
                return res.ExitCode;
            }

            case "seed-xact":
            {
                var res = await seeder.SeedXactOnlyAsync(resetPasswords: resetPw, ct: ct);
                await WriteDemoResultAsync(res, stdout, stderr);
                return res.ExitCode;
            }

            case "seed-payments":
            {
                var res = await seeder.SeedPaymentsOnlyAsync(resetPasswords: resetPw, ct: ct);
                await WriteDemoResultAsync(res, stdout, stderr);
                return res.ExitCode;
            }

            case "seed-teacher":
            {
                var email = GetOption(args, "--email");
                var name = GetOption(args, "--name");
                var res = await seeder.SeedSingleTeacherCommandAsync(email, name, null, resetPw, ct);
                await (res.ExitCode == 0 ? stdout : stderr).WriteLineAsync(res.Message);
                return res.ExitCode;
            }

            case "seed-student":
            {
                var email = GetOption(args, "--email");
                var name = GetOption(args, "--name");
                var batchIdRaw = GetOption(args, "--batch-id");
                Guid? batchId = null;
                if (!string.IsNullOrWhiteSpace(batchIdRaw))
                {
                    if (!Guid.TryParse(batchIdRaw, out var parsed))
                    {
                        await stderr.WriteLineAsync($"Invalid --batch-id '{batchIdRaw}'. Expected a GUID.");
                        return 1;
                    }
                    batchId = parsed;
                }

                var res = await seeder.SeedSingleStudentCommandAsync(email, name, null, batchId, resetPw, ct);
                await (res.ExitCode == 0 ? stdout : stderr).WriteLineAsync(res.Message);
                return res.ExitCode;
            }

            case "seed-demo-status":
            {
                var report = await seeder.GetStatusAsync(ct);
                if (report.ExitCode != 0)
                {
                    await stderr.WriteLineAsync(report.Message);
                    return report.ExitCode;
                }

                await stdout.WriteLineAsync($"Database: {report.DatabaseName}");
                await stdout.WriteLineAsync($"DemoManifestPresent: {report.HasManifest}");
                if (report.LastSeededAtUtc.HasValue)
                {
                    await stdout.WriteLineAsync($"LastSeededAtUtc: {report.LastSeededAtUtc:O}");
                }

                await stdout.WriteLineAsync("Table Totals (Total / DemoOwned):");
                foreach (var (table, total) in report.TotalTableCounts)
                {
                    report.DemoOwnedCounts.TryGetValue(table, out var demoCount);
                    await stdout.WriteLineAsync($"  - {table}: {total} total ({demoCount} tracked demo)");
                }
                return 0;
            }

            case "reset-demo":
            {
                var confirmed = args.Any(a => a.Equals("--confirm", StringComparison.OrdinalIgnoreCase) ||
                                              a.Equals("--yes", StringComparison.OrdinalIgnoreCase));
                var allowCurrent = args.Any(a => a.Equals("--allow-current-db", StringComparison.OrdinalIgnoreCase));
                var (exitCode, msg, _) = await seeder.ResetDemoAsync(confirmed, allowCurrent, ct);
                await (exitCode == 0 ? stdout : stderr).WriteLineAsync(msg);
                return exitCode;
            }

            default:
                await PrintUsageAsync(stderr);
                return 1;
        }
    }

    private static async Task WriteDemoResultAsync(DemoSeedResult res, TextWriter stdout, TextWriter stderr)
    {
        if (res.ExitCode != 0)
        {
            await stderr.WriteLineAsync(res.Message);
            return;
        }

        await stdout.WriteLineAsync(res.Message);
        foreach (var (key, total) in res.TotalDemoCounts.OrderBy(k => k.Key))
        {
            var created = res.CreatedCounts.GetValueOrDefault(key);
            await stdout.WriteLineAsync($"  {key}: {total} tracked ({created} newly created)");
        }

        foreach (var warning in res.Warnings)
        {
            await stdout.WriteLineAsync($"  [Warning] {warning}");
        }
    }

    private static string? GetOption(string[] args, string name)
    {
        for (var i = 0; i < args.Length; i++)
        {
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                return args[i + 1];
            }

            if (args[i].StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
            {
                return args[i][(name.Length + 1)..];
            }
        }

        return null;
    }

    private static async Task PrintUsageAsync(TextWriter writer)
    {
        await writer.WriteLineAsync("UR-GURU Demo Seeder CLI Commands (Development only):");
        await writer.WriteLineAsync("  dotnet run --project src/URGuru.Api -- seed-demo [--reset-passwords]");
        await writer.WriteLineAsync("  dotnet run --project src/URGuru.Api -- seed-teacher [--email <email>] [--name <fullName>] [--reset-password]");
        await writer.WriteLineAsync("  dotnet run --project src/URGuru.Api -- seed-student [--email <email>] [--name <fullName>] [--batch-id <guid>] [--reset-password]");
        await writer.WriteLineAsync("  dotnet run --project src/URGuru.Api -- seed-xact [--reset-passwords]");
        await writer.WriteLineAsync("  dotnet run --project src/URGuru.Api -- seed-payments [--reset-passwords]");
        await writer.WriteLineAsync("  dotnet run --project src/URGuru.Api -- seed-demo-status");
        await writer.WriteLineAsync("  dotnet run --project src/URGuru.Api -- reset-demo --confirm [--allow-current-db]");
    }
}

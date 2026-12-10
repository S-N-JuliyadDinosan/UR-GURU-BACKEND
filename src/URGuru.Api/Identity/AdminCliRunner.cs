using Microsoft.Extensions.DependencyInjection;

namespace URGuru.Api.Identity;

public static class AdminCliRunner
{
    public static bool IsAdminCommand(string[] args) =>
        args.Length > 0 && string.Equals(args[0], "admin", StringComparison.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(
        IServiceProvider services,
        string[] args,
        TextReader? stdinOverride = null,
        TextWriter? stdoutOverride = null,
        CancellationToken ct = default)
    {
        var stdout = stdoutOverride ?? Console.Out;
        var stdin = stdinOverride ?? Console.In;

        if (args.Any(a => a.StartsWith("--password=", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(a, "--password", StringComparison.OrdinalIgnoreCase) ||
                          string.Equals(a, "-p", StringComparison.OrdinalIgnoreCase)))
        {
            await stdout.WriteLineAsync(
                "Error: Passing passwords as command-line arguments is disabled to keep secrets out of shell history. " +
                "Omit the password flag to enter it interactively, or use --password-stdin.");
            return 1;
        }

        if (args.Length < 2)
        {
            await PrintHelpAsync(stdout);
            return 1;
        }

        var subcommand = args[1].ToLowerInvariant();
        using var scope = services.CreateScope();
        var bootstrap = scope.ServiceProvider.GetRequiredService<AdminBootstrapService>();

        switch (subcommand)
        {
            case "recover":
            {
                var email = GetOption(args, "--email");
                var name = GetOption(args, "--name");
                var useStdin = HasFlag(args, "--password-stdin");
                if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(name))
                {
                    await stdout.WriteLineAsync("Usage: admin recover --email <email> --name \"<Display Name>\" [--password-stdin]");
                    return 1;
                }

                var password = await ReadSecretAsync("Enter new Admin password: ", useStdin, stdin, stdout);
                if (!useStdin && stdinOverride is null)
                {
                    var confirm = await ReadSecretAsync("Confirm new Admin password: ", false, stdin, stdout);
                    if (!string.Equals(password, confirm, StringComparison.Ordinal))
                    {
                        await stdout.WriteLineAsync("Error: Passwords do not match.");
                        return 1;
                    }
                }

                var res = await bootstrap.RecoverMissingAdminAsync(email, name, password, ct);
                await stdout.WriteLineAsync(res.Message);
                return res.ExitCode;
            }

            case "diagnose":
            {
                var email = GetOption(args, "--email");
                var (state, admins) = await bootstrap.DiagnoseAdminsAsync(email, ct);
                await stdout.WriteLineAsync(state is null
                    ? "Bootstrap state: Not initialized"
                    : $"Bootstrap state: Completed={state.IsCompleted}, Source={state.CompletionSource}, CompletedAtUtc={state.CompletedAtUtc:O}");
                if (admins.Count == 0)
                {
                    await stdout.WriteLineAsync("No Admin accounts found.");
                    return state?.IsCompleted == true ? 2 : 0;
                }

                foreach (var a in admins)
                {
                    await stdout.WriteLineAsync(
                        $"Admin {a.Email} ({a.FullName}) | Active={a.IsActive} | EmailConfirmed={a.EmailConfirmed} | " +
                        $"Suspended={a.IsSuspended} | LockedOut={a.IsLockedOut} | FailedAttempts={a.AccessFailedCount} | ActiveSessions={a.ActiveSessionCount}");
                }
                return 0;
            }

            case "repair":
            {
                var email = GetOption(args, "--email");
                if (string.IsNullOrWhiteSpace(email))
                {
                    await stdout.WriteLineAsync(
                        "Usage: admin repair --email <email> [--unlock] [--reactivate] [--confirm-email] [--reset-password] [--password-stdin]");
                    return 1;
                }

                var unlock = HasFlag(args, "--unlock");
                var reactivate = HasFlag(args, "--reactivate");
                var confirmEmail = HasFlag(args, "--confirm-email");
                var resetPassword = HasFlag(args, "--reset-password");
                var useStdin = HasFlag(args, "--password-stdin");

                string? newPassword = null;
                if (resetPassword)
                {
                    newPassword = await ReadSecretAsync("Enter new Admin password: ", useStdin, stdin, stdout);
                    if (!useStdin && stdinOverride is null)
                    {
                        var confirm = await ReadSecretAsync("Confirm new Admin password: ", false, stdin, stdout);
                        if (!string.Equals(newPassword, confirm, StringComparison.Ordinal))
                        {
                            await stdout.WriteLineAsync("Error: Passwords do not match.");
                            return 1;
                        }
                    }
                }

                var res = await bootstrap.RepairAdminAsync(email, unlock, reactivate, confirmEmail, newPassword, ct);
                await stdout.WriteLineAsync(res.Message);
                return res.ExitCode;
            }

            case "reset-password":
            {
                var email = GetOption(args, "--email");
                var useStdin = HasFlag(args, "--password-stdin");
                if (string.IsNullOrWhiteSpace(email))
                {
                    await stdout.WriteLineAsync("Usage: admin reset-password --email <email> [--password-stdin]");
                    return 1;
                }

                var newPassword = await ReadSecretAsync("Enter new Admin password: ", useStdin, stdin, stdout);
                if (!useStdin && stdinOverride is null)
                {
                    var confirm = await ReadSecretAsync("Confirm new Admin password: ", false, stdin, stdout);
                    if (!string.Equals(newPassword, confirm, StringComparison.Ordinal))
                    {
                        await stdout.WriteLineAsync("Error: Passwords do not match.");
                        return 1;
                    }
                }

                var res = await bootstrap.RepairAdminAsync(email, unlock: false, reactivate: false, confirmEmail: false, newPassword, ct);
                await stdout.WriteLineAsync(res.Message);
                return res.ExitCode;
            }

            default:
                await PrintHelpAsync(stdout);
                return 1;
        }
    }

    private static async Task PrintHelpAsync(TextWriter stdout)
    {
        await stdout.WriteLineAsync("UR GURU Admin Server-Side CLI:");
        await stdout.WriteLineAsync("  admin recover --email <email> --name \"<Display Name>\" [--password-stdin]");
        await stdout.WriteLineAsync("  admin diagnose [--email <email>]");
        await stdout.WriteLineAsync("  admin repair --email <email> [--unlock] [--reactivate] [--confirm-email] [--reset-password] [--password-stdin]");
        await stdout.WriteLineAsync("  admin reset-password --email <email> [--password-stdin]");
    }

    private static string? GetOption(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }

    private static bool HasFlag(string[] args, string flag) =>
        args.Any(a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

    private static async Task<string> ReadSecretAsync(string prompt, bool useStdin, TextReader stdin, TextWriter stdout)
    {
        if (useStdin || Console.IsInputRedirected)
            return (await stdin.ReadLineAsync()) ?? string.Empty;

        await stdout.WriteAsync(prompt);
        var chars = new List<char>();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                await stdout.WriteLineAsync();
                break;
            }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (chars.Count > 0) chars.RemoveAt(chars.Count - 1);
                continue;
            }
            if (!char.IsControl(key.KeyChar))
                chars.Add(key.KeyChar);
        }
        return new string(chars.ToArray());
    }
}

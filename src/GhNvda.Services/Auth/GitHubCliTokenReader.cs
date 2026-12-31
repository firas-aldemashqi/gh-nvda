using System.Diagnostics;

namespace GhNvda.Services.Auth;

/// <summary>
/// Reads an already-authenticated GitHub token from the local GitHub CLI (<c>gh auth token</c>) when
/// the user explicitly asks to import their existing CLI session. Nothing is read automatically without
/// the user pressing the button, and the token is never logged.
/// </summary>
public sealed class GitHubCliTokenReader
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(8);

    private readonly Func<CancellationToken, Task<string?>> _reader;
    private readonly Func<bool> _availabilityCheck;

    /// <summary>Creates the default reader backed by the <c>gh</c> executable on PATH.</summary>
    public GitHubCliTokenReader()
        : this(ReadFromGhProcessAsync, IsGhAvailableOnPath)
    {
    }

    /// <summary>Creates a reader with injectable delegates for unit testing.</summary>
    public GitHubCliTokenReader(
        Func<CancellationToken, Task<string?>> reader,
        Func<bool>? availabilityCheck = null)
    {
        _reader = reader;
        _availabilityCheck = availabilityCheck ?? (() => true);
    }

    /// <summary>True when the <c>gh</c> CLI appears to be installed on this machine.</summary>
    public bool IsAvailable => _availabilityCheck();

    /// <summary>
    /// Reads the active GitHub CLI token, or returns null when <c>gh</c> is missing, not signed in,
    /// or fails to answer within the timeout.
    /// </summary>
    public async Task<string?> TryReadTokenAsync(CancellationToken ct)
    {
        try
        {
            var token = await _reader(ct).ConfigureAwait(false);
            var trimmed = token?.Trim();
            return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsGhAvailableOnPath()
    {
        var pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVariable))
        {
            return false;
        }

        var fileName = OperatingSystem.IsWindows() ? "gh.exe" : "gh";

        foreach (var rawDirectory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                var candidate = Path.Combine(rawDirectory.Trim('"'), fileName);
                if (File.Exists(candidate))
                {
                    return true;
                }
            }
            catch
            {
                // Ignore malformed PATH entries.
            }
        }

        return false;
    }

    private static async Task<string?> ReadFromGhProcessAsync(CancellationToken ct)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(CommandTimeout);

        var startInfo = new ProcessStartInfo
        {
            FileName = "gh",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("auth");
        startInfo.ArgumentList.Add("token");
        startInfo.ArgumentList.Add("--hostname");
        startInfo.ArgumentList.Add("github.com");

        using var process = Process.Start(startInfo);
        if (process is null)
        {
            return null;
        }

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            _ = await stderrTask.ConfigureAwait(false);

            return process.ExitCode == 0 ? stdout.Trim() : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            TryKill(process);
            return null;
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }
}

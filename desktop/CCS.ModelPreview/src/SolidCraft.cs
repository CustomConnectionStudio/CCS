using System.Diagnostics;
using System.IO;
using System.Text;

namespace CCS;

internal static class SolidCraft
{
    public static async Task<string> ConvertAsync(string input, string output, CancellationToken cancellation)
    {
        var result = await RunAsync("solidcraft-cli", ["run", "--in", input, "--out", output, "--quiet"], cancellation)
            .ConfigureAwait(false);
        if (!File.Exists(output) || new FileInfo(output).Length == 0)
            throw new IOException($"SolidCraft did not produce an output. {result.Diagnostics}");
        return result.Diagnostics;
    }

    public static async Task<(string Output, string Diagnostics)> RunAsync(
        string engineName, string[] arguments, CancellationToken cancellation)
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "engine", engineName + ".exe");
        if (!File.Exists(executable))
            throw new FileNotFoundException($"{engineName} is missing. Run Build_CCS.ps1.", executable);

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in arguments)
            start.ArgumentList.Add(arg);

        cancellation.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        using var process = Process.Start(start) ?? throw new IOException($"Could not start {engineName}.");
        var diagnostics = DrainAsync(process.StandardError, timeout.Token);
        var stdout = DrainAsync(process.StandardOutput, timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            var output = await stdout.ConfigureAwait(false);
            var detail = await diagnostics.ConfigureAwait(false);
            timeout.Token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
                throw new IOException($"{engineName} failed (exit {process.ExitCode}). {detail}");
            return (output.Trim(), detail.Trim());
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { }
            await process.WaitForExitAsync().ConfigureAwait(false);
            try { await Task.WhenAll(stdout, diagnostics).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            cancellation.ThrowIfCancellationRequested();
            throw new TimeoutException($"{engineName} exceeded the 15 minute timeout.");
        }
    }

    private static async Task<string> DrainAsync(StreamReader reader, CancellationToken cancellation)
    {
        var buffer = new char[2048];
        var kept = new StringBuilder();
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), cancellation).ConfigureAwait(false)) != 0)
            if (kept.Length < 16000)
                kept.Append(buffer, 0, Math.Min(count, 16000 - kept.Length));
        return kept.ToString();
    }
}

using System.Diagnostics;
using System.IO;
using System.Text;

namespace CCS.ThreeD;

public static class SolidCraft
{
    public static async Task<string> ConvertAsync(string input, string output, CancellationToken cancellation)
    {
        var executable = Path.Combine(AppContext.BaseDirectory, "solidcraft-cli.exe");
        if (!File.Exists(executable))
            executable = Path.Combine(AppContext.BaseDirectory, "engine", "solidcraft-cli.exe");
        if (!File.Exists(executable))
            throw new FileNotFoundException("SolidCraft is missing. Run Build_CCS.ps1 to build the bundled engine.", executable);

        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in new[] { "run", "--in", input, "--out", output, "--quiet" })
            start.ArgumentList.Add(arg);

        cancellation.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(15));
        using var process = Process.Start(start) ?? throw new IOException("Could not start SolidCraft.");
        var diagnostics = DrainAsync(process.StandardError, timeout.Token);
        var stdout = DrainAsync(process.StandardOutput, timeout.Token);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            await stdout.ConfigureAwait(false);
            var detail = await diagnostics.ConfigureAwait(false);
            timeout.Token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0 || !File.Exists(output) || new FileInfo(output).Length == 0)
                throw new IOException($"SolidCraft did not produce an output (exit {process.ExitCode}). {detail}");
            return detail.Trim();
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { }
            await process.WaitForExitAsync().ConfigureAwait(false);
            try { await Task.WhenAll(stdout, diagnostics).ConfigureAwait(false); }
            catch (OperationCanceledException) { }
            cancellation.ThrowIfCancellationRequested();
            throw new TimeoutException("SolidCraft exceeded the 15 minute timeout.");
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

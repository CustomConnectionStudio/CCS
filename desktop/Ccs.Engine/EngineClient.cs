using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ccs.Engine;

/// <summary>Error returned by the engine. <see cref="Kind"/>: validation | not_found | conflict | busy | io | internal.</summary>
public sealed class EngineException(string kind, string message) : Exception(message)
{
    public string Kind { get; } = kind;
}

/// <summary>
/// Thread-safe client over ccs_engine.dll. Same methods and arguments as the web API
/// (POST /api/&lt;method&gt;), because both go through Service::call in the Rust engine.
/// </summary>
public sealed class EngineClient : IDisposable
{
    private IntPtr _handle;
    private readonly object _gate = new();

    public string Root { get; }

    public EngineClient(string root, string? definitionsDir = null)
    {
        Root = root;
        var config = new JsonObject { ["root"] = root, ["definitionsDir"] = definitionsDir }.ToJsonString();
        _handle = NativeMethods.ccs_open(config, out var err);
        if (_handle == IntPtr.Zero)
            throw new EngineException("io", err == IntPtr.Zero ? "Could not open the engine." : NativeMethods.Take(err));
    }

    public static string Version => NativeMethods.Take(NativeMethods.ccs_version());

    /// <summary>Call an engine method; returns the "data" part of the envelope or throws <see cref="EngineException"/>.</summary>
    public JsonNode? Call(string method, params object?[] args)
    {
        var argsJson = JsonSerializer.Serialize(args);
        string text;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_handle == IntPtr.Zero, this);
            text = NativeMethods.Take(NativeMethods.ccs_call(_handle, method, argsJson));
        }
        var env = JsonNode.Parse(text) ?? throw new EngineException("internal", "Empty engine response");
        if (env["ok"]?.GetValue<bool>() == true) return env["data"];
        var e = env["error"];
        throw new EngineException(e?["kind"]?.GetValue<string>() ?? "internal", e?["message"]?.GetValue<string>() ?? "Unknown engine error");
    }

    /// <summary>Async wrapper: disk access on the share can be slow, keep it off the UI thread.</summary>
    public Task<JsonNode?> CallAsync(string method, params object?[] args) => Task.Run(() => Call(method, args));

    public void Dispose()
    {
        lock (_gate)
        {
            if (_handle != IntPtr.Zero)
            {
                NativeMethods.ccs_close(_handle);
                _handle = IntPtr.Zero;
            }
        }
    }
}

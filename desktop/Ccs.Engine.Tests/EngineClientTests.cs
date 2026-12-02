using System.Text.Json.Nodes;
using Ccs.Engine;
using Xunit;

namespace Ccs.Engine.Tests;

/// Runs against the real ccs_engine.dll copied next to the test assembly.
public sealed class EngineClientTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("ccs-share-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Creates_phase_folders_and_completes_a_step()
    {
        using var engine = new EngineClient(_root);
        var created = engine.Call("createRun", new { location = "Site A", prj = "PRJ-1", es = "ES-1" })!;
        var id = created["run"]!["id"]!.GetValue<string>();
        Assert.True(File.Exists(Path.Combine(_root, "PRJ-1", "ES-1", "_ccs", "lifecycle.json")));
        Assert.Equal("a1", created["pending"]![0]!["node"]!["id"]!.GetValue<string>());

        var after = engine.Call("completeStep", id, new { node = "a1", data = new { scope = "Platform" }, rev = 1 })!;
        Assert.Equal("a2", after["pending"]![0]!["node"]!["id"]!.GetValue<string>());
        Assert.Single(engine.Call("listRuns")!.AsArray());
    }

    [Fact]
    public void Engine_errors_surface_as_EngineException()
    {
        using var engine = new EngineClient(_root);
        var ex = Assert.Throws<EngineException>(() => engine.Call("createRun", new { location = "", es = "ES-1" }));
        Assert.Equal("validation", ex.Kind);
        Assert.Contains("location", ex.Message);
        Assert.Equal("not_found", Assert.Throws<EngineException>(() => engine.Call("getRun", "missing")).Kind);
    }

    [Fact]
    public void Open_fails_cleanly_for_a_missing_share()
    {
        var ex = Assert.Throws<EngineException>(() => new EngineClient(Path.Combine(_root, "nope")));
        Assert.Contains("not found", ex.Message);
        Assert.False(string.IsNullOrEmpty(EngineClient.Version));
    }

    [Fact]
    public void Diagram_text_is_mermaid()
    {
        using var engine = new EngineClient(_root);
        var text = engine.Call("processDiagram", "overview")!.GetValue<string>();
        Assert.StartsWith("flowchart LR", text);
        Assert.IsType<JsonObject>(engine.Call("getConfig"));
    }
}

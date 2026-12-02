using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using System.Windows.Input;

namespace Ccs.Desktop.ViewModels;

/// <summary>One input of a step form, built from process/step_forms.json (via the engine).</summary>
public sealed class FieldViewModel : ObservableObject
{
    private string _text = "";
    private bool _checked;

    public FieldViewModel(JsonNode def, JsonNode run)
    {
        Name = def["name"]!.GetValue<string>();
        Label = def["label"]!.GetValue<string>() + (def["required"]?.GetValue<bool>() == true ? " *" : "");
        Type = def["type"]!.GetValue<string>();
        var from = def["from"]?.GetValue<string>();
        if (from is null) return;
        JsonNode? v = run;
        foreach (var part in from.Split('.')) v = v?[part];
        if (Type == "check") _checked = v?.GetValue<bool>() == true;
        else if (v is JsonArray a) _text = string.Join(Environment.NewLine, a.Select(x => x?.ToString()));
        else if (v is not null) _text = v.ToString();
    }

    public string Name { get; }
    public string Label { get; }
    /// <summary>text | number | textarea | list | check</summary>
    public string Type { get; }
    public bool IsMultiline => Type is "textarea" or "list";
    public bool IsCheck => Type == "check";
    public bool IsText => !IsCheck;
    public string Text { get => _text; set => Set(ref _text, value); }
    public bool Checked { get => _checked; set => Set(ref _checked, value); }

    public JsonNode? ToJson() => Type == "check" ? JsonValue.Create(Checked) : JsonValue.Create(Text);
}

public sealed record ChoiceViewModel(string Label, ICommand Command, bool IsPrimary);

/// <summary>A step the user can act on now (or that waits for a parallel branch).</summary>
public sealed class PendingStepViewModel : ObservableObject
{
    public PendingStepViewModel(JsonNode p, JsonNode run, Func<PendingStepViewModel, string?, Task> submit)
    {
        Track = p["track"]!.GetValue<string>();
        NodeId = p["node"]!["id"]!.GetValue<string>();
        Title = p["node"]!["label"]!.GetValue<string>().Replace("\n", " ");
        Ready = p["ready"]!.GetValue<bool>();
        Fields = new(p["fields"]!.AsArray().Select(f => new FieldViewModel(f!, run)));
        var ev = p["evidence"];
        if (ev is not null)
        {
            var n = ev["count"]!.GetValue<int>();
            Evidence = $"📁 {ev["dir"]} — {n} file{(n == 1 ? "" : "s")}";
            EvidenceFound = n > 0;
            EvidencePath = ev["path"]?.GetValue<string>();
        }
        var choices = p["choices"] as JsonArray;
        Choices = choices is null
            ? [new ChoiceViewModel("Done", new AsyncCommand(() => submit(this, null), () => Ready), true)]
            : choices.Select(c => c!.GetValue<string>())
                .Select(c => new ChoiceViewModel(c, new AsyncCommand(() => submit(this, c), () => Ready), c == "Yes"))
                .ToList();
    }

    public string Track { get; }
    public bool IsSideTrack => Track != "main";
    public string NodeId { get; }
    public string Title { get; }
    public bool Ready { get; }
    public string? Evidence { get; }
    public bool EvidenceFound { get; }
    public string? EvidencePath { get; }
    public ObservableCollection<FieldViewModel> Fields { get; }
    public IReadOnlyList<ChoiceViewModel> Choices { get; }

    public JsonObject DataJson()
    {
        var o = new JsonObject();
        foreach (var f in Fields) o[f.Name] = f.ToJson();
        return o;
    }
}

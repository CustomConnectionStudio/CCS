using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Input;
using Ccs.Engine;

namespace Ccs.Desktop.ViewModels;

public sealed record RunRow(string Id, string Es, string Prj, string Location, string Phase, string Current, string Folder, string Updated, bool QuantityTbd);
public sealed record HistoryRow(string When, string Who, string Track, string Text, string Detail);
public sealed record RegistryRow(string Project, string Es, string Kind, string Id, string Released);
public sealed record DiagramItem(string Id, string Title);

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private static readonly Dictionary<string, string> PhaseNames = new()
    {
        ["p1"] = "1. Intake", ["p2"] = "2. Estimating", ["p3"] = "3. Production", ["p4"] = "4. Release", ["done"] = "Finished",
    };

    private readonly AppSettings _settings;
    private EngineClient? _engine;
    private JsonNode? _process;
    private string? _message;
    private bool _isError;
    private RunRow? _selectedRow;
    private JsonNode? _run;
    private string? _selectedTrack;
    private string? _runDiagram;
    private DiagramItem? _selectedProcessDiagram;
    private string? _processDiagram;
    private string _newLocation = "", _newPrj = "", _newEs = "", _newScope = "";

    public MainViewModel(AppSettings settings)
    {
        _settings = settings;
        RefreshCommand = new AsyncCommand(RefreshAsync, () => _engine is not null);
        CreateCommand = new AsyncCommand(CreateAsync, () => _engine is not null && NewLocation.Trim().Length > 0 && NewEs.Trim().Length > 0);
        OpenFolderCommand = new RelayCommand(p => OpenFolder(p as string ?? RunFolderFullPath), p => (p as string ?? RunFolderFullPath) is not null);
        ChangeRootCommand = new AsyncCommand(ChangeRootAsync);
    }

    // ---- shell --------------------------------------------------------------------------
    public string Root => _engine?.Root ?? _settings.Root ?? "(no project share selected)";
    public string User
    {
        get => _settings.User ?? "";
        set { _settings.User = value; _settings.Save(); OnPropertyChanged(); }
    }
    public string? Message { get => _message; private set => Set(ref _message, value); }
    public bool IsError { get => _isError; private set => Set(ref _isError, value); }
    public ICommand RefreshCommand { get; }
    public ICommand ChangeRootCommand { get; }
    public ICommand OpenFolderCommand { get; }

    // ---- phases list + create -------------------------------------------------------------
    public ObservableCollection<RunRow> Runs { get; } = [];
    public string NewLocation { get => _newLocation; set => Set(ref _newLocation, value); }
    public string NewPrj { get => _newPrj; set => Set(ref _newPrj, value); }
    public string NewEs { get => _newEs; set => Set(ref _newEs, value); }
    public string NewScope { get => _newScope; set => Set(ref _newScope, value); }
    public ICommand CreateCommand { get; }

    public RunRow? SelectedRow
    {
        get => _selectedRow;
        set { if (Set(ref _selectedRow, value) && value is not null) _ = LoadRunAsync(value.Id); }
    }

    // ---- selected phase ---------------------------------------------------------------------
    public bool HasRun => _run is not null;
    public string RunTitle => _run is null ? "" : $"{_run["es"]}{(string.IsNullOrEmpty(_run["prj"]?.GetValue<string>()) ? "" : " · " + _run["prj"])}  [{_run["status"]}]";
    public string RunSubtitle => _run is null ? "" : $"{_run["location"]}{(string.IsNullOrEmpty(_run["scope"]?.GetValue<string>()) ? "" : " — " + _run["scope"])}";
    public string RunFolder => _run?["folder"]?.GetValue<string>() ?? "";
    public string? RunFolderFullPath => _run is null || _engine is null ? null : Path.Combine(_engine.Root, RunFolder.Replace('/', Path.DirectorySeparatorChar));
    public string RunFacts
    {
        get
        {
            if (_run is null) return "";
            var f = _run["fields"]!;
            var qty = f["quantity"]?.ToString() ?? "—";
            if (f["quantityTBD"]?.GetValue<bool>() == true) qty += " (TBD)";
            var gp = f["gp"] is null ? "—" : $"{f["gp"]}%";
            var wps = f["wps"]!.AsArray().Count == 0 ? "—" : string.Join(", ", f["wps"]!.AsArray().Select(x => x!.ToString()));
            return $"Quantity: {qty}    GP: {gp}    WPS: {wps}";
        }
    }
    public ObservableCollection<PendingStepViewModel> Pending { get; } = [];
    public ObservableCollection<HistoryRow> History { get; } = [];
    public ObservableCollection<string> Handoffs { get; } = [];
    public ObservableCollection<string> Tracks { get; } = [];
    public string? SelectedTrack
    {
        get => _selectedTrack;
        set { if (Set(ref _selectedTrack, value)) _ = LoadRunDiagramAsync(); }
    }
    public string? RunDiagram { get => _runDiagram; private set => Set(ref _runDiagram, value); }

    // ---- registry + process ---------------------------------------------------------------
    public ObservableCollection<RegistryRow> Registry { get; } = [];
    public ObservableCollection<DiagramItem> ProcessDiagrams { get; } = [];
    public DiagramItem? SelectedProcessDiagram
    {
        get => _selectedProcessDiagram;
        set { if (Set(ref _selectedProcessDiagram, value)) _ = LoadProcessDiagramAsync(); }
    }
    public string? ProcessDiagram { get => _processDiagram; private set => Set(ref _processDiagram, value); }

    // =========================================================================================

    public async Task StartAsync()
    {
        if (string.IsNullOrWhiteSpace(_settings.Root) || !TryOpen(_settings.Root))
        {
            await ChangeRootAsync();
            return;
        }
        await LoadAllAsync();
    }

    private bool TryOpen(string root)
    {
        try
        {
            var engine = new EngineClient(root, _settings.DefinitionsDir);
            _engine?.Dispose();
            _engine = engine;
            OnPropertyChanged(nameof(Root));
            return true;
        }
        catch (EngineException e)
        {
            ShowError(e.Message);
            return false;
        }
        catch (DllNotFoundException)
        {
            ShowError("ccs_engine.dll was not found next to CCS.exe. Reinstall the app.");
            return false;
        }
    }

    private async Task ChangeRootAsync()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select the project share (root folder of all projects)", InitialDirectory = _settings.Root ?? "" };
        if (dlg.ShowDialog() != true) return;
        if (!TryOpen(dlg.FolderName)) return;
        _settings.Root = dlg.FolderName;
        _settings.Save();
        ClearRun();
        await LoadAllAsync();
    }

    private async Task LoadAllAsync()
    {
        if (_engine is null) return;
        try
        {
            _process = await _engine.CallAsync("getProcess");
            ProcessDiagrams.Clear();
            foreach (var d in _process!["diagrams"]!.AsArray())
                ProcessDiagrams.Add(new DiagramItem(d!["id"]!.GetValue<string>(), d["title"]!.GetValue<string>()));
            SelectedProcessDiagram ??= ProcessDiagrams.FirstOrDefault();
            await RefreshAsync();
        }
        catch (EngineException e) { ShowError(e.Message); }
    }

    private async Task RefreshAsync()
    {
        if (_engine is null) return;
        try
        {
            var runs = (await _engine.CallAsync("listRuns"))!.AsArray();
            var selected = _selectedRow?.Id;
            Runs.Clear();
            foreach (var r in runs) Runs.Add(ToRow(r!));
            _selectedRow = Runs.FirstOrDefault(x => x.Id == selected);
            OnPropertyChanged(nameof(SelectedRow));

            Registry.Clear();
            foreach (var x in (await _engine.CallAsync("getRegistry"))!.AsArray())
                Registry.Add(new RegistryRow(Str(x, "key"), Str(x, "es"), Str(x, "kind"), Str(x, "id"), When(Str(x, "at"))));

            if (_run is not null) await LoadRunAsync(_run["id"]!.GetValue<string>());
        }
        catch (EngineException e) { ShowError(e.Message); }
    }

    private async Task CreateAsync()
    {
        try
        {
            var res = await _engine!.CallAsync("createRun", new { location = NewLocation, prj = NewPrj, es = NewEs, scope = NewScope });
            NewLocation = NewPrj = NewEs = NewScope = "";
            ShowInfo($"Created {res!["run"]!["folder"]} on the project share.");
            await RefreshAsync();
            SelectedRow = Runs.FirstOrDefault(r => r.Id == res["run"]!["id"]!.GetValue<string>());
        }
        catch (EngineException e) { ShowError(e.Message); }
    }

    private async Task LoadRunAsync(string id)
    {
        try { ShowRun(await _engine!.CallAsync("getRun", id)); }
        catch (EngineException e) { ShowError(e.Message); }
    }

    private void ShowRun(JsonNode? detail)
    {
        _run = detail!["run"];
        var run = _run!;
        Pending.Clear();
        foreach (var p in detail["pending"]!.AsArray()) Pending.Add(new PendingStepViewModel(p!, run, SubmitAsync));

        History.Clear();
        foreach (var h in run["history"]!.AsArray().Reverse())
        {
            if (h!["auto"]?.GetValue<bool>() == true) continue;
            var label = NodeLabel(Str(h, "diagram"), Str(h, "node"));
            var choice = h["choice"] is null ? "" : $" → {h["choice"]}";
            var detailText = h["data"] is JsonObject d
                ? string.Join(" · ", d.Where(kv => kv.Value is not null && kv.Value.ToString() is not ("" or "false" or "[]"))
                    .Select(kv => $"{kv.Key}: {(kv.Value is JsonArray a ? string.Join(", ", a.Select(x => x?.ToString())) : kv.Value!.ToString())}"))
                : "";
            History.Add(new HistoryRow(When(Str(h, "at")), Str(h, "user"), Str(h, "track") == "main" ? "" : Str(h, "track"), label + choice, detailText));
        }

        Handoffs.Clear();
        foreach (var x in run["handoffs"]!.AsArray()) Handoffs.Add($"{When(Str(x, "at"))} — {Str(x, "label").Replace("\n", " ")}");

        var keep = _selectedTrack;
        Tracks.Clear();
        foreach (var t in run["tracks"]!.AsArray()) Tracks.Add(Str(t, "id"));
        _selectedTrack = Tracks.Contains(keep ?? "") ? keep : "main";
        OnPropertyChanged(nameof(SelectedTrack));

        foreach (var n in new[] { nameof(HasRun), nameof(RunTitle), nameof(RunSubtitle), nameof(RunFolder), nameof(RunFacts), nameof(RunFolderFullPath) })
            OnPropertyChanged(n);
        _ = LoadRunDiagramAsync();
    }

    private async Task SubmitAsync(PendingStepViewModel step, string? choice)
    {
        if (_run is null) return;
        var action = new JsonObject
        {
            ["track"] = step.Track,
            ["node"] = step.NodeId,
            ["choice"] = choice,
            ["data"] = step.DataJson(),
            ["rev"] = _run["rev"]!.GetValue<long>(),
            ["user"] = string.IsNullOrWhiteSpace(User) ? null : User.Trim(),
        };
        try
        {
            var res = await _engine!.CallAsync("completeStep", _run["id"]!.GetValue<string>(), action);
            ShowRun(res);
            ClearMessage();
            await RefreshListOnlyAsync();
        }
        catch (EngineException e)
        {
            ShowError(e.Kind == "conflict" ? e.Message + " (Refresh to load the latest state.)" : e.Message);
        }
    }

    private async Task RefreshListOnlyAsync()
    {
        var runs = (await _engine!.CallAsync("listRuns"))!.AsArray();
        var id = _selectedRow?.Id;
        Runs.Clear();
        foreach (var r in runs) Runs.Add(ToRow(r!));
        _selectedRow = Runs.FirstOrDefault(x => x.Id == id);
        OnPropertyChanged(nameof(SelectedRow));
    }

    private async Task LoadRunDiagramAsync()
    {
        if (_run is null || _engine is null || _selectedTrack is null) return;
        try { RunDiagram = (await _engine.CallAsync("runDiagram", _run["id"]!.GetValue<string>(), _selectedTrack))?.GetValue<string>(); }
        catch (EngineException e) { ShowError(e.Message); }
    }

    private async Task LoadProcessDiagramAsync()
    {
        if (_engine is null || _selectedProcessDiagram is null) return;
        try { ProcessDiagram = (await _engine.CallAsync("processDiagram", _selectedProcessDiagram.Id))?.GetValue<string>(); }
        catch (EngineException e) { ShowError(e.Message); }
    }

    private void OpenFolder(string? path)
    {
        if (path is null) return;
        if (!Directory.Exists(path)) { ShowError($"Folder not found: {path}"); return; }
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private void ClearRun()
    {
        _run = null;
        Pending.Clear(); History.Clear(); Handoffs.Clear(); Tracks.Clear();
        RunDiagram = null;
        foreach (var n in new[] { nameof(HasRun), nameof(RunTitle), nameof(RunSubtitle), nameof(RunFolder), nameof(RunFacts), nameof(RunFolderFullPath) })
            OnPropertyChanged(n);
    }

    private RunRow ToRow(JsonNode r)
    {
        var current = string.Join(Environment.NewLine, r["active"]!.AsArray().Select(a =>
            (Str(a, "track") == "main" ? "" : $"[{Str(a, "track")}] ") + Str(a, "label")));
        var phase = Str(r, "phase");
        return new RunRow(Str(r, "id"), Str(r, "es"), Str(r, "prj"), Str(r, "location"), PhaseNames.GetValueOrDefault(phase, phase),
            current, Str(r, "folder"), When(Str(r, "updatedAt")), r["quantityTBD"]?.GetValue<bool>() == true);
    }

    private string NodeLabel(string diagram, string node) =>
        _process?["diagrams"]?.AsArray().FirstOrDefault(d => Str(d, "id") == diagram)?["nodes"]?.AsArray()
            .FirstOrDefault(n => Str(n, "id") == node)?["label"]?.GetValue<string>().Replace("\n", " ") ?? node;

    private static string Str(JsonNode? n, string key) => n?[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : "";
    private static string When(string iso) => DateTimeOffset.TryParse(iso, out var t) ? t.LocalDateTime.ToString("g") : iso;

    private void ShowError(string msg) { IsError = true; Message = msg; }
    private void ShowInfo(string msg) { IsError = false; Message = msg; }
    private void ClearMessage() { IsError = false; Message = null; }

    public void Dispose() => _engine?.Dispose();
}

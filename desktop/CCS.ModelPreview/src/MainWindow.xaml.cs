using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;
using Microsoft.Win32;
using CCS.ThreeD;
using CCS.Model;
using CCS.Viewport;

namespace CCS;

public partial class MainWindow : Window
{
    private CancellationTokenSource? operation;
    private Process? projectServer;
    private Uri? projectUrl;
    private string? modelFolder;
    private LegacyDocument? legacyDocument;
    private string? legacyPath;
    private LegacyModel? selectedModel;
    private LegacyPart? selectedPart;
    private bool dirty;
    private readonly List<PartEdit> edits = [];
    private int editPosition;
    private int savedPosition;
    private GridLength paneWidth = new(290);
    private string? sourceName;
    private Rect3D bounds = Rect3D.Empty;
    private Point? dragStart;
    private MouseButton dragButton;
    private Point? windowAnchor;
    private DispatcherTimer? viewAnimation;
    private double roll;
    private Vector3D pan;
    private double yaw = Math.PI / 4;
    private double pitch = Math.Atan(1 / Math.Sqrt(2));

    public MainWindow()
    {
        InitializeComponent();
        Canvas.SizeChanged += (_, _) => UpdateCamera();
        Loaded += (_, _) => Fit();
        ViewCube.ViewRequested += (_, direction) => SetView(direction);
        ViewCube.OrbitRequested += (_, delta) => OrbitBy(delta);
        Compass.HeadingRequested += (_, heading) => SetView("3D", heading, pitch, roll);
        Compass.HeadingDragged += (_, delta) => OrbitHeading(delta);
    }

    private void OpenProjectWeb(object sender, RoutedEventArgs e)
    {
        try
        {
            if (projectServer is { HasExited: false } && projectUrl != null)
            {
                using var browser = Process.Start(new ProcessStartInfo(projectUrl.AbsoluteUri) { UseShellExecute = true });
                return;
            }

            var directory = AppContext.BaseDirectory;
            var executable = Path.Combine(directory, "ccs-server.exe");
            if (!File.Exists(executable))
            {
                SetStatus("Build the full CCS installer output to enable Projects.");
                return;
            }

            var settingsPath = Path.Combine(directory, "ccs-server.json");
            var host = "127.0.0.1";
            var port = 8080;
            string? projectRoot = null;
            if (File.Exists(settingsPath))
            {
                using var settings = JsonDocument.Parse(File.ReadAllBytes(settingsPath));
                var config = settings.RootElement;
                if (config.TryGetProperty("root", out var rootValue)) projectRoot = rootValue.GetString();
                if (config.TryGetProperty("host", out var hostValue)) host = hostValue.GetString() ?? host;
                if (config.TryGetProperty("port", out var portValue)) port = portValue.GetInt32();
            }
            if (string.IsNullOrWhiteSpace(projectRoot) || projectRoot == @"\\fileserver\Projects")
            {
                var picker = new OpenFolderDialog { Title = "Choose the CCS project folder" };
                if (picker.ShowDialog(this) != true) return;
                projectRoot = picker.FolderName;
            }

            var browserHost = host is "0.0.0.0" or "::" ? "localhost" : host;
            var url = new UriBuilder("http", browserHost, port).Uri;
            var start = new ProcessStartInfo(executable) { WorkingDirectory = directory, UseShellExecute = false };
            start.ArgumentList.Add("--root");
            start.ArgumentList.Add(projectRoot);
            projectServer?.Dispose();
            projectServer = null;
            projectServer = Process.Start(start) ?? throw new IOException("Could not start the CCS project server.");
            projectUrl = url;
            SetStatus($"Opening Projects at {url}.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception
            or JsonException or ArgumentException or InvalidOperationException or FormatException)
        {
            SetStatus(error.Message);
            MessageBox.Show(this, error.Message, "CCS Projects", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void OpenStep(object sender, RoutedEventArgs e) => await OpenAsync();
    private async void ExportStep(object sender, RoutedEventArgs e) => await ExportAsync();

    private async void OpenCcs(object sender, RoutedEventArgs e) => await OpenCcsAsync();
    private async void SaveCopy(object sender, RoutedEventArgs e) => await SaveCopyAsync();

    private async Task OpenCcsAsync()
    {
        if (operation != null) return;
        var dialog = new OpenFileDialog { Filter = "CCS documents|*.ccs" };
        if (dialog.ShowDialog(this) != true || !CanDiscard()) return;
        await RunAsync("Opening CCS document…", async token =>
        {
            var document = await Task.Run(() =>
            {
                var loaded = LegacyDocument.Open(dialog.FileName, token);
                foreach (var part in loaded.Models[loaded.Active].Parts)
                {
                    token.ThrowIfCancellationRequested();
                    if (part.Mesh is { } mesh) ViewportMesh.From(mesh);
                }
                return loaded;
            }, token);
            token.ThrowIfCancellationRequested();
            DeleteTemp(modelFolder);
            modelFolder = null;
            legacyDocument = document;
            ResetEditHistory();
            legacyPath = dialog.FileName;
            Browser.Items.Clear();
            legacyNodes.Clear();
            var documentNode = new TreeViewItem { Header = Path.GetFileName(legacyPath), IsExpanded = true };
            Browser.Items.Add(documentNode);
            TreeViewItem? active = null;
            foreach (var model in document.Models)
            {
                var modelNode = new TreeViewItem { Header = model.Name, IsExpanded = true };
                modelNode.Selected += (_, e) =>
                {
                    if (syncingBrowser || !ReferenceEquals(e.OriginalSource, modelNode)) return;
                    ShowLegacyModel(model, null);
                };
                foreach (var part in model.Parts)
                {
                    var partNode = new TreeViewItem { Header = PartHeader(part), Tag = part };
                    partNode.Selected += (_, _) => { if (!syncingBrowser) ShowLegacyModel(model, part); };
                    modelNode.Items.Add(partNode);
                    legacyNodes.Add(part, partNode);
                }
                documentNode.Items.Add(modelNode);
                if (ReferenceEquals(model, document.Models[document.Active])) active = modelNode;
            }
            if (active != null) active.IsSelected = true;
            ShowLegacyModel(document.Models[document.Active], null);
        });
    }

    private void ShowLegacyModel(LegacyModel model, LegacyPart? selected)
    {
        if (!ReferenceEquals(selectedModel, model))
        {
            selectedModel = model;
            SetScene(model.Parts.Where(part => part.Mesh != null).Select(part =>
                new SceneObject(part.Name, new GeometryModel3D { Geometry = ViewportMesh.From(part.Mesh!) }, part)));
        }
        var entry = selected == null ? null : scene.FirstOrDefault(item => ReferenceEquals(item.Part, selected));
        SelectSceneSingle(entry, entry == null ? selected : null);
    }

    private static string PartHeader(LegacyPart part) =>
        part.Mesh == null ? part.Name + " (no preview)" : part.Name;

    private bool CanDiscard() => !dirty || MessageBox.Show(this,
        "Discard unsaved part edits?", "CCS", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    private void UpdateActions()
    {
        var ready = operation == null && legacyDocument != null;
        SaveButton.IsEnabled = ready && dirty;
        SaveEditedButton.IsEnabled = ready;
        UndoButton.IsEnabled = ready && editPosition > 0;
        RedoButton.IsEnabled = ready && editPosition < edits.Count;
        EditPartButton.IsEnabled = operation == null && selectedPart != null;
        BomButton.IsEnabled = operation == null && selectedModel?.Parts.Length > 0;
    }

    private void EditPart(object sender, RoutedEventArgs e)
    {
        if (operation != null || selectedPart == null || selectedModel == null) return;
        var part = selectedPart;
        var panel = new StackPanel { Margin = new Thickness(16) };
        TextBox AddField(string label, string value, int maximum)
        {
            panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 6, 0, 2) });
            var field = new TextBox { Text = value, MaxLength = maximum, MinWidth = 320 };
            panel.Children.Add(field);
            return field;
        }
        var name = AddField("Name", part.Name, 120);
        var mark = AddField("Mark", part.Mark, 80);
        var material = AddField("Material", part.Material, 80);
        var apply = new Button
        {
            Content = FindResource("ConfirmIcon"),
            Style = (Style)FindResource("IconButton"),
            ToolTip = "Apply part changes",
            IsDefault = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        panel.Children.Add(apply);
        var editor = new Window
        {
            Owner = this, Title = "Edit part metadata", SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = panel
        };
        apply.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(material.Text))
            {
                MessageBox.Show(editor, "Enter a name and material.", "CCS");
                return;
            }
            editor.DialogResult = true;
        };
        if (editor.ShowDialog() != true) return;
        var before = new PartValues(part.Name, part.Mark, part.Material);
        var after = new PartValues(name.Text.Trim(), mark.Text.Trim(), material.Text.Trim());
        if (before == after) return;
        if (editPosition < edits.Count)
        {
            if (savedPosition > editPosition) savedPosition = -1;
            edits.RemoveRange(editPosition, edits.Count - editPosition);
        }
        edits.Add(new PartEdit(part, before, after));
        editPosition++;
        ApplyPartValues(part, after);
        SetStatus("Part metadata updated.");
    }

    private void UndoEdit(object sender, RoutedEventArgs e)
    {
        if (operation != null || editPosition == 0) return;
        var edit = edits[--editPosition];
        ApplyPartValues(edit.Part, edit.Before);
        SetStatus("Part edit undone.");
    }

    private void RedoEdit(object sender, RoutedEventArgs e)
    {
        if (operation != null || editPosition >= edits.Count) return;
        var edit = edits[editPosition++];
        ApplyPartValues(edit.Part, edit.After);
        SetStatus("Part edit redone.");
    }

    private void ApplyPartValues(LegacyPart part, PartValues values)
    {
        part.Name = values.Name;
        part.Mark = values.Mark;
        part.Material = values.Material;
        dirty = editPosition != savedPosition;
        if (legacyNodes.TryGetValue(part, out var node)) node.Header = PartHeader(part);
        UpdateSelection(selectedPart?.Mesh == null ? selectedPart : null);
    }

    private void ResetEditHistory()
    {
        edits.Clear();
        editPosition = savedPosition = 0;
        dirty = false;
    }

    private sealed record PartValues(string Name, string Mark, string Material);
    private sealed record PartEdit(LegacyPart Part, PartValues Before, PartValues After);

    private async void SaveDocument(object sender, RoutedEventArgs e)
    {
        if (operation == null && legacyDocument != null && legacyPath != null && dirty)
            await SaveToPathAsync(legacyDocument, legacyPath);
    }

    private async void SaveEdited(object sender, RoutedEventArgs e)
    {
        if (operation != null || legacyDocument == null || legacyPath == null) return;
        var dialog = new SaveFileDialog
        {
            Filter = "CCS documents|*.ccs", DefaultExt = "ccs",
            FileName = Path.GetFileNameWithoutExtension(legacyPath) + "_edited.ccs"
        };
        if (dialog.ShowDialog(this) == true) await SaveToPathAsync(legacyDocument, dialog.FileName);
    }

    private Task SaveToPathAsync(LegacyDocument document, string path) =>
        RunAsync("Saving CCS document…", async token =>
        {
            await document.SaveEditedAsync(path, token);
            legacyPath = path;
            savedPosition = editPosition;
            dirty = false;
            if (Browser.Items.Count > 0 && Browser.Items[0] is TreeViewItem root)
                root.Header = Path.GetFileName(path);
            SetStatus($"Saved {Path.GetFileName(path)}.");
        });

    private void ToggleRightPane(object sender, RoutedEventArgs e)
    {
        bool show = RightPane.Visibility != Visibility.Visible;
        if (!show) paneWidth = RightPaneColumn.Width;
        RightPaneMenu.IsChecked = show;
        RightPaneButton.ToolTip = show ? "Hide right pane" : "Show right pane";
        RightPane.Visibility = PaneDivider.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        RightPaneColumn.MinWidth = show ? 200 : 0;
        RightPaneColumn.Width = show ? paneWidth : new GridLength(0);
        PaneDividerColumn.Width = new GridLength(show ? 5 : 0);
    }

    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void ToggleMaximizeWindow(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private async void ExportBom(object sender, RoutedEventArgs e)
    {
        if (operation != null || selectedModel == null) return;
        var model = selectedModel;
        var dialog = new SaveFileDialog { Filter = "CSV files|*.csv", DefaultExt = "csv", FileName = "PartList.csv" };
        if (dialog.ShowDialog(this) != true) return;
        await RunAsync("Exporting part list…", async token =>
        {
            await LegacyDocument.ExportPartListAsync(dialog.FileName, model, token);
            SetStatus($"Exported {model.Parts.Length} part rows.");
        });
    }

    private async Task SaveCopyAsync()
    {
        if (operation != null || legacyDocument == null || legacyPath == null) return;
        var document = legacyDocument;
        var originalPath = legacyPath;
        var dialog = new SaveFileDialog
        {
            Filter = "CCS documents|*.ccs", DefaultExt = "ccs",
            FileName = Path.GetFileNameWithoutExtension(originalPath) + "_copy.ccs"
        };
        if (dialog.ShowDialog(this) != true) return;
        if (Path.GetFullPath(dialog.FileName).Equals(Path.GetFullPath(originalPath), StringComparison.OrdinalIgnoreCase))
        {
            SetStatus("Choose a different path for the CCS copy.");
            return;
        }
        await RunAsync("Saving CCS copy…", async token =>
        {
            await document.SaveCopyAsync(dialog.FileName, token);
            SetStatus($"Saved CCS copy: {Path.GetFileName(dialog.FileName)}");
        });
    }

    private async Task OpenAsync()
    {
        if (operation != null) return;
        var dialog = new OpenFileDialog { Filter = "STEP files|*.step;*.stp;*.ste" };
        if (dialog.ShowDialog(this) != true || !CanDiscard()) return;

        await RunAsync("Opening STEP with SolidCraft…", async token =>
        {
            string? folder = CreateTempFolder();
            try
            {
                var staged = Path.Combine(folder, "source.step");
                var obj = Path.Combine(folder, "preview.obj");
                await StageAsync(dialog.FileName, staged, token);
                var diagnostics = await SolidCraft.ConvertAsync(staged, obj, token);
                if (new FileInfo(obj).Length > 250_000_000)
                    throw new InvalidDataException("The generated mesh exceeds the preview size limit.");
                var previews = await Task.Run(() =>
                {
                    var decoded = ObjMesh.Read(obj, token);
                    return decoded.Groups.Select(group =>
                    {
                        token.ThrowIfCancellationRequested();
                        return (group.Name, Mesh: ViewportMesh.From(group.Mesh));
                    }).ToArray();
                }, token);
                token.ThrowIfCancellationRequested();
                DeleteTemp(modelFolder);
                modelFolder = folder;
                legacyDocument = null;
                legacyPath = null;
                selectedModel = null;
                selectedPart = null;
                ResetEditHistory();
                folder = null;
                sourceName = Path.GetFileName(dialog.FileName);
                Browser.Items.Clear();
                legacyNodes.Clear();
                SetScene(previews.Select(group =>
                    new SceneObject(group.Name, new GeometryModel3D { Geometry = group.Mesh })));
                var fileNode = new TreeViewItem { Header = sourceName, IsExpanded = true };
                fileNode.Selected += (_, e) =>
                {
                    if (!syncingBrowser && ReferenceEquals(e.OriginalSource, fileNode)) SelectSceneSingle(null);
                };
                foreach (var entry in scene)
                {
                    var node = new TreeViewItem { Header = entry.Name };
                    node.Selected += (_, _) => { if (!syncingBrowser) SelectSceneSingle(entry); };
                    fileNode.Items.Add(node);
                    stepNodes.Add(entry, node);
                }
                Browser.Items.Add(fileNode);
                fileNode.IsSelected = true;
                UpdateSelection();
                ReportResult($"Opened {sourceName}.", diagnostics);
            }
            finally { DeleteTemp(folder); }
        });
    }

    private async Task ExportAsync()
    {
        if (operation != null || modelFolder == null) return;
        var input = Path.Combine(modelFolder, "source.step");
        var dialog = new SaveFileDialog
        {
            Filter = "STEP files|*.step;*.stp",
            DefaultExt = "step",
            FileName = Path.GetFileNameWithoutExtension(sourceName) + "_export.step",
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        await RunAsync("Exporting STEP with SolidCraft…", async token =>
        {
            var target = dialog.FileName;
            var temporary = Path.Combine(Path.GetDirectoryName(target)!, $".ccs-{Guid.NewGuid():N}.step");
            try
            {
                var diagnostics = await SolidCraft.ConvertAsync(input, temporary, token);
                token.ThrowIfCancellationRequested();
                if (!string.IsNullOrWhiteSpace(diagnostics))
                    throw new IOException($"SolidCraft reported diagnostics. Export was withheld. {diagnostics}");
                File.Move(temporary, target, overwrite: true);
                ReportResult($"Exported {Path.GetFileName(target)}.", "");
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        });
    }

    private async Task RunAsync(string message, Func<CancellationToken, Task> work)
    {
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        UpdateActions();
        OpenButton.IsEnabled = false;
        OpenCcsButton.IsEnabled = false;
        SaveCopyButton.IsEnabled = false;
        ExportButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        SetStatus(message);
        try { await work(cancellation.Token); }
        catch (OperationCanceledException) { SetStatus("Operation cancelled."); }
        catch (Exception error)
        {
            SetStatus(error.Message);
            MessageBox.Show(this, error.Message, "CCS", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            operation = null;
            UpdateActions();
            OpenButton.IsEnabled = true;
            OpenCcsButton.IsEnabled = true;
            SaveCopyButton.IsEnabled = legacyDocument != null;
            ExportButton.IsEnabled = modelFolder != null;
            CancelButton.IsEnabled = false;
        }
    }

    private static async Task StageAsync(string input, string output, CancellationToken cancellation)
    {
        await using var source = File.OpenRead(input);
        if (source.Length is < 1 or > 64_000_000)
            throw new InvalidDataException("STEP input must contain 1 to 64,000,000 bytes.");
        await using var destination = File.Create(output);
        await source.CopyToAsync(destination, cancellation);
    }

    private static string CreateTempFolder() => Directory.CreateTempSubdirectory("CCS-").FullName;

    private static void DeleteTemp(string? folder)
    {
        if (folder == null) return;
        try { Directory.Delete(folder, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private void ReportResult(string message, string diagnostics)
    {
        SetStatus(message);
        if (string.IsNullOrWhiteSpace(diagnostics)) return;
        SetStatus(message + " SolidCraft reported warnings. Review the preview against the source.");
        MessageBox.Show(this, diagnostics, "SolidCraft diagnostics", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void SetStatus(string message)
    {
        Status.Text = message;
        Status.ToolTip = message;
    }

    private void CancelOperation(object sender, RoutedEventArgs e) => operation?.Cancel();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (operation != null)
        {
            operation.Cancel();
            SetStatus("Cancelling the operation. Close CCS again when it has stopped.");
            e.Cancel = true;
            return;
        }
        if (!CanDiscard()) { e.Cancel = true; return; }
        viewAnimation?.Stop();
        projectServer?.Dispose();
        DeleteTemp(modelFolder);
    }

    private async void RunCommand(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var command = Command.Text.Trim().ToUpperInvariant();
        Command.Clear();
        switch (command)
        {
            case "OPENCCS": await OpenCcsAsync(); break;
            case "SAVECCSCOPY": await SaveCopyAsync(); break;
            case "OPENSTEP": await OpenAsync(); break;
            case "EXPORTSTEP": await ExportAsync(); break;
            case "F":
            case "FIT": Fit(); break;
            case "VI":
            case "ISO": IsoView(sender, e); break;
            case "VT":
            case "TOP": TopView(sender, e); break;
            case "VF":
            case "FRONT": FrontView(sender, e); break;
            case "VR":
            case "RIGHT": RightView(sender, e); break;
            case "GRID":
                GridToggle.IsChecked = GridToggle.IsChecked != true;
                UpdateCamera();
                break;
            case "BOTTOM": BottomView(sender, e); break;
            case "BACK": BackView(sender, e); break;
            case "LEFT": LeftView(sender, e); break;
            case "CANCEL": operation?.Cancel(); break;
            default: SetStatus("Commands: OPENCCS, SAVECCSCOPY, OPENSTEP, EXPORTSTEP, FIT, ISO, TOP, BOTTOM, FRONT, BACK, LEFT, RIGHT, GRID, CANCEL."); break;
        }
    }

    private void FitView(object sender, RoutedEventArgs e) => Fit();

    private void IsoView(object sender, RoutedEventArgs e) => SetView("ISO", Math.PI / 4, Math.Atan(1 / Math.Sqrt(2)));
    private void TopView(object sender, RoutedEventArgs e) => SetView("TOP", -Math.PI / 2, Math.PI / 2);
    private void FrontView(object sender, RoutedEventArgs e) => SetView("FRONT", -Math.PI / 2, 0);
    private void RightView(object sender, RoutedEventArgs e) => SetView("RIGHT", 0, 0);
    private void BottomView(object sender, RoutedEventArgs e) => SetView("BOTTOM", -Math.PI / 2, -Math.PI / 2);
    private void BackView(object sender, RoutedEventArgs e) => SetView("BACK", Math.PI / 2, 0);
    private void LeftView(object sender, RoutedEventArgs e) => SetView("LEFT", Math.PI, 0);

    private void CornerView(object sender, RoutedEventArgs e)
    {
        var values = ((string)((MenuItem)sender).Tag).Split(',');
        SetView(new Vector3D(int.Parse(values[0], CultureInfo.InvariantCulture),
            int.Parse(values[1], CultureInfo.InvariantCulture), int.Parse(values[2], CultureInfo.InvariantCulture)));
    }

    private void SetView(Vector3D direction)
    {
        var labels = new List<string>();
        if (direction.Z != 0) labels.Add(direction.Z > 0 ? "TOP" : "BOTTOM");
        if (direction.Y != 0) labels.Add(direction.Y > 0 ? "BACK" : "FRONT");
        if (direction.X != 0) labels.Add(direction.X > 0 ? "RIGHT" : "LEFT");
        var horizontal = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
        var azimuth = horizontal == 0 ? -Math.PI / 2 : Math.Atan2(direction.Y, direction.X);
        SetView(string.Join(" ", labels), azimuth, Math.Atan2(direction.Z, horizontal));
    }

    private void ToggleGrid(object sender, RoutedEventArgs e) => UpdateCamera();

    private void SetView(string name, double azimuth, double elevation, double targetRoll = 0)
    {
        viewAnimation?.Stop();
        ViewMenu.ToolTip = $"Model Views · {name}";
        var initialYaw = yaw;
        var initialPitch = pitch;
        var initialRoll = roll;
        var deltaRoll = Math.IEEERemainder(targetRoll - roll, 2 * Math.PI);
        var deltaYaw = Math.IEEERemainder(azimuth - yaw, 2 * Math.PI);
        if (Math.Abs(deltaYaw) < 1e-6 && Math.Abs(elevation - pitch) < 1e-6 && Math.Abs(deltaRoll) < 1e-6) return;
        var clock = Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        viewAnimation = timer;
        timer.Tick += (_, _) =>
        {
            var t = Math.Min(1, clock.Elapsed.TotalMilliseconds / 220);
            var amount = t * t * (3 - 2 * t);
            yaw = initialYaw + deltaYaw * amount;
            pitch = initialPitch + (elevation - initialPitch) * amount;
            roll = initialRoll + deltaRoll * amount;
            UpdateCamera();
            if (t >= 1) timer.Stop();
        };
        timer.Start();
    }

    private void OrbitBy(Vector delta)
    {
        viewAnimation?.Stop();
        yaw -= delta.X * 0.01;
        pitch = Math.Clamp(pitch + delta.Y * 0.01, -Math.PI / 2, Math.PI / 2);
        ViewMenu.ToolTip = "Model Views · 3D";
        UpdateCamera();
    }

    private void RollLeft(object sender, RoutedEventArgs e) => RotateView(-Math.PI / 2);
    private void RollRight(object sender, RoutedEventArgs e) => RotateView(Math.PI / 2);

    private void RotateView(double amount) =>
        SetView("Rotated", yaw, pitch, Math.IEEERemainder(roll + amount, 2 * Math.PI));

    private void OrbitHeading(double delta)
    {
        viewAnimation?.Stop();
        yaw -= delta;
        ViewMenu.ToolTip = "Model Views · 3D";
        UpdateCamera();
    }

    private void Fit()
    {
        viewAnimation?.Stop();
        pan = default;
        var diagonal = bounds.IsEmpty ? 850 : new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ).Length;
        Camera.Width = Math.Max(1, diagonal * 1.18 * Math.Max(1, Canvas.ActualWidth / Math.Max(1, Canvas.ActualHeight)));
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        var center = bounds.IsEmpty ? new Point3D() :
            new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
        center += pan;
        var outward = new Vector3D(Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch));
        var up = new Vector3D(-Math.Cos(yaw) * Math.Sin(pitch), -Math.Sin(yaw) * Math.Sin(pitch), Math.Cos(pitch));
        var horizontal = Vector3D.CrossProduct(up, outward);
        up = up * Math.Cos(roll) + horizontal * Math.Sin(roll);
        var right = Vector3D.CrossProduct(up, outward);
        var distance = bounds.IsEmpty ? 2000 : Math.Max(10, new Vector3D(bounds.SizeX, bounds.SizeY, bounds.SizeZ).Length * 2);
        Camera.Position = center + outward * distance;
        Camera.LookDirection = -outward;
        Camera.UpDirection = up;
        CanvasGrid.SetView(center, right, up, Camera.Width, GridToggle.IsChecked == true);
        ViewCube.SetOrientation(outward, right, up);
        Compass.SetHeading(yaw);
        var faceView = Math.Max(Math.Abs(outward.X), Math.Max(Math.Abs(outward.Y), Math.Abs(outward.Z))) > 0.999;
        RotateControls.Visibility = faceView ? Visibility.Visible : Visibility.Hidden;
    }

    private void Zoom(object sender, MouseWheelEventArgs e)
    {
        Camera.Width = Math.Clamp(Camera.Width * Math.Pow(0.85, e.Delta / 120.0), 0.001, 1e12);
        UpdateCamera();
        e.Handled = true;
    }

    private void StartDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Middle)) return;
        if (e.ChangedButton == MouseButton.Left && operation != null) return;
        InputSurface.Focus();
        viewAnimation?.Stop();
        var position = e.GetPosition(InputSurface);
        if (e.ChangedButton == MouseButton.Left && windowAnchor is { } anchor)
        {
            ClearSelectionWindow();
            SelectAt(anchor, position, RemoveFromSelection());
            e.Handled = true;
            return;
        }
        if (e.ChangedButton == MouseButton.Middle && e.ClickCount == 2)
        {
            Fit();
            e.Handled = true;
            return;
        }
        if (dragStart != null || !InputSurface.CaptureMouse()) return;
        dragStart = position;
        dragButton = e.ChangedButton;
        if (dragButton == MouseButton.Left) StartLasso(position);
        e.Handled = true;
    }

    private void Drag(object sender, MouseEventArgs e)
    {
        var position = e.GetPosition(InputSurface);
        if (dragStart is not Point start)
        {
            if (windowAnchor is { } anchor) DrawSelectionBox(anchor, position);
            return;
        }
        if (dragButton == MouseButton.Left)
        {
            UpdateLasso(start, position);
            return;
        }
        var delta = position - start;
        dragStart = position;
        if (!RemoveFromSelection())
        {
            var up = Camera.UpDirection;
            var right = Vector3D.CrossProduct(Camera.LookDirection, up);
            var worldPerPixel = Camera.Width / Math.Max(1, InputSurface.ActualWidth);
            pan += (-delta.X * right + delta.Y * up) * worldPerPixel;
            UpdateCamera();
        }
        else OrbitBy(delta);
    }

    private void EndDrag(object sender, MouseButtonEventArgs e)
    {
        if (dragStart is not Point start || e.ChangedButton != dragButton) return;
        var end = e.GetPosition(InputSurface);
        var left = e.ChangedButton == MouseButton.Left;
        if (left) UpdateLasso(start, end);
        var trace = left && currentLassoMode.HasValue ? lassoPoints.Append(end).ToArray() : null;
        var mode = currentLassoMode;
        InputSurface.ReleaseMouseCapture();
        if (left)
        {
            if (trace != null && mode is { } active)
            {
                if (active == LassoMode.Fence || trace.Distinct().Count() > 2)
                    SelectLasso(new ViewportLasso(trace, active), RemoveFromSelection());
                else
                    SelectAt(start, end, RemoveFromSelection());
            }
            else if (HitObject(end) is { } hit)
            {
                ApplySelection([hit], RemoveFromSelection());
            }
            else
            {
                windowAnchor = end;
                SetStatus("Select the opposite corner of the selection window.");
            }
        }
        e.Handled = true;
    }

    private void LostDrag(object sender, MouseEventArgs e)
    {
        dragStart = null;
        ResetLasso();
        if (windowAnchor == null) SelectionBox.Visibility = Visibility.Collapsed;
    }

    private void ClearSelectionWindow()
    {
        windowAnchor = null;
        SelectionBox.Visibility = Visibility.Collapsed;
    }

    private static bool RemoveFromSelection() => (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

    private static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    public sealed record ModelProperty(string Name, string Value);
}

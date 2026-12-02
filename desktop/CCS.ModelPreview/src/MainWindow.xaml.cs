using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Microsoft.Win32;

namespace CCS;

public partial class MainWindow : Window
{
    private CancellationTokenSource? operation;
    private string? modelFolder;
    private LegacyDocument? legacyDocument;
    private string? legacyPath;
    private string? sourceName;
    private Rect3D bounds = Rect3D.Empty;
    private Point? orbitStart;
    private double yaw = Math.PI / 4;
    private double pitch = Math.PI / 6;

    public MainWindow()
    {
        InitializeComponent();
        Canvas.SizeChanged += (_, _) => Fit();
    }

    private async void OpenStep(object sender, RoutedEventArgs e) => await OpenAsync();
    private async void ExportStep(object sender, RoutedEventArgs e) => await ExportAsync();

    private async void OpenCcs(object sender, RoutedEventArgs e) => await OpenCcsAsync();
    private async void SaveCopy(object sender, RoutedEventArgs e) => await SaveCopyAsync();

    private async Task OpenCcsAsync()
    {
        if (operation != null) return;
        var dialog = new OpenFileDialog { Filter = "CCS documents|*.ccs" };
        if (dialog.ShowDialog(this) != true) return;
        await RunAsync("Opening CCS document…", async token =>
        {
            var document = await Task.Run(() => LegacyDocument.Open(dialog.FileName, token), token);
            token.ThrowIfCancellationRequested();
            DeleteTemp(modelFolder);
            modelFolder = null;
            legacyDocument = document;
            legacyPath = dialog.FileName;
            Browser.Items.Clear();
            var documentNode = new TreeViewItem { Header = Path.GetFileName(legacyPath), IsExpanded = true };
            Browser.Items.Add(documentNode);
            TreeViewItem? active = null;
            foreach (var model in document.Models)
            {
                var modelNode = new TreeViewItem { Header = model.Name, IsExpanded = true };
                modelNode.Selected += (_, e) =>
                {
                    if (!ReferenceEquals(e.OriginalSource, modelNode)) return;
                    ShowLegacyModel(model, null);
                };
                foreach (var part in model.Parts)
                {
                    var partNode = new TreeViewItem { Header = part.Mesh == null ? part.Name + " (no preview)" : part.Name };
                    partNode.Selected += (_, _) => ShowLegacyModel(model, part);
                    modelNode.Items.Add(partNode);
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
        var group = new Model3DGroup();
        var standard = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(73, 118, 156)));
        var highlight = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(225, 145, 46)));
        foreach (var part in model.Parts)
        {
            if (part.Mesh == null) continue;
            var material = ReferenceEquals(part, selected) ? highlight : standard;
            group.Children.Add(new GeometryModel3D(part.Mesh, material) { BackMaterial = material });
        }
        ModelVisual.Content = group;
        bounds = group.Bounds;
        var shown = group.Children.Count;
        Properties.ItemsSource = selected == null
            ? new[] { new ModelProperty("Model", model.Name), new ModelProperty("Parts", model.Parts.Length.ToString()), new ModelProperty("With preview", shown.ToString()) }
            : new[] { new ModelProperty("Part", selected.Name), new ModelProperty("Kind", selected.Kind),
                new ModelProperty("Mark", selected.Mark), new ModelProperty("Material", selected.Material),
                new ModelProperty("Preview", selected.Mesh == null ? "Unsupported or absent" : "Available") };
        Fit();
        SetStatus($"CCS read-only · {shown}/{model.Parts.Length} parts shown · {model.Name}");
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
        if (dialog.ShowDialog(this) != true) return;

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
                var result = await Task.Run(() => ObjMesh.Read(obj, token), token);
                token.ThrowIfCancellationRequested();
                var material = new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(73, 118, 156)));
                ModelVisual.Content = new GeometryModel3D(result.Mesh, material) { BackMaterial = material };
                bounds = result.Mesh.Bounds;
                DeleteTemp(modelFolder);
                modelFolder = folder;
                legacyDocument = null;
                legacyPath = null;
                folder = null;
                sourceName = Path.GetFileName(dialog.FileName);
                Browser.Items.Clear();
                Browser.Items.Add(new TreeViewItem { Header = sourceName, IsSelected = true });
                Properties.ItemsSource = new[]
                {
                    new ModelProperty("Engine", "SolidCraft"),
                    new ModelProperty("OBJ objects", result.ObjectCount.ToString("N0")),
                    new ModelProperty("Preview triangles", (result.Mesh.TriangleIndices.Count / 3).ToString("N0")),
                    new ModelProperty("Preview width", Format(bounds.SizeX)),
                    new ModelProperty("Preview depth", Format(bounds.SizeY)),
                    new ModelProperty("Preview height", Format(bounds.SizeZ))
                };
                Fit();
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

    private async void InspectPdf(object sender, RoutedEventArgs e) => await InspectPdfAsync();

    private async Task InspectPdfAsync()
    {
        if (operation != null) return;
        var dialog = new OpenFileDialog { Filter = "PDF drawings|*.pdf" };
        if (dialog.ShowDialog(this) != true) return;

        await RunAsync("Inspecting PDF with PdfCraft…", async token =>
        {
            var result = await SolidCraft.RunAsync("pdfcraft-cli", ["info", dialog.FileName], token);
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(result.Output))
                throw new InvalidDataException("PdfCraft returned no inspection results.");
            var report = new Window
            {
                Owner = this,
                Title = $"PDF inspection — {Path.GetFileName(dialog.FileName)}",
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Width = 720,
                Height = 520,
                Content = new TextBox
                {
                    Text = result.Output + (result.Diagnostics.Length == 0 ? "" : "\n\nDiagnostics\n" + result.Diagnostics),
                    IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Margin = new Thickness(12)
                }
            };
            report.ShowDialog();
            SetStatus($"Inspected PDF structure: {Path.GetFileName(dialog.FileName)}");
        });
    }

    private async Task RunAsync(string message, Func<CancellationToken, Task> work)
    {
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        OpenButton.IsEnabled = false;
        OpenCcsButton.IsEnabled = false;
        InspectPdfButton.IsEnabled = false;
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
            OpenButton.IsEnabled = true;
            OpenCcsButton.IsEnabled = true;
            InspectPdfButton.IsEnabled = true;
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
        DeleteTemp(modelFolder);
    }

    private async void RunCommand(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        var command = Command.Text.Trim().ToUpperInvariant();
        Command.Clear();
        switch (command)
        {
            case "CHECKPDF": await InspectPdfAsync(); break;
            case "OPENCCS": await OpenCcsAsync(); break;
            case "SAVECCSCOPY": await SaveCopyAsync(); break;
            case "OPENSTEP": await OpenAsync(); break;
            case "EXPORTSTEP": await ExportAsync(); break;
            case "FIT": Fit(); break;
            case "ISO": IsoView(sender, e); break;
            case "TOP": TopView(sender, e); break;
            case "CANCEL": operation?.Cancel(); break;
            default: SetStatus("Commands: CHECKPDF, OPENCCS, SAVECCSCOPY, OPENSTEP, EXPORTSTEP, FIT, ISO, TOP, CANCEL."); break;
        }
    }

    private void FitView(object sender, RoutedEventArgs e) => Fit();

    private void IsoView(object sender, RoutedEventArgs e)
    {
        yaw = Math.PI / 4;
        pitch = Math.PI / 6;
        Fit();
    }

    private void TopView(object sender, RoutedEventArgs e)
    {
        yaw = -Math.PI / 2;
        pitch = Math.PI / 2;
        Fit();
    }

    private void Fit()
    {
        if (bounds.IsEmpty) return;
        var size = bounds.Size;
        var diagonal = new Vector3D(size.X, size.Y, size.Z).Length;
        Camera.Width = Math.Max(1, diagonal * 1.18 * Math.Max(1, Canvas.ActualWidth / Math.Max(1, Canvas.ActualHeight)));
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        if (bounds.IsEmpty) return;
        var center = new Point3D(bounds.X + bounds.SizeX / 2, bounds.Y + bounds.SizeY / 2, bounds.Z + bounds.SizeZ / 2);
        var outward = new Vector3D(Math.Cos(yaw) * Math.Cos(pitch), Math.Sin(yaw) * Math.Cos(pitch), Math.Sin(pitch));
        var size = bounds.Size;
        var distance = Math.Max(10, new Vector3D(size.X, size.Y, size.Z).Length * 2);
        Camera.Position = center + outward * distance;
        Camera.LookDirection = -outward;
        Camera.UpDirection = new Vector3D(-Math.Cos(yaw) * Math.Sin(pitch), -Math.Sin(yaw) * Math.Sin(pitch), Math.Cos(pitch));
    }

    private void Zoom(object sender, MouseWheelEventArgs e)
    {
        if (bounds.IsEmpty) return;
        Camera.Width = Math.Clamp(Camera.Width * Math.Pow(0.85, e.Delta / 120.0), 0.001, 1e12);
    }

    private void StartOrbit(object sender, MouseButtonEventArgs e)
    {
        if (!bounds.IsEmpty && Canvas.CaptureMouse()) orbitStart = e.GetPosition(Canvas);
    }

    private void Orbit(object sender, MouseEventArgs e)
    {
        if (orbitStart is not Point start) return;
        var position = e.GetPosition(Canvas);
        yaw -= (position.X - start.X) * 0.01;
        pitch = Math.Clamp(pitch + (position.Y - start.Y) * 0.01, -Math.PI / 2, Math.PI / 2);
        orbitStart = position;
        UpdateCamera();
    }

    private void EndOrbit(object sender, MouseButtonEventArgs e) => Canvas.ReleaseMouseCapture();
    private void LostOrbit(object sender, MouseEventArgs e) => orbitStart = null;

    private static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    public sealed record ModelProperty(string Name, string Value);
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CCS.Model;
using CCS.Viewport;

namespace CCS;

public partial class MainWindow
{
    private sealed record SceneObject(string Name, GeometryModel3D Geometry, LegacyPart? Part = null);

    private const double SelectionDragThreshold = 4;
    private readonly List<Point> lassoPoints = [];
    private LassoMode? currentLassoMode;
    private Point lassoEnd;

    private enum ModelStyle { Shaded, Grayscale, XRay }

    private static readonly Material Shaded = MaterialFor(Color.FromRgb(73, 118, 156));
    private static readonly Material Grayscale = MaterialFor(Color.FromRgb(172, 176, 181));
    private static readonly Material XRay = MaterialFor(Color.FromArgb(100, 91, 165, 204));
    private static readonly Material Highlighted = MaterialFor(Color.FromRgb(244, 168, 55));
    private static readonly Brush WindowFill = ColorFor(Color.FromArgb(38, 65, 145, 237));
    private static readonly Brush WindowBorder = ColorFor(Color.FromRgb(94, 168, 255));
    private static readonly Brush CrossingFill = ColorFor(Color.FromArgb(48, 70, 183, 107));
    private static readonly Brush CrossingBorder = ColorFor(Color.FromRgb(105, 221, 143));
    private static readonly DoubleCollection CrossingDash = new() { 4, 3 };

    private readonly List<SceneObject> scene = [];
    private readonly HashSet<SceneObject> selection = [];
    private readonly Dictionary<LegacyPart, TreeViewItem> legacyNodes = [];
    private readonly Dictionary<SceneObject, TreeViewItem> stepNodes = [];
    private bool syncingBrowser;
    private ModelStyle modelStyle;

    private static Brush ColorFor(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Material MaterialFor(Color color)
    {
        var material = new DiffuseMaterial(ColorFor(color));
        material.Freeze();
        return material;
    }

    private void SetScene(IEnumerable<SceneObject> objects)
    {
        selection.Clear();
        stepNodes.Clear();
        scene.Clear();
        scene.AddRange(objects);
        var group = new Model3DGroup();
        foreach (var entry in scene) group.Children.Add(entry.Geometry);
        ModelVisual.Content = group;
        PaintScene();
        bounds = group.Bounds;
        Fit();
    }

    private void ChangeVisualStyle(object sender, RoutedEventArgs e)
    {
        var name = (string)((MenuItem)sender).Header;
        modelStyle = name switch
        {
            "Grayscale" => ModelStyle.Grayscale,
            "X-Ray" => ModelStyle.XRay,
            _ => ModelStyle.Shaded
        };
        VisualStyleMenu.ToolTip = $"Visual Style · {name}";
        PaintScene();
    }

    private void PaintScene()
    {
        var style = modelStyle switch
        {
            ModelStyle.Grayscale => Grayscale,
            ModelStyle.XRay => XRay,
            _ => Shaded
        };
        foreach (var entry in scene)
        {
            var material = selection.Contains(entry) ? Highlighted : style;
            entry.Geometry.Material = material;
            entry.Geometry.BackMaterial = material;
        }
    }

    private void SelectSceneSingle(SceneObject? entry, LegacyPart? partWithoutMesh = null)
    {
        selection.Clear();
        if (entry != null) selection.Add(entry);
        UpdateSelection(partWithoutMesh);
    }

    private void UpdateSelection(LegacyPart? partWithoutMesh = null)
    {
        PaintScene();
        var one = selection.Count == 1 ? selection.First() : null;
        selectedPart = one?.Part ?? partWithoutMesh;
        UpdateActions();
        if (selectedPart is { } part)
        {
            Properties.ItemsSource = new[]
            {
                new ModelProperty("Part", part.Name), new ModelProperty("Kind", part.Kind),
                new ModelProperty("Mark", part.Mark), new ModelProperty("Material", part.Material),
                new ModelProperty("Preview", part.Mesh == null ? "Unsupported or absent" : "Available")
            };
        }
        else if (one != null)
        {
            Properties.ItemsSource = new[]
            {
                new ModelProperty("Object", one.Name),
                new ModelProperty("Preview triangles", (((MeshGeometry3D)one.Geometry.Geometry).TriangleIndices.Count / 3).ToString("N0"))
            };
        }
        else if (selectedModel is { } model)
        {
            Properties.ItemsSource = new[]
            {
                new ModelProperty("Model", model.Name), new ModelProperty("Parts", model.Parts.Length.ToString()),
                new ModelProperty("With preview", scene.Count.ToString()), new ModelProperty("Selected", selection.Count.ToString())
            };
        }
        else if (sourceName != null)
        {
            Properties.ItemsSource = new[]
            {
                new ModelProperty("Model", sourceName), new ModelProperty("Engine", "SolidCraft"),
                new ModelProperty("Preview objects", scene.Count.ToString()),
                new ModelProperty("Preview triangles", scene.Sum(o => ((MeshGeometry3D)o.Geometry.Geometry).TriangleIndices.Count / 3).ToString("N0")),
                new ModelProperty("Selected", selection.Count.ToString())
            };
        }
        SetStatus(selection.Count == 1 ? $"Selected {one!.Part?.Name ?? one.Name}." : $"{selection.Count} objects selected.");
    }

    private void StartLasso(Point start)
    {
        ResetLasso();
        lassoPoints.Add(start);
        lassoEnd = start;
    }

    private void UpdateLasso(Point start, Point end)
    {
        if (currentLassoMode == null)
        {
            if ((end - start).Length < SelectionDragThreshold) return;
            currentLassoMode = end.X < start.X ? LassoMode.Crossing : LassoMode.Window;
            SetStatus($"{currentLassoMode} lasso · Space changes mode.");
        }

        if ((end - lassoPoints[^1]).Length >= 3) lassoPoints.Add(end);
        lassoEnd = end;
        PaintLasso();
    }

    private void PaintLasso()
    {
        if (currentLassoMode is not { } mode) return;
        var region = new ViewportLasso(lassoPoints.Append(lassoEnd), mode);
        LassoOutline.Data = region.Outline;
        LassoOutline.Fill = mode switch
        {
            LassoMode.Window => WindowFill,
            LassoMode.Crossing => CrossingFill,
            _ => null
        };
        LassoOutline.Stroke = mode == LassoMode.Window ? WindowBorder : CrossingBorder;
        LassoOutline.StrokeDashArray = mode == LassoMode.Window ? null : CrossingDash;
        LassoOutline.Visibility = Visibility.Visible;
    }

    private void ResetLasso()
    {
        currentLassoMode = null;
        lassoPoints.Clear();
        LassoOutline.Data = null;
        LassoOutline.Visibility = Visibility.Collapsed;
    }

    private void SelectLasso(ViewportLasso region, bool subtract)
    {
        var projected = new ProjectedMeshSelection(Camera, Canvas.RenderSize);
        ApplySelection(scene.Where(entry => entry.Geometry.Geometry is MeshGeometry3D mesh &&
            projected.Matches(mesh, region)), subtract);
    }

    private void DrawSelectionBox(Point start, Point end)
    {
        if ((end - start).Length < SelectionDragThreshold)
        {
            SelectionBox.Visibility = Visibility.Collapsed;
            return;
        }
        var area = new Rect(start, end);
        var crossing = end.X < start.X;
        SelectionBox.Margin = new Thickness(area.X, area.Y, 0, 0);
        SelectionBox.Width = area.Width;
        SelectionBox.Height = area.Height;
        SelectionBox.Fill = crossing ? CrossingFill : WindowFill;
        SelectionBox.Stroke = crossing ? CrossingBorder : WindowBorder;
        SelectionBox.StrokeDashArray = crossing ? CrossingDash : null;
        SelectionBox.Visibility = Visibility.Visible;
    }

    private void SelectAt(Point start, Point end, bool subtract)
    {
        var area = new Rect(start, end);
        var projected = new ProjectedMeshSelection(Camera, Canvas.RenderSize);
        ApplySelection(scene.Where(entry => entry.Geometry.Geometry is MeshGeometry3D mesh &&
            projected.Matches(mesh, area, end.X < start.X)), subtract);
    }

    private void ApplySelection(IEnumerable<SceneObject> matches, bool subtract)
    {
        if (subtract) selection.ExceptWith(matches);
        else selection.UnionWith(matches);
        UpdateSelection();
        SyncBrowserSelection();
    }

    private void SyncBrowserSelection()
    {
        syncingBrowser = true;
        try
        {
            TreeViewItem? desired = null;
            if (selection.Count == 1)
            {
                var entry = selection.First();
                desired = entry.Part == null ? stepNodes.GetValueOrDefault(entry)
                    : legacyNodes.GetValueOrDefault(entry.Part);
            }
            if (desired != null) desired.IsSelected = true;
            else if (Browser.SelectedItem is TreeViewItem previous) previous.IsSelected = false;
        }
        finally { syncingBrowser = false; }
    }

    private SceneObject? HitObject(Point position)
    {
        GeometryModel3D? model = null;
        double distance = double.PositiveInfinity;
        VisualTreeHelper.HitTest(Canvas, null, result =>
        {
            if (result is RayMeshGeometry3DHitTestResult ray &&
                ray.ModelHit is GeometryModel3D geometry && ray.DistanceToRayOrigin < distance)
            {
                distance = ray.DistanceToRayOrigin;
                model = geometry;
            }
            return HitTestResultBehavior.Continue;
        }, new PointHitTestParameters(position));
        if (model != null && scene.FirstOrDefault(entry => ReferenceEquals(entry.Geometry, model)) is { } hit)
            return hit;

        var projected = new ProjectedMeshSelection(Camera, Canvas.RenderSize);
        SceneObject? closest = null;
        foreach (var entry in scene)
        {
            if (entry.Geometry.Geometry is not MeshGeometry3D mesh) continue;
            if (projected.PickDistance(mesh, position) is not { } candidate || candidate >= distance) continue;
            closest = entry;
            distance = candidate;
        }
        return closest;
    }

    private void CancelSelection(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space && currentLassoMode is { } mode)
        {
            currentLassoMode = mode switch
            {
                LassoMode.Window => LassoMode.Crossing,
                LassoMode.Crossing => LassoMode.Fence,
                _ => LassoMode.Window
            };
            PaintLasso();
            SetStatus($"{currentLassoMode} lasso · Space changes mode.");
            e.Handled = true;
            return;
        }
        if (e.Key != Key.Escape || (selection.Count == 0 && selectedPart == null && dragStart == null && windowAnchor == null)) return;
        if (dragStart != null) InputSurface.ReleaseMouseCapture();
        ClearSelectionWindow();
        SelectSceneSingle(null);
        SyncBrowserSelection();
        e.Handled = true;
    }
}

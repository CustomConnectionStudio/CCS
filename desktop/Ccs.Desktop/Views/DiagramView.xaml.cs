using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace Ccs.Desktop.Views;

/// <summary>
/// Renders Mermaid text (from the engine) with the bundled, offline mermaid.min.js in WebView2.
/// </summary>
public partial class DiagramView : UserControl
{
    public static readonly DependencyProperty MermaidProperty = DependencyProperty.Register(
        nameof(Mermaid), typeof(string), typeof(DiagramView), new PropertyMetadata(null, (d, e) => _ = ((DiagramView)d).RenderAsync()));

    private Task? _init;
    private bool _ready;

    public DiagramView()
    {
        InitializeComponent();
        Loaded += (_, _) => _ = RenderAsync();
    }

    public string? Mermaid
    {
        get => (string?)GetValue(MermaidProperty);
        set => SetValue(MermaidProperty, value);
    }

    private Task InitAsync() => _init ??= InitCoreAsync();

    private async Task InitCoreAsync()
    {
        // user data under %LOCALAPPDATA% – the app folder may be read-only (Program Files, network share)
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CCS", "WebView2");
        var env = await CoreWebView2Environment.CreateAsync(null, data);
        await Web.EnsureCoreWebView2Async(env);
        Web.CoreWebView2.Settings.AreDevToolsEnabled = false;
        Web.CoreWebView2.Settings.IsStatusBarEnabled = false;
        Web.CoreWebView2.SetVirtualHostNameToFolderMapping(
            "ccs.diagram", Path.Combine(AppContext.BaseDirectory, "Diagram"), CoreWebView2HostResourceAccessKind.Allow);
        var loaded = new TaskCompletionSource();
        Web.CoreWebView2.NavigationCompleted += (_, _) => loaded.TrySetResult();
        Web.CoreWebView2.Navigate("https://ccs.diagram/diagram.html");
        await loaded.Task;
        _ready = true;
    }

    private async Task RenderAsync()
    {
        if (!IsLoaded) return;
        try
        {
            await InitAsync();
            if (!_ready) return;
            await Web.CoreWebView2.ExecuteScriptAsync($"render({JsonSerializer.Serialize(Mermaid ?? "")})");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Web.Visibility = Visibility.Collapsed;
            Fallback.Visibility = Visibility.Visible;
            Fallback.Text = "Diagrams need the Microsoft Edge WebView2 Runtime (built into Windows 10/11). Install it from https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        }
    }
}

// The floating orb: our frog, drawn by shared/orb.html in a transparent WebView2.
using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Ribbit;

/// A borderless, transparent, always-on-top window that does not take focus.
class Floating : Window
{
    public Floating(double width, double height, bool focusable = false)
    {
        Width = width;
        Height = height;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = focusable;
        Focusable = focusable;
        SourceInitialized += (_, _) =>
        {
            var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            // Tool window (not in Alt+Tab), and no activation unless it takes text.
            var style = Native.GetWindowLongPtr(h, -20).ToInt64() | 0x80 | (focusable ? 0 : 0x08000000);
            Native.SetWindowLongPtr(h, -20, new IntPtr(style));
            Native.SetWindowDisplayAffinity(h, 0x11); // keep Ribbit out of its own screenshots
        };
    }

    public void ClickThrough(bool on)
    {
        var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (h == IntPtr.Zero) return;
        var style = Native.GetWindowLongPtr(h, -20).ToInt64();
        var next = on ? style | 0x20 : style & ~0x20L;
        if (next != style) Native.SetWindowLongPtr(h, -20, new IntPtr(next));
    }
}

class OrbWindow : Floating
{
    public const double Side = 156;
    readonly WebView2CompositionControl web = new() { DefaultBackgroundColor = System.Drawing.Color.Transparent };
    readonly TaskCompletionSource ready = new();
    bool loaded;
    string mood = "vilar";
    public Action Clicked;
    public Task Ready => ready.Task;

    public OrbWindow() : base(Side, Side)
    {
        var grid = new Grid();
        grid.Children.Add(web);
        // An almost invisible disc catches clicks and drags; the empty corners stay click-through.
        var disc = new Ellipse { Width = Side * 0.66, Height = Side * 0.66, Fill = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Cursor = Cursors.Hand };
        disc.MouseLeftButtonDown += (_, _) =>
        {
            var (left, top) = (Left, Top);
            DragMove();
            if (Math.Abs(Left - left) < 3 && Math.Abs(Top - top) < 3) { Script("poke()"); Clicked?.Invoke(); }
        };
        grid.Children.Add(disc);
        Content = grid;
        Loaded += async (_, _) => await Start();
    }

    async Task Start()
    {
        try
        {
            var data = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ribbit", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, data);
            await web.EnsureCoreWebView2Async(environment);
            web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            web.NavigationCompleted += (_, _) => { loaded = true; Script($"setState('{mood}')"); ready.TrySetResult(); };
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("orb.html");
            using var reader = new StreamReader(stream);
            web.NavigateToString(reader.ReadToEnd());
        }
        catch (Exception e)
        {
            ready.TrySetException(e);
        }
    }

    async void Script(string code)
    {
        if (loaded) await web.ExecuteScriptAsync(code);
    }

    public void SetMood(string value) { mood = value; Script($"setState('{value}')"); }
    public void Look(double dx, double dy) => Script($"setLook({(int)dx},{(int)dy})");

    /// Renders one settled frame of a state as PNG bytes.
    public async Task<byte[]> Render(string state, int pixels)
    {
        var json = await web.ExecuteScriptAsync($"snapshot('{state}',{pixels})");
        var url = JsonSerializer.Deserialize<string>(json) ?? throw new ControlError("Could not render the orb.");
        return Convert.FromBase64String(url[(url.IndexOf(',') + 1)..]);
    }
}

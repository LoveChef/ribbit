// The chat panel, the status pill and the click ripple.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using static Ribbit.Text;

namespace Ribbit;

static class Theme
{
    public static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));
    public static readonly Brush Night = Brush(248, 14, 16, 25), Pond = Brush(255, 107, 230, 143), White = Brush(255, 255, 255, 255),
        Soft = Brush(150, 255, 255, 255), Glass = Brush(22, 255, 255, 255), Line = Brush(40, 255, 255, 255), PondSoft = Brush(56, 107, 230, 143);

    public static TextBlock Label(string text, double size = 13.5, Brush brush = null, FontWeight? weight = null) => new()
    {
        Text = text, FontSize = size, Foreground = brush ?? White, FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
    };

    public static Border Card(UIElement child, Brush fill, double radius = 16, Thickness? padding = null) => new()
    {
        Child = child, Background = fill, CornerRadius = new CornerRadius(radius), Padding = padding ?? new Thickness(13, 9, 13, 9),
    };

    public static Button Button(string text, Action click, Brush fill = null, Brush ink = null, string help = null)
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
        border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        var button = new Button
        {
            Content = text, Background = fill ?? Glass, Foreground = ink ?? White, Padding = new Thickness(10, 5, 10, 5), MinWidth = 26, MinHeight = 26,
            Cursor = Cursors.Hand, ToolTip = help, Template = new ControlTemplate(typeof(Button)) { VisualTree = border },
        };
        if (help != null) System.Windows.Automation.AutomationProperties.SetName(button, help);
        button.Click += (_, _) => click();
        return button;
    }
}

class ChatWindow : Floating
{
    readonly App app;
    readonly Ellipse dot = new() { Width = 8, Height = 8, Fill = Theme.Pond, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock status = Theme.Label("", 12, Theme.Soft);
    readonly StackPanel lines = new() { Margin = new Thickness(16, 0, 16, 8) };
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly StackPanel setup = new() { Margin = new Thickness(16, 0, 16, 16) };
    readonly DockPanel conversation = new();
    public readonly TextBox Input = new()
    {
        Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Theme.White, CaretBrush = Theme.Pond,
        FontSize = 14, AcceptsReturn = false, TextWrapping = TextWrapping.Wrap, MaxHeight = 100, VerticalAlignment = VerticalAlignment.Center,
    };
    readonly TextBlock placeholder = Theme.Label(L("Ask Ribbit…", "Fråga Ribbit…"), 14, Theme.Soft);
    readonly PasswordBox keyBox = new() { Background = Theme.Glass, Foreground = Theme.White, CaretBrush = Theme.Pond, BorderBrush = Theme.Line, Padding = new Thickness(6) };
    Button send;

    public ChatWindow(App app) : base(380, 500, focusable: true)
    {
        this.app = app;
        var root = new DockPanel();
        var header = Header();
        DockPanel.SetDock(header, Dock.Top);
        root.Children.Add(header);
        var body = new Grid();
        body.Children.Add(conversation);
        body.Children.Add(setup);
        root.Children.Add(body);

        var composer = Composer();
        DockPanel.SetDock(composer, Dock.Bottom);
        conversation.Children.Add(composer);
        scroll.Content = lines;
        conversation.Children.Add(scroll);
        BuildSetup();

        Content = new Border { Child = root, Background = Theme.Night, CornerRadius = new CornerRadius(24), BorderBrush = Theme.Line, BorderThickness = new Thickness(1) };
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        KeyDown += (_, e) => { if (e.Key == Key.Escape && !app.Busy) Hide(); };
        Refresh();
    }

    FrameworkElement Header()
    {
        var row = new DockPanel { Margin = new Thickness(16, 14, 16, 12) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(Theme.Button("⚙", ShowMenu, help: L("Settings", "Inställningar")));
        var fresh = Theme.Button("✎", app.NewChat, help: L("New chat", "Ny chatt"));
        var close = Theme.Button("✕", Hide, help: L("Close", "Stäng"));
        fresh.Margin = close.Margin = new Thickness(6, 0, 0, 0);
        right.Children.Add(fresh);
        right.Children.Add(close);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        var name = Theme.Label("Ribbit", 15, weight: FontWeights.SemiBold);
        name.Margin = new Thickness(8, 0, 8, 0);
        name.VerticalAlignment = status.VerticalAlignment = VerticalAlignment.Center;
        left.Children.Add(dot);
        left.Children.Add(name);
        left.Children.Add(status);
        row.Children.Add(left);
        row.MouseLeftButtonDown += (_, _) => DragMove();
        row.Background = Brushes.Transparent;
        return row;
    }

    FrameworkElement Composer()
    {
        var row = new DockPanel();
        send = Theme.Button("↑", () => { if (app.Busy) app.Stop(); else app.Submit(); }, Theme.Pond, Theme.Night, L("Send", "Skicka"));
        var mic = Theme.Button("🎤", app.Talk, help: L("Talk (Windows voice typing)", "Prata (Windows röstinmatning)"));
        mic.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(send, Dock.Right);
        DockPanel.SetDock(mic, Dock.Right);
        row.Children.Add(send);
        row.Children.Add(mic);
        var field = new Grid();
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(3, 0, 0, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        field.Children.Add(placeholder);
        field.Children.Add(Input);
        row.Children.Add(field);
        Input.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; app.Submit(); } };
        Input.TextChanged += (_, _) =>
        {
            placeholder.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            app.Typed();
        };
        var card = Theme.Card(row, Theme.Glass, 22, new Thickness(14, 8, 8, 8));
        card.Margin = new Thickness(12);
        card.BorderBrush = Theme.Line;
        card.BorderThickness = new Thickness(1);
        return card;
    }

    void BuildSetup()
    {
        setup.Children.Add(Theme.Label(L("Set up Ribbit", "Kom igång med Ribbit"), 22, weight: FontWeights.SemiBold));
        var about = Theme.Label(L("Paste an Anthropic API key from platform.claude.com. It is encrypted for your Windows account and billed per use.",
                                  "Klistra in en API-nyckel från platform.claude.com. Den krypteras för ditt Windows-konto och betalas per användning."), 12, Theme.Soft);
        about.Margin = new Thickness(0, 10, 0, 10);
        setup.Children.Add(about);
        setup.Children.Add(keyBox);
        var save = Theme.Button(L("Save and continue", "Spara och fortsätt"), () => { app.SaveKey(keyBox.Password); keyBox.Clear(); }, Theme.Pond, Theme.Night);
        save.Margin = new Thickness(0, 12, 0, 12);
        setup.Children.Add(save);
        setup.Children.Add(Theme.Label(L("Screenshots and messages are sent to Anthropic with your key.", "Skärmbilder och meddelanden skickas till Anthropic med din nyckel."), 11, Theme.Soft));
        var privacy = Theme.Button(L("Privacy policy", "Integritetspolicy"), () => Open(PrivacyUrl));
        privacy.HorizontalAlignment = HorizontalAlignment.Left;
        privacy.Margin = new Thickness(0, 8, 0, 0);
        setup.Children.Add(privacy);
    }

    const string PrivacyUrl = "https://lovechef.github.io/ribbit/privacy.html";

    static void Open(string url) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    void ShowMenu()
    {
        var menu = new ContextMenu();
        MenuItem Item(string title, bool check, Action pick)
        {
            var item = new MenuItem { Header = title, IsChecked = check };
            item.Click += (_, _) => pick();
            menu.Items.Add(item);
            return item;
        }
        var p = app.Prefs;
        Item(L("Opus 5.6 (smartest)", "Opus 5.6 (smartast)"), p.Model == "claude-opus-5-6", () => { p.Model = "claude-opus-5-6"; p.Save(); });
        Item(L("Sonnet 5.6 (faster, cheaper)", "Sonnet 5.6 (snabbare, billigare)"), p.Model == "claude-sonnet-5-6", () => { p.Model = "claude-sonnet-5-6"; p.Save(); });
        menu.Items.Add(new Separator());
        foreach (var (id, title) in new[] { ("low", L("Fast", "Snabb")), ("medium", L("Balanced", "Normal")), ("high", L("Thorough", "Noggrann")) })
            Item(title, p.Effort == id, () => { p.Effort = id; p.Save(); });
        menu.Items.Add(new Separator());
        Item(L("API key…", "API-nyckel…"), false, () => { app.ShowSetup = true; Refresh(); });
        if (app.HasKey && !app.Busy) Item(L("Remove API key", "Ta bort API-nyckeln"), false, app.DeleteKey);
        menu.Items.Add(new Separator());
        Item(L("Report a problem or response…", "Rapportera ett problem eller svar…"), false, () => Open("https://github.com/LoveChef/ribbit/issues/new"));
        Item(L("Privacy policy", "Integritetspolicy"), false, () => Open(PrivacyUrl));
        menu.IsOpen = true;
    }

    public void Refresh()
    {
        var needsSetup = app.ShowSetup || !app.HasKey;
        setup.Visibility = needsSetup ? Visibility.Visible : Visibility.Collapsed;
        conversation.Visibility = needsSetup ? Visibility.Collapsed : Visibility.Visible;
        dot.Fill = app.Busy ? Brushes.Orange : Theme.Pond;
        status.Text = app.Busy ? app.Status : L("Ready", "Redo");
        send.Content = app.Busy ? "■" : "↑";

        lines.Children.Clear();
        if (app.Lines.Count == 0 && app.Pending == null)
        {
            var title = Theme.Label(L("What should I do?", "Vad ska jag göra?"), 22, weight: FontWeights.SemiBold);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.Margin = new Thickness(0, 70, 0, 18);
            lines.Children.Add(title);
            foreach (var s in new[] { L("What's on my screen?", "Vad finns på min skärm?"),
                                      L("Open Notepad and write a shopping list", "Öppna Anteckningar och skriv en inköpslista"),
                                      L("Turn on dark mode", "Slå på mörkt läge") })
            {
                var b = Theme.Button(s, () => { Input.Text = s; app.Submit(); });
                b.HorizontalAlignment = HorizontalAlignment.Center;
                b.Margin = new Thickness(0, 0, 0, 8);
                b.Padding = new Thickness(14, 6, 14, 6);
                lines.Children.Add(b);
            }
            var keys = Theme.Label(L("Ctrl+Alt+Space open · add Shift to talk · Esc Esc stop", "Ctrl+Alt+Mellanslag öppna · med Skift prata · Esc Esc stoppa"), 11, Theme.Soft);
            keys.HorizontalAlignment = HorizontalAlignment.Center;
            keys.Margin = new Thickness(0, 14, 0, 0);
            lines.Children.Add(keys);
        }
        foreach (var (text, mine) in app.Lines)
        {
            FrameworkElement view = Theme.Label(text.Replace("**", ""));
            if (mine)
            {
                view = Theme.Card(view, Theme.PondSoft);
                view.HorizontalAlignment = HorizontalAlignment.Right;
                view.MaxWidth = 290;
            }
            view.Margin = new Thickness(0, 0, 0, 12);
            lines.Children.Add(view);
        }
        if (app.Pending != null)
        {
            var box = new StackPanel();
            box.Children.Add(Theme.Label(L("Let Ribbit control your mouse and keyboard for this?", "Får Ribbit styra mus och tangentbord för det här?"), weight: FontWeights.SemiBold));
            var task = Theme.Label(app.Pending, brush: Theme.Soft);
            task.Margin = new Thickness(0, 6, 0, 10);
            box.Children.Add(task);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            buttons.Children.Add(Theme.Button(L("Allow", "Tillåt"), () => app.Answer(true), Theme.Pond, Theme.Night));
            var no = Theme.Button(L("Don't allow", "Nej"), () => app.Answer(false));
            no.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(no);
            box.Children.Add(buttons);
            lines.Children.Add(Theme.Card(box, Theme.Glass, 16, new Thickness(14)));
        }
        scroll.ScrollToEnd();
    }
}

class PillWindow : Floating
{
    readonly TextBlock status = Theme.Label("", 12, weight: FontWeights.SemiBold);

    public PillWindow() : base(210, 52)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var hint = Theme.Label(L("Esc Esc to stop", "Esc Esc stoppar"), 10, Theme.Soft);
        status.HorizontalAlignment = hint.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(status);
        stack.Children.Add(hint);
        Content = Theme.Card(stack, Theme.Night, 24, new Thickness(12, 6, 12, 6));
        SourceInitialized += (_, _) => ClickThrough(true); // before it is ever on screen
    }

    public void Say(string text) => status.Text = text;
}

/// Shows where Ribbit is about to click.
class RippleWindow : Floating
{
    public RippleWindow() : base(64, 64)
    {
        var scale = new ScaleTransform(0.25, 0.25);
        var circle = new Ellipse { Stroke = Theme.Pond, StrokeThickness = 3, Fill = Theme.PondSoft, RenderTransform = scale, RenderTransformOrigin = new Point(0.5, 0.5) };
        Content = circle;
        SourceInitialized += (_, _) => ClickThrough(true); // it sits exactly where the click lands
        Loaded += (_, _) =>
        {
            var time = TimeSpan.FromMilliseconds(550);
            var grow = new DoubleAnimation(1, time);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            var fade = new DoubleAnimation(0, time);
            fade.Completed += (_, _) => Close();
            circle.BeginAnimation(OpacityProperty, fade);
        };
    }
}

// Used by CI: exercises the agent loop, real input, screen capture and rendering.
// The agent talks only to a local mock server with a dummy key.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Ribbit;

static class SelfTest
{
    class Fake : IComputer
    {
        public void ReleaseAll() { }
        public readonly List<string> Ran = new();
        public Task<JsonArray> Run(string name, JsonObject input, CancellationToken stop)
        {
            Ran.Add(name);
            if (name == "key") throw new ControlError("boom");
            return Task.FromResult(new JsonArray(WindowsComputer.TextBlock("OK")));
        }
    }

    static readonly List<string> Failures = new();
    static void Check(bool ok, string what)
    {
        File.AppendAllText(log, $"{(ok ? "PASS" : "FAIL")} {what}\n");
        if (!ok) Failures.Add(what);
    }
    static string log;

    public static int Run(string folder)
    {
        Directory.CreateDirectory(folder);
        log = Path.Combine(folder, "selftest.log");
        var app = new App();
        var code = 1;
        app.TestRun = async _ =>
        {
            try { await All(app, folder); code = Failures.Count == 0 ? 0 : 1; }
            catch (Exception e) { File.AppendAllText(log, "FAIL " + e + "\n"); }
            app.Shutdown();
        };
        app.Run();
        return code;
    }

    static async Task All(App app, string folder)
    {
        foreach (var allow in new[] { true, false })
        {
            var fake = new Fake();
            var asked = 0;
            var said = new List<string>();
            var events = new AgentEvents
            {
                Say = said.Add, Status = _ => { }, Thinking = () => { }, BeforeAction = () => Task.CompletedTask,
                Approve = _ => { asked++; return Task.FromResult(allow); },
            };
            var agent = new Agent(fake, new Uri($"http://127.0.0.1:8765/{allow}"));
            await agent.Send("test", "dummy", "claude-opus-5-6", "low", events, CancellationToken.None);
            var expected = allow ? "screenshot,left_click,key" : "screenshot";
            Check(string.Join(",", fake.Ran) == expected, $"agent allow={allow}: ran {string.Join(",", fake.Ran)}");
            Check(asked == 1, $"agent allow={allow}: asked once");
            Check(said.Count > 0, $"agent allow={allow}: replied");
        }

        Check(WindowsComputer.ParseCombo("ctrl+shift+s").SequenceEqual(new ushort[] { 0x11, 0x10, 0x53 }), "key combo ctrl+shift+s");
        Check(WindowsComputer.ParseCombo("Return").SequenceEqual(new ushort[] { 0x0D }), "key Return");

        // Real input: click into a text box and type.
        var box = new TextBox { FontSize = 24, AcceptsReturn = true };
        var window = new Window { Title = "Ribbit self-test", Content = box, Width = 500, Height = 300, Left = 60, Top = 60, Topmost = true };
        window.Show();
        window.Activate();
        await Task.Delay(1500);
        var computer = new WindowsComputer();
        var shot = await computer.Run("screenshot", new JsonObject(), CancellationToken.None);
        var jpeg = Convert.FromBase64String(shot[0]["source"]["data"].GetValue<string>());
        Check(jpeg.Length > 5000, $"screenshot {jpeg.Length} bytes");
        var at = box.PointToScreen(new Point(box.ActualWidth / 2, box.ActualHeight / 2));
        var fit = Math.Min(1.0, 1440.0 / Math.Max(Native.GetSystemMetrics(0), Native.GetSystemMetrics(1)));
        await computer.Run("left_click", new JsonObject { ["coordinate"] = new JsonArray(at.X * fit, at.Y * fit) }, CancellationToken.None);
        await computer.Run("type", new JsonObject { ["text"] = "Hej åäö 123" }, CancellationToken.None);
        await Task.Delay(500);
        Check(box.Text == "Hej åäö 123", $"typed text: '{box.Text}'");
        await computer.Run("key", new JsonObject { ["text"] = "ctrl+a" }, CancellationToken.None);
        await computer.Run("key", new JsonObject { ["text"] = "BackSpace" }, CancellationToken.None);
        await Task.Delay(500);
        Check(box.Text == "", $"ctrl+a, BackSpace: '{box.Text}'");
        window.Close();

        // The orb on a real desktop, and every state as an image.
        var orb = new OrbWindow { Left = 300, Top = 200 };
        var backdrop = new Window { WindowStyle = WindowStyle.None, Background = new SolidColorBrush(Color.FromRgb(230, 225, 215)), Left = 250, Top = 150, Width = 260, Height = 260 };
        backdrop.Show();
        orb.Show();
        await orb.Ready.WaitAsync(TimeSpan.FromSeconds(60));
        await Task.Delay(2000);
        Native.SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(orb).Handle, 0);
        await Task.Delay(500);
        using (var screen = new System.Drawing.Bitmap(Native.GetSystemMetrics(0), Native.GetSystemMetrics(1)))
        {
            using var g = System.Drawing.Graphics.FromImage(screen);
            g.CopyFromScreen(0, 0, 0, 0, screen.Size);
            screen.Save(Path.Combine(folder, "desktop.png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        foreach (var state in new[] { "vilar", "lyssnar", "arbetar", "sover" })
        {
            var png = await orb.Render(state, 520);
            Check(png.Length > 20000, $"render {state}: {png.Length} bytes");
            File.WriteAllBytes(Path.Combine(folder, state + ".png"), png);
        }
        orb.Close();
        backdrop.Close();

        // The chat panel: setup, empty, and a short conversation asking for approval.
        foreach (var name in new[] { "setup", "empty", "chat" })
        {
            app.ShowSetup = name == "setup";
            app.HasKey = true;
            if (name == "chat")
            {
                app.Lines.Add((Text.L("Open Notepad and write a shopping list", "Öppna Anteckningar och skriv en inköpslista"), true));
                app.Pending = app.Lines[0].Text;
            }
            var chat = new ChatWindow(app);
            chat.Show();
            await Task.Delay(800);
            var root = (FrameworkElement)chat.Content;
            var bitmap = new RenderTargetBitmap(380, 500, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(Path.Combine(folder, name + ".png"))) encoder.Save(stream);
            chat.Close();
        }
    }
}

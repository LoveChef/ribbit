// Used by CI: exercises the agent loop, real input, screen capture and rendering.
// The agent talks only to a local mock server with a dummy key.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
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

        foreach (var combo in new[] { "ctrl+minus", "ctrl+plus", "ctrl+equal", "ctrl+period", "ctrl+slash", "Page_Down", "pageup", "super+period", "KP_Enter", "kp_5", "Print", "Super_L", "alt+F4" })
        {
            string error = null;
            try { WindowsComputer.ParseCombo(combo); } catch (ControlError e) { error = e.Message; }
            Check(error == null, $"key {combo} {error}");
        }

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

        await EndToEnd(app, folder);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);

    /// Presses keys the way a person would: without Ribbit's marker.
    static void Press(params byte[] keys)
    {
        foreach (var k in keys) keybd_event(k, 0, 0, IntPtr.Zero);
        foreach (var k in keys.Reverse()) keybd_event(k, 0, 2, IntPtr.Zero);
    }

    static async Task<bool> Until(Func<bool> done, int seconds = 30)
    {
        for (var i = 0; i < seconds * 20 && !done(); i++) await Task.Delay(50);
        return done();
    }

    static JsonObject Call(string name, params (string Key, JsonNode Value)[] input)
    {
        var args = new JsonObject();
        foreach (var (key, value) in input) args[key] = value;
        return new JsonObject { ["type"] = "tool_use", ["name"] = name, ["input"] = args, ["toolset_name"] = "computer" };
    }

    /// The whole app as a user runs it: chat, approval, real clicks and typing, stop controls.
    static async Task EndToEnd(App app, string folder)
    {
        var script = new List<JsonObject>();
        var results = new List<JsonNode>();
        var requestOk = true;
        using var listener = new HttpListener();
        listener.Prefixes.Add("http://127.0.0.1:8766/");
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (listener.IsListening)
            {
                var context = await listener.GetContextAsync();
                var body = JsonNode.Parse(await new StreamReader(context.Request.InputStream, Encoding.UTF8).ReadToEndAsync());
                requestOk &= context.Request.Headers["x-api-key"] == "dummy" && context.Request.Headers["anthropic-version"] != null
                    && body["tools"][0]["type"].GetValue<string>() == "computer_toolset_20260801";
                var last = body["messages"].AsArray()[^1]["content"].AsArray();
                var answered = last.Where(b => b["type"].GetValue<string>() == "tool_result").ToList();
                JsonObject reply;
                if (answered.Count == 0)
                {
                    var content = new JsonArray();
                    for (var i = 0; i < script.Count; i++)
                    {
                        var call = (JsonObject)script[i].DeepClone();
                        call["id"] = $"e{Guid.NewGuid():N}";
                        content.Add(call);
                    }
                    reply = new JsonObject { ["stop_reason"] = "tool_use", ["content"] = content };
                }
                else
                {
                    results.AddRange(answered.Select(r => r.DeepClone()));
                    reply = new JsonObject { ["stop_reason"] = "end_turn", ["content"] = new JsonArray(WindowsComputer.TextBlock("done")) };
                }
                var data = Encoding.UTF8.GetBytes(reply.ToJsonString());
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(data);
                context.Response.Close();
            }
        });

        app.Lines.Clear();
        app.Pending = null;
        app.ShowSetup = false;
        app.HasKey = true;
        app.Key = () => "dummy";
        app.Endpoint = new Uri("http://127.0.0.1:8766/");
        app.Boot();

        var box = new TextBox { FontSize = 24, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        var window = new Window { Title = "Ribbit end to end", Content = box, Width = 500, Height = 300, Left = 40, Top = 40 };
        window.Show();
        await Task.Delay(1500);
        var chat = app.Windows.OfType<ChatWindow>().Last();
        var fit = Math.Min(1.0, 1440.0 / Math.Max(Native.GetSystemMetrics(0), Native.GetSystemMetrics(1)));
        JsonArray At(double x, double y)
        {
            var p = box.PointToScreen(new Point(x, y));
            return new JsonArray(p.X * fit, p.Y * fit);
        }

        async Task<bool> Run(bool? allow, params JsonObject[] calls)
        {
            script.Clear();
            script.AddRange(calls);
            results.Clear();
            app.Lines.Clear();
            window.Activate();
            box.Focus();
            await Task.Delay(400);
            app.ShowChat();
            await Task.Delay(400);
            chat.Input.Text = "go";
            app.Submit();
            var asked = await Until(() => app.Pending != null);
            if (asked && allow is bool answer) app.Answer(answer);
            return asked;
        }
        string Errors() => string.Join(" | ", results.Where(r => r["is_error"] != null).Select(r => r["content"][0]["text"].GetValue<string>()));
        string Said() => string.Join(" | ", app.Lines.Select(l => l.Text));

        // Typing straight after approval must reach the window the user was in, not Ribbit.
        Check(await Run(true, Call("screenshot"), Call("type", ("text", "utan klick"))), "e2e: asks before controlling");
        await Until(() => !app.Busy);
        await Task.Delay(500);
        Check(box.Text == "utan klick", $"e2e: focus returns after approval: '{box.Text}' {Errors()}");

        box.Text = "";
        Native.SetCursorPos(Native.GetSystemMetrics(0) - 5, 5); // far away, so the first click is a long jump
        await Task.Delay(300);
        await Run(true,
            Call("screenshot"),
            Call("left_click", ("coordinate", At(200, 100))),
            Call("type", ("text", "hela vägen\nrad två")),
            Call("zoom", ("region", new JsonArray(0, 0, 400, 300))),
            Call("scroll", ("coordinate", At(200, 100)), ("scroll_direction", "down"), ("scroll_amount", 2)),
            Call("key", ("text", "ctrl+minus")),
            Call("left_click_drag", ("start_coordinate", At(8, 14)), ("coordinate", At(460, 12))),
            Call("cursor_position"));
        await Until(() => !app.Busy);
        await Task.Delay(500);
        Check(box.Text.Replace("\r", "") == "hela vägen\nrad två", $"e2e: click and type: '{box.Text}'");
        Check(box.SelectedText.StartsWith("hela"), $"e2e: drag selects: '{box.SelectedText}', caret {box.CaretIndex}, {(results.Count > 7 ? results[7]["content"][0]["text"] : "")}, wanted {At(460, 12).ToJsonString()}");
        Check(results.Count == 8 && Errors() == "", $"e2e: {results.Count} results, errors: {Errors()}");
        Check(results.Count > 3 && results[0]["content"][0]["type"].GetValue<string>() == "image" && results[3]["content"][0]["type"].GetValue<string>() == "image", "e2e: screenshot and zoom return images");
        Check(Said().EndsWith("done"), $"e2e: finished without stopping itself: {Said()}");
        Check(chat.IsVisible, "e2e: chat returns with the reply");

        // The separate button actions must select too.
        box.Text = "hela vägen";
        box.Select(box.Text.Length, 0);
        await Run(true, Call("left_mouse_down", ("coordinate", At(8, 14))), Call("mouse_move", ("coordinate", At(460, 12))), Call("left_mouse_up", ("coordinate", At(460, 12))));
        await Until(() => !app.Busy);
        await Task.Delay(500);
        Check(box.SelectedText.StartsWith("hela"), $"e2e: button down, move, up selects: '{box.SelectedText}' {Errors()}");

        box.Text = "";
        await Run(false, Call("type", ("text", "nej")));
        await Until(() => !app.Busy);
        await Task.Delay(300);
        Check(box.Text == "" && Errors().Contains("did not allow"), $"e2e: denied: '{box.Text}' {Errors()}");

        await Run(true, Call("left_click", ("coordinate", At(200, 100))), Call("wait", ("duration", 30)));
        await Task.Delay(1500);
        Press(0x1B);
        await Task.Delay(100);
        Press(0x1B);
        Check(await Until(() => !app.Busy, 8), "e2e: Esc Esc stops");
        app.Stop();
        await Until(() => !app.Busy);

        await Run(true, Call("left_click", ("coordinate", At(200, 100))), Call("wait", ("duration", 30)));
        await Task.Delay(1500);
        Press(0x11, 0x12, 0xBE);
        Check(await Until(() => !app.Busy, 8), "e2e: Ctrl+Alt+. stops");
        app.Stop();
        await Until(() => !app.Busy);

        chat.Hide();
        Press(0x11, 0x12, 0x20);
        Check(await Until(() => chat.IsVisible, 5), "e2e: Ctrl+Alt+Space opens the chat");
        Check(requestOk, "e2e: request headers and toolset");
        window.Close();
        listener.Stop();
    }
}

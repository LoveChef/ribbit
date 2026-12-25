// Screen capture and mouse/keyboard control on the primary display.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using static Ribbit.Text;

namespace Ribbit;

interface IComputer
{
    /// Runs one computer-toolset member. Returns tool_result content blocks.
    Task<JsonArray> Run(string name, JsonObject input, CancellationToken stop);
    /// Lets go of every button and key this computer is still holding.
    void ReleaseAll();
}

class WindowsComputer : IComputer
{
    /// Screenshot pixels -> screen pixels.
    double scale = 1;
    /// Where a click or scroll lands, in physical screen pixels.
    public Action<int, int> OnPointer;

    public static JsonObject TextBlock(string s) => new() { ["type"] = "text", ["text"] = s };
    static JsonArray Ok(string s = "OK") => new(TextBlock(s));

    static Bitmap Grab()
    {
        int w = Native.GetSystemMetrics(0), h = Native.GetSystemMetrics(1);
        var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(0, 0, 0, 0, bmp.Size);
        return bmp;
    }

    static Bitmap Resize(Bitmap source, double factor)
    {
        var result = new Bitmap(Math.Max(1, (int)(source.Width * factor)), Math.Max(1, (int)(source.Height * factor)), PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(source, 0, 0, result.Width, result.Height);
        return result;
    }

    static JsonObject ImageBlock(Bitmap bmp)
    {
        using var stream = new MemoryStream();
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var options = new EncoderParameters(1);
        options.Param[0] = new EncoderParameter(Encoder.Quality, 80L);
        bmp.Save(stream, codec, options);
        return new JsonObject
        {
            ["type"] = "image",
            ["source"] = new JsonObject { ["type"] = "base64", ["media_type"] = "image/jpeg", ["data"] = Convert.ToBase64String(stream.ToArray()) },
        };
    }

    static double Fit(int w, int h) => Math.Min(1.0, 1440.0 / Math.Max(w, h));

    JsonArray Screenshot()
    {
        using var full = Grab();
        var fit = Fit(full.Width, full.Height);
        scale = 1 / fit;
        using var small = Resize(full, fit);
        return new JsonArray(ImageBlock(small));
    }

    JsonArray Zoom(JsonObject input)
    {
        if (input["region"] is not JsonArray r || r.Count != 4) throw new ControlError("region is missing");
        using var full = Grab();
        var v = r.Select(n => (int)(n.GetValue<double>() * scale)).ToArray();
        var area = Rectangle.Intersect(Rectangle.FromLTRB(v[0], v[1], v[2], v[3]), new Rectangle(0, 0, full.Width, full.Height));
        if (area.Width < 1 || area.Height < 1) throw new ControlError("Invalid region");
        using var crop = full.Clone(area, full.PixelFormat);
        using var sized = Resize(crop, Fit(crop.Width, crop.Height));
        return new JsonArray(ImageBlock(sized));
    }

    (int X, int Y)? Point(JsonNode value) =>
        value is JsonArray a && a.Count == 2 ? ((int)(a[0].GetValue<double>() * scale), (int)(a[1].GetValue<double>() * scale)) : null;

    static double Number(JsonObject input, string key, double fallback) => input[key] is JsonNode n ? n.GetValue<double>() : fallback;
    static string Str(JsonObject input, string key) => input[key]?.GetValue<string>() ?? "";

    static readonly Dictionary<string, ushort> Keys = new()
    {
        ["return"] = 0x0D, ["enter"] = 0x0D, ["tab"] = 0x09, ["escape"] = 0x1B, ["esc"] = 0x1B, ["backspace"] = 0x08,
        ["delete"] = 0x2E, ["insert"] = 0x2D, ["space"] = 0x20, ["page_up"] = 0x21, ["prior"] = 0x21, ["page_down"] = 0x22, ["next"] = 0x22,
        ["end"] = 0x23, ["home"] = 0x24, ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28,
        ["pageup"] = 0x21, ["pagedown"] = 0x22, ["kp_enter"] = 0x0D, ["print"] = 0x2C, ["caps_lock"] = 0x14, ["menu"] = 0x5D,
    };

    /// X11 names for punctuation, which the model uses in combos such as "ctrl+minus".
    static readonly Dictionary<string, char> Named = new()
    {
        ["minus"] = '-', ["plus"] = '+', ["equal"] = '=', ["comma"] = ',', ["period"] = '.', ["slash"] = '/', ["backslash"] = '\\',
        ["semicolon"] = ';', ["apostrophe"] = '\'', ["grave"] = '`', ["bracketleft"] = '[', ["bracketright"] = ']',
    };

    static ushort? Modifier(string name) => name switch
    {
        "shift" or "shift_l" or "shift_r" => 0x10, "ctrl" or "control" or "control_l" or "control_r" => 0x11,
        "alt" or "alt_l" or "alt_r" or "option" => 0x12,
        "super" or "super_l" or "super_r" or "win" or "cmd" or "command" or "meta" => 0x5B, _ => null,
    };

    static List<ushort> Modifiers(string combo) =>
        combo.ToLowerInvariant().Split('+', StringSplitOptions.RemoveEmptyEntries).Select(Modifier).Where(m => m != null).Select(m => m.Value).ToList();

    /// "ctrl+shift+s" -> modifiers followed by the key.
    public static List<ushort> ParseCombo(string combo)
    {
        var mods = new List<ushort>();
        ushort? key = null;
        foreach (var part in combo.ToLowerInvariant().Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Modifier(part) is ushort m) mods.Add(m);
            else if (Keys.TryGetValue(part, out var k)) key = k;
            else if (part.Length > 1 && part[0] == 'f' && int.TryParse(part[1..], out var f) && f is >= 1 and <= 24) key = (ushort)(0x6F + f);
            else if (part.Length == 4 && part.StartsWith("kp_") && char.IsAsciiDigit(part[3])) key = (ushort)(0x60 + part[3] - '0');
            else if (part.Length == 1 || Named.ContainsKey(part))
            {
                var scan = Native.VkKeyScan(part.Length == 1 ? part[0] : Named[part]);
                if (scan == -1) throw new ControlError($"Unknown key: {part}");
                key = (ushort)(scan & 0xFF);
                if ((scan & 0x100) != 0) mods.Add(0x10);
                if ((scan & 0x200) != 0) mods.Add(0x11);
                if ((scan & 0x400) != 0) mods.Add(0x12);
            }
            else throw new ControlError($"Unknown key: {part}");
        }
        if (key is ushort last) mods.Add(last);
        if (mods.Count == 0) throw new ControlError($"No key in: {combo}");
        return mods;
    }

    readonly object gate = new();
    readonly List<ushort> held = new();
    bool leftHeld;

    void Down(IEnumerable<ushort> keys)
    {
        foreach (var k in keys)
        {
            lock (gate) held.Add(k);
            Native.Key(k, true);
        }
    }

    void Up(IEnumerable<ushort> keys)
    {
        foreach (var k in keys.Reverse()) Release(k);
    }

    /// Never throws, so one blocked key cannot keep the others down. A failed key is retried by ReleaseAll.
    void Release(ushort k)
    {
        try { Native.Key(k, false); lock (gate) held.Remove(k); }
        catch (ControlError) { }
    }

    void LeftDown() { leftHeld = true; Native.Mouse(0x2); }

    void LeftUp()
    {
        try { Native.Mouse(0x4); leftHeld = false; }
        catch (ControlError) { }
    }

    public void ReleaseAll()
    {
        ushort[] keys;
        lock (gate) keys = held.ToArray();
        if (leftHeld) LeftUp();
        Up(keys);
    }

    public async Task<JsonArray> Run(string name, JsonObject input, CancellationToken stop)
    {
        if (name == "screenshot") return Screenshot();
        if (name == "zoom") return Zoom(input);
        Native.GetCursorPos(out var cursor);
        if (name == "cursor_position") return Ok($"X={(int)(cursor.X / scale)}, Y={(int)(cursor.Y / scale)}");
        if (name == "wait")
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(Number(input, "duration", 1), 0, 30)), stop);
            return Ok();
        }

        var target = Point(input["coordinate"]);
        var (x, y) = target ?? (cursor.X, cursor.Y);
        var mods = Modifiers(Str(input, "text"));
        switch (name)
        {
            case "left_click" or "right_click" or "middle_click" or "double_click" or "triple_click":
                var (down, up) = name == "right_click" ? (0x8u, 0x10u) : name == "middle_click" ? (0x20u, 0x40u) : (0x2u, 0x4u);
                var clicks = name == "double_click" ? 2 : name == "triple_click" ? 3 : 1;
                OnPointer?.Invoke(x, y);
                Native.SetCursorPos(x, y);
                await Task.Delay(80, stop);
                try
                {
                    Down(mods);
                    for (var i = 0; i < clicks; i++) { Native.Mouse(down); Native.Mouse(up); await Task.Delay(40, stop); }
                }
                finally { Up(mods); }
                break;
            case "mouse_move": Native.MoveTo(x, y); break;
            case "left_mouse_down": Native.MoveTo(x, y); await Task.Delay(80, stop); LeftDown(); break;
            case "left_mouse_up": Native.MoveTo(x, y); await Task.Delay(80, stop); LeftUp(); break;
            case "left_click_drag":
                var (fx, fy) = Point(input["start_coordinate"]) ?? throw new ControlError("start_coordinate is missing");
                Native.MoveTo(fx, fy);
                await Task.Delay(80, stop);
                try
                {
                    Down(mods);
                    LeftDown();
                    await Task.Delay(80, stop);
                    for (var i = 1; i <= 20; i++)
                    {
                        Native.MoveTo(fx + (x - fx) * i / 20, fy + (y - fy) * i / 20);
                        await Task.Delay(15, stop);
                    }
                    await Task.Delay(80, stop);
                }
                finally { LeftUp(); Up(mods); }
                break;
            case "scroll":
                OnPointer?.Invoke(x, y);
                Native.SetCursorPos(x, y);
                var dir = Str(input, "scroll_direction");
                var amount = (int)Math.Min(50, Math.Max(1, Number(input, "scroll_amount", 3))) * 120;
                try
                {
                    Down(mods);
                    if (dir is "left" or "right") Native.Mouse(0x1000, dir == "right" ? amount : -amount);
                    else Native.Mouse(0x800, dir == "up" ? amount : -amount);
                }
                finally { Up(mods); }
                break;
            case "type":
                foreach (var c in Str(input, "text").Replace("\r", ""))
                {
                    stop.ThrowIfCancellationRequested();
                    if (c == '\n') { Native.Key(0x0D, true); Native.Key(0x0D, false); }
                    else if (c == '\t') { Native.Key(0x09, true); Native.Key(0x09, false); }
                    else Native.Unicode(c);
                    await Task.Delay(8, stop);
                }
                break;
            case "key":
                var combo = ParseCombo(Str(input, "text"));
                for (var i = 0; i < Math.Min(100, Math.Max(1, (int)Number(input, "repeat", 1))); i++)
                {
                    stop.ThrowIfCancellationRequested();
                    try { Down(combo); }
                    finally { Up(combo); }
                    await Task.Delay(40, stop);
                }
                break;
            case "hold_key":
                var keys = ParseCombo(Str(input, "text"));
                try { Down(keys); await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(Number(input, "duration", 1), 0, 30)), stop); }
                finally { Up(keys); }
                break;
            default:
                throw new ControlError($"Unknown action: {name}");
        }
        await Task.Delay(250, stop);
        return Ok();
    }
}

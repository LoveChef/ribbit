// App shell: state, hotkeys, tray icon, voice typing and the stop controls.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using static Ribbit.Text;
using WF = System.Windows.Forms;

namespace Ribbit;

class App : Application
{
    public readonly Preferences Prefs = Preferences.Load();
    public readonly List<(string Text, bool Mine)> Lines = new();
    /// Set by the self-test, which then drives the app instead of the normal startup.
    public Action<App> TestRun;
    /// Only the self-test changes these two, to talk to its local mock.
    public Uri Endpoint;
    public Func<string> Key = Preferences.LoadKey;
    public bool Busy, ShowSetup, HasKey = Preferences.LoadKey() != null;
    public string Status = "", Pending;
    readonly WindowsComputer computer = new();
    Agent agent;
    CancellationTokenSource running;
    TaskCompletionSource<bool> approval;
    bool controlling, voice, canStop;
    OrbWindow orb;
    ChatWindow chat;
    PillWindow pill;
    WF.NotifyIcon tray;
    string mood = "vilar";
    DateTime lastActivity = DateTime.Now, lastEscape, travelSince;
    double travel;
    Native.POINT lastMouse, lastLook;
    readonly DispatcherTimer silence = new() { Interval = TimeSpan.FromSeconds(1.8) };
    readonly DispatcherTimer ticker = new() { Interval = TimeSpan.FromMilliseconds(50) };
    Native.HookProc keyHook, mouseHook; // kept alive for Windows

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (TestRun != null) { TestRun(this); return; }
        Boot();
    }

    public void Boot()
    {
        agent = new Agent(computer, Endpoint);
        computer.OnPointer = (x, y) => Dispatcher.Invoke(() => Ripple(x, y));
        orb = new OrbWindow { Clicked = ToggleChat };
        chat = new ChatWindow(this);
        pill = new PillWindow();
        var area = SystemParameters.WorkArea;
        orb.Left = area.Right - OrbWindow.Side - 8;
        orb.Top = area.Bottom - OrbWindow.Side - 8;
        orb.Show();
        orb.Ready.ContinueWith(t => Dispatcher.Invoke(() =>
        {
            if (t.IsFaulted) MessageBox.Show(L("Ribbit needs the Microsoft Edge WebView2 Runtime.\n\n", "Ribbit behöver Microsoft Edge WebView2 Runtime.\n\n") + t.Exception?.GetBaseException().Message, "Ribbit");
        }));
        BuildTray();
        RegisterHotKeys();
        WatchInput();
        silence.Tick += (_, _) => { silence.Stop(); if (voice) Submit(); };
        ticker.Tick += (_, _) => Tick();
        ticker.Start();
        if (!HasKey) ShowChat();
    }

    void SetMood(string value)
    {
        mood = value;
        lastActivity = DateTime.Now;
        orb.SetMood(value);
    }

    /// Eyes follow the pointer and the frog dozes off.
    void Tick()
    {
        if (!Native.GetCursorPos(out var p) || !orb.IsLoaded) return;
        if (Math.Abs(p.X - lastLook.X) + Math.Abs(p.Y - lastLook.Y) > 2)
        {
            lastLook = p;
            var local = orb.PointFromScreen(new Point(p.X, p.Y));
            orb.Look(local.X - OrbWindow.Side / 2, local.Y - OrbWindow.Side / 2);
        }
        if (mood == "vilar" && !chat.IsVisible && (DateTime.Now - lastActivity).TotalMinutes > 3) SetMood("sover");
    }

    public void SaveKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        Preferences.SaveKey(key.Trim());
        HasKey = true;
        ShowSetup = false;
        chat.Refresh();
    }

    public void DeleteKey()
    {
        if (Busy) return;
        Preferences.DeleteKey();
        HasKey = false;
        chat.Refresh();
    }

    public void NewChat()
    {
        if (Busy) return;
        agent.Reset();
        Lines.Clear();
        SetMood("vilar");
        chat.Refresh();
    }

    void Add(string text, bool mine = false) { Lines.Add((text, mine)); chat.Refresh(); }

    public async void Submit()
    {
        var text = chat.Input.Text.Trim();
        voice = false;
        silence.Stop();
        var key = Key();
        if (text.Length == 0 || Busy || key == null) return;
        chat.Input.Text = "";
        Busy = true;
        Status = L("Thinking…", "Tänker…");
        SetMood("tanker");
        Add(text, true);
        running = new CancellationTokenSource();
        var stop = running.Token;
        var events = new AgentEvents
        {
            Say = t => Dispatcher.Invoke(() => Add(t)),
            Thinking = () => Dispatcher.Invoke(() => Show(L("Thinking…", "Tänker…"), "tanker")),
            Status = t => Dispatcher.Invoke(() => Show(t, "arbetar")),
            Approve = t => Dispatcher.Invoke(() => Ask(t)),
            BeforeAction = () => Dispatcher.Invoke(HideForAction),
        };
        var failed = false;
        try { await Task.Run(() => agent.Send(text, key, Prefs.Model, Prefs.Effort, events, stop)); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e) { failed = true; Add(e.Message); }

        var stopped = stop.IsCancellationRequested;
        Busy = false;
        controlling = false;
        orb.ClickThrough(false);
        running.Dispose();
        running = null;
        Rest(failed ? "fel" : stopped ? "vilar" : "klar");
        pill.Hide();
        ShowChat();
    }

    void Show(string status, string state)
    {
        if (!Busy || running?.IsCancellationRequested != false) return;
        Status = status;
        pill.Say(status);
        SetMood(state);
        chat.Refresh();
    }

    /// Shows a result briefly, then goes back to idle.
    async void Rest(string state)
    {
        SetMood(state);
        await Task.Delay(4000);
        if (!Busy && !voice && mood == state) SetMood("vilar");
    }

    async Task<bool> Ask(string task)
    {
        if (running?.IsCancellationRequested != false) return false;
        if (!canStop) { Add(L("No stop control could be installed, so I won't take over the PC.", "Ingen stoppkontroll kunde installeras, så jag tar inte över datorn.")); return false; }
        approval = new TaskCompletionSource<bool>();
        Pending = task;
        SetMood("fragar");
        pill.Hide();
        ShowChat();
        var yes = await approval.Task;
        controlling = yes;
        return yes;
    }

    public void Answer(bool yes)
    {
        Pending = null;
        approval?.TrySetResult(yes);
        approval = null;
        chat.Refresh();
    }

    /// Our windows must not receive the synthetic clicks or keystrokes.
    async Task HideForAction()
    {
        chat.Hide();
        orb.ClickThrough(true);
        var area = SystemParameters.WorkArea;
        pill.Left = Math.Clamp(orb.Left + OrbWindow.Side / 2 - 105, area.Left + 8, area.Right - 218);
        pill.Top = orb.Top - 48 < area.Top ? orb.Top + OrbWindow.Side - 8 : orb.Top - 44;
        pill.Say(Status);
        pill.Show();
        await Task.Delay(200);
    }

    void Ripple(int x, int y)
    {
        var ripple = new RippleWindow();
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(orb);
        ripple.Left = x / dpi.DpiScaleX - 32;
        ripple.Top = y / dpi.DpiScaleY - 32;
        ripple.Show();
    }

    public void Stop()
    {
        if (!Busy) { voice = false; silence.Stop(); return; }
        controlling = false;
        running?.Cancel();
        Answer(false);
        Status = L("Stopping…", "Stoppar…");
        pill.Say(Status);
        chat.Refresh();
    }

    public void ShowChat()
    {
        var area = SystemParameters.WorkArea;
        chat.Left = Math.Clamp(orb.Left + OrbWindow.Side - 380, area.Left + 8, area.Right - 388);
        var top = orb.Top + 8 - 500;
        chat.Top = top < area.Top ? Math.Min(area.Bottom - 508, orb.Top + OrbWindow.Side - 8) : top;
        chat.Show();
        chat.Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(chat).Handle);
        chat.Refresh();
        chat.Input.Focus();
        if (mood == "sover") SetMood("vilar");
    }

    public void ToggleChat()
    {
        if (chat.IsVisible) chat.Hide(); else ShowChat();
    }

    /// Talk, pause, and it sends itself. Speech-to-text is Windows voice typing (Win+H).
    public async void Talk()
    {
        if (Busy) return;
        ShowChat();
        if (!HasKey) return;
        voice = true;
        SetMood("lyssnar");
        await Task.Delay(350);
        // The hotkey's modifiers may still be held down; release them before Win+H.
        try
        {
            foreach (ushort k in new ushort[] { 0x10, 0x11, 0x12 }) Native.Key(k, false);
            foreach (var k in new ushort[] { 0x5B, 0x48 }) Native.Key(k, true);
            foreach (var k in new ushort[] { 0x48, 0x5B }) Native.Key(k, false);
        }
        catch (ControlError e) { voice = false; Add(e.Message); } // otherwise it would take the app down
    }

    public void Typed()
    {
        if (!voice) return;
        silence.Stop();
        silence.Start();
    }

    void BuildTray()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ribbit.ico");
        tray = new WF.NotifyIcon { Icon = new System.Drawing.Icon(stream), Text = "Ribbit", Visible = true, ContextMenuStrip = new WF.ContextMenuStrip() };
        void Item(string title, Action run) => tray.ContextMenuStrip.Items.Add(title, null, (_, _) => Dispatcher.Invoke(run));
        Item(L("Open Ribbit  (Ctrl+Alt+Space)", "Öppna Ribbit  (Ctrl+Alt+Mellanslag)"), ToggleChat);
        Item(L("Talk  (Ctrl+Alt+Shift+Space)", "Prata  (Ctrl+Alt+Skift+Mellanslag)"), Talk);
        Item(L("Stop  (Ctrl+Alt+.)", "Stoppa  (Ctrl+Alt+.)"), Stop);
        Item(L("Show or hide the orb", "Visa eller göm kulan"), () => { if (orb.IsVisible) orb.Hide(); else orb.Show(); });
        Item(L("Quit Ribbit", "Avsluta Ribbit"), () => { running?.Cancel(); computer.ReleaseAll(); tray.Dispose(); Shutdown(); });
        tray.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) Dispatcher.Invoke(ToggleChat); };
    }

    void RegisterHotKeys()
    {
        var handle = new WindowInteropHelper(orb).Handle;
        const uint alt = 1, ctrl = 2, shift = 4, noRepeat = 0x4000;
        void Register(int id, uint mods, uint vk, string name)
        {
            var ok = Native.RegisterHotKey(handle, id, mods | noRepeat, vk);
            if (id == 2) canStop |= ok;
            if (!ok) Add(L($"The shortcut {name} is taken by another app.", $"Kortkommandot {name} används av en annan app."));
        }
        Register(1, ctrl | alt, 0x20, "Ctrl+Alt+Space");
        Register(2, ctrl | alt, 0xBE, "Ctrl+Alt+.");
        Register(3, ctrl | alt | shift, 0x20, "Ctrl+Alt+Shift+Space");
        HwndSource.FromHwnd(handle).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x0312)
            {
                handled = true;
                switch (w.ToInt32()) { case 1: ToggleChat(); break; case 2: Stop(); break; case 3: Talk(); break; }
            }
            return IntPtr.Zero;
        });
    }

    /// The user always wins: Esc twice, or grabbing the mouse, stops a task that is controlling the PC.
    void WatchInput()
    {
        keyHook = (code, w, l) =>
        {
            if (code >= 0 && Busy && w.ToInt64() is 0x100 or 0x104)
            {
                var k = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(l);
                if (k.vkCode == 0x1B && k.dwExtraInfo != Native.Marker)
                {
                    if ((DateTime.Now - lastEscape).TotalMilliseconds < 600) Dispatcher.BeginInvoke(Stop);
                    lastEscape = DateTime.Now;
                }
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        };
        mouseHook = (code, w, l) =>
        {
            if (code >= 0 && w.ToInt64() == 0x200)
            {
                var m = System.Runtime.InteropServices.Marshal.PtrToStructure<Native.MSLLHOOKSTRUCT>(l);
                // Injected events (ours, or other automation) never count as the user.
                if ((m.flags & 1) == 0)
                {
                    if (controlling && Pending == null && !chat.IsVisible)
                    {
                        if ((DateTime.Now - travelSince).TotalMilliseconds > 400) { travelSince = DateTime.Now; travel = 0; }
                        travel += Math.Abs(m.pt.X - lastMouse.X) + Math.Abs(m.pt.Y - lastMouse.Y);
                        if (travel > 350)
                        {
                            controlling = false;
                            Dispatcher.BeginInvoke(() => { Add(L("You moved the mouse, so I stopped.", "Du tog musen, så jag slutade.")); Stop(); });
                        }
                    }
                }
                lastMouse = m.pt;
            }
            return Native.CallNextHookEx(IntPtr.Zero, code, w, l);
        };
        var module = Native.GetModuleHandle(null);
        var keys = Native.SetWindowsHookEx(13, keyHook, module, 0) != IntPtr.Zero;
        var mouse = Native.SetWindowsHookEx(14, mouseHook, module, 0) != IntPtr.Zero;
        canStop |= keys;
        if (!keys) Add(L("Esc Esc is unavailable.", "Esc Esc fungerar inte."));
        if (!mouse) Add(L("Stopping by moving the mouse is unavailable.", "Det går inte att stoppa genom att flytta musen."));
    }
}

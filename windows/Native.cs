// Win32 calls used for input, capture and window behaviour.
using System;
using System.Runtime.InteropServices;

namespace Ribbit;

static class Native
{
    /// Stamped on every event Ribbit posts, so the user's own input can be told apart.
    public static readonly IntPtr Marker = new(0x4B564143);

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int dx, dy, mouseData; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)] public struct UNION { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public UNION u; }
    [StructLayout(LayoutKind.Sequential)] public struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] public struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }
    public delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern short VkKeyScan(char c);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);

    static void Send(INPUT input)
    {
        if (SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>()) != 1)
            throw new ControlError(Text.L("Windows blocked the input. Apps running as administrator cannot be controlled.",
                                          "Windows blockerade inmatningen. Program som körs som administratör kan inte styras."));
    }

    public static void Mouse(uint flags, int data = 0) =>
        Send(new INPUT { type = 0, u = new UNION { mi = new MOUSEINPUT { dwFlags = flags, mouseData = data, dwExtraInfo = Marker } } });

    /// Moves the pointer as input, not only as a position: drag-and-drop and selection need real move events.
    public static void MoveTo(int x, int y)
    {
        SetCursorPos(x, y);
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        Send(new INPUT { type = 0, u = new UNION { mi = new MOUSEINPUT {
            dx = (int)Math.Ceiling(x * 65536.0 / w), dy = (int)Math.Ceiling(y * 65536.0 / h), dwFlags = 0x8001, dwExtraInfo = Marker } } });
    }

    public static void Key(ushort vk, bool down)
    {
        uint flags = down ? 0u : 2u;
        // Arrows, navigation keys and the Windows key are "extended" keys.
        if ((vk >= 0x21 && vk <= 0x2E) || vk == 0x5B) flags |= 1u;
        Send(new INPUT { type = 1, u = new UNION { ki = new KEYBDINPUT { wVk = vk, dwFlags = flags, dwExtraInfo = Marker } } });
    }

    public static void Unicode(char c)
    {
        foreach (var flags in new uint[] { 4, 6 })
            Send(new INPUT { type = 1, u = new UNION { ki = new KEYBDINPUT { wScan = c, dwFlags = flags, dwExtraInfo = Marker } } });
    }
}

using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using TextSwitcher.Conversion;

namespace TextSwitcher.Desktop;

internal readonly record struct WindowInput(nint Window, nint Focus, uint Thread, uint Process)
{
    internal static WindowInput? Capture()
    {
        nint window = GetForegroundWindow();
        uint thread = GetWindowThreadProcessId(window, out uint process);
        if (window == 0 || thread == 0 || process == Environment.ProcessId)
            return null;

        var info = new ThreadInfo { Size = (uint)Marshal.SizeOf<ThreadInfo>() };
        nint focus = GetGUIThreadInfo(thread, ref info) && info.Focus != 0 ? info.Focus : window;
        return new WindowInput(window, focus, thread, process);
    }

    internal bool IsCurrent() => Capture() is { } current && current == this;

    internal bool IsEditorProcess(int process)
    {
        GetWindowThreadProcessId(Focus, out uint focusProcess);
        return process > 0 && ((uint)process == Process || (uint)process == focusProcess);
    }

    internal bool OwnsClipboard(nint owner)
    {
        if (owner == 0)
            return true;
        GetWindowThreadProcessId(owner, out uint process);
        GetWindowThreadProcessId(Focus, out uint focusProcess);
        return process != 0 && (process == Process || process == focusProcess);
    }

    internal static bool ModifiersReleased()
    {
        foreach (int virtualKey in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })
        {
            if (GetAsyncKeyState(virtualKey) < 0)
                return false;
        }
        return true;
    }

    internal static void SendControl(ushort key)
    {
        Input[] inputs = [Key(0x11, false), Key(key, false), Key(key, true), Key(0x11, true)];
        int size = Marshal.SizeOf<Input>();
        uint count = SendInput((uint)inputs.Length, inputs, size);
        if (count != inputs.Length)
        {
            int error = Marshal.GetLastPInvokeError();
            if (count != 0)
                SendInput(2, [inputs[2], inputs[3]], size);
            throw new Win32Exception(error, "Windows did not accept the copy or paste shortcut.");
        }
    }

    internal static bool ReplaceBeforeCaret(int characters, string text)
    {
        var inputs = new Input[checked(2 + characters * 2 + text.Length * 2)];
        int index = 0;
        inputs[index++] = Key(0x10, false);
        for (int i = 0; i < characters; i++)
        {
            inputs[index++] = Key(0x25, false) with { Flags = 1 };
            inputs[index++] = Key(0x25, true) with { Flags = 3 };
        }
        inputs[index++] = Key(0x10, true);
        foreach (char c in text)
        {
            inputs[index++] = new Input { Type = 1, ScanCode = c, Flags = 4 };
            inputs[index++] = new Input { Type = 1, ScanCode = c, Flags = 4 | 2 };
        }
        int size = Marshal.SizeOf<Input>();
        uint sent = SendInput((uint)inputs.Length, inputs, size);
        if (sent > 0 && sent < 2 + characters * 2)
            SendInput(2, [inputs[2], Key(0x10, true)], size);
        return sent == inputs.Length;
    }

    internal bool RequestLayout(Direction direction)
    {
        if (!IsCurrent())
            return false;
        int language = direction == Direction.EnglishToRussian ? 0x19 : 0x09;
        if (((long)GetKeyboardLayout(Thread) & 0x3ff) == language)
            return true;

        var layouts = new nint[GetKeyboardLayoutList(0, null)];
        int count = GetKeyboardLayoutList(layouts.Length, layouts);
        nint match = 0;
        for (int i = 0; i < count; i++)
        {
            int id = (int)((long)layouts[i] & 0xffff);
            if ((id & 0x3ff) != language)
                continue;
            if (match == 0 || id == 0x409 || id == 0x419)
                match = layouts[i];
        }
        return match != 0 && PostMessageW(Focus, 0x0050, 0, match);
    }

    private static Input Key(ushort key, bool up) =>
        new() { Type = 1, VirtualKey = key, Flags = up ? 2u : 0u };

    // INPUT has an eight-byte aligned union. The x64 mouse member sets its total size.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)] internal uint Type;
        [FieldOffset(8)] internal ushort VirtualKey;
        [FieldOffset(10)] internal ushort ScanCode;
        [FieldOffset(12)] internal uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ThreadInfo
    {
        internal uint Size, Flags;
        internal nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref ThreadInfo info);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern nint GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int count, [Out] nint[]? layouts);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
}

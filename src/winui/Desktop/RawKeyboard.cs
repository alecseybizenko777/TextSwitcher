using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace TextSwitcher.Desktop;

internal sealed class RawKeyboard : NativeWindow, IDisposable
{
    private const int RawInputMessage = 0x00FF;
    private const int OpenSettingsMessage = 0x8001;
    private const string WindowName = "TextSwitcher.WinUI.MessageWindow";
    private HotkeyGesture gesture;
    private readonly Action<ConversionAction> onAction;
    private readonly Action<uint> onSpace;
    private readonly Action onOpenSettings;
    private readonly Func<bool> isBusy;
    private bool registered;
    private bool autoReplacement;
    private bool spacePressed;
    private volatile uint inputVersion;
    internal uint InputVersion => inputVersion;

    internal RawKeyboard(DesktopSettings settings, Action<ConversionAction> onAction,
        Action<uint> onSpace, Action onOpenSettings, Func<bool> isBusy)
    {
        gesture = new HotkeyGesture(settings.LayoutHotkey, settings.CaseHotkey, settings.Sequential);
        this.onAction = onAction;
        this.onSpace = onSpace;
        this.onOpenSettings = onOpenSettings;
        this.isBusy = isBusy;
        CreateHandle(new CreateParams { Caption = WindowName });
    }

    internal void Configure(DesktopSettings settings)
    {
        bool listen = settings.AutoReplacementEnabled ||
            settings.Enabled && (settings.LayoutHotkey.Enabled || settings.CaseHotkey.Enabled);
        if (listen != registered)
        {
            var device = new Device
            {
                UsagePage = 1,
                Usage = 6,
                Flags = listen ? 0x100u : 1u,
                Target = listen ? Handle : 0
            };
            if (!RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<Device>()))
                throw new Win32Exception();
            registered = listen;
        }
        gesture = new HotkeyGesture(settings.LayoutHotkey, settings.CaseHotkey, settings.Sequential);
        autoReplacement = settings.AutoReplacementEnabled;
        spacePressed = false;
        inputVersion++;
    }

    internal static void SignalExisting()
    {
        nint window = FindWindowExW(0, 0, null, WindowName);
        if (window != 0)
            PostMessageW(window, OpenSettingsMessage, 0, 0);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == OpenSettingsMessage)
            onOpenSettings();
        else if (message.Msg == RawInputMessage && registered)
        {
            uint size = (uint)Marshal.SizeOf<KeyboardInput>();
            uint headerSize = (uint)Marshal.SizeOf<Header>();
            uint received = GetRawInputData(message.LParam, 0x10000003, out var input, ref size, headerSize);
            if (received >= headerSize + 16 && received <= Marshal.SizeOf<KeyboardInput>() &&
                input.Header.Type == 1)
            {
                int key = input.Key switch
                {
                    0x10 => input.ScanCode == 0x36 ? 0xA1 : 0xA0,
                    0x11 => (input.Flags & 2) != 0 ? 0xA3 : 0xA2,
                    0x12 => (input.Flags & 2) != 0 ? 0xA5 : 0xA4,
                    _ => input.Key
                };

                if (key is > 0 and < 255)
                {
                    bool down = (input.Flags & 1) == 0;
                    if (down)
                        inputVersion++;
                    if (gesture.Update(key, down) is { } action && !isBusy())
                        onAction(action);
                    else if (autoReplacement && key == 0x20)
                    {
                        if (down)
                            spacePressed = !gesture.HasModifiers;
                        else if (spacePressed && !gesture.HasModifiers && !isBusy())
                            onSpace(InputVersion);
                    }
                    if ((key == 0x20 && !down) || (key != 0x20 && down))
                        spacePressed = false;
                }
            }
        }
        base.WndProc(ref message);
    }

    public void Dispose()
    {
        if (registered)
        {
            var device = new Device { UsagePage = 1, Usage = 6, Flags = 1 };
            RegisterRawInputDevices(ref device, 1, (uint)Marshal.SizeOf<Device>());
            registered = false;
        }
        DestroyHandle();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Device { internal ushort UsagePage, Usage; internal uint Flags; internal nint Target; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header { internal uint Type, Size; internal nint Device, Message; }

    // The full x64 RAWINPUT union is larger than its keyboard member.
    [StructLayout(LayoutKind.Sequential, Size = 48)]
    private struct KeyboardInput
    {
        internal Header Header;
        internal ushort ScanCode, Flags, Reserved, Key;
        internal uint Message, ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(ref Device device, uint count, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(nint raw, uint command, out KeyboardInput input, ref uint size, uint headerSize);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint FindWindowExW(nint parent, nint after, string? windowClass, string title);

    [DllImport("user32.dll")]
    private static extern bool PostMessageW(nint window, uint message, nint wParam, nint lParam);
}

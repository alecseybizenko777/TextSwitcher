using System;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using TextSwitcher.Desktop;
using XamlApplication = Microsoft.UI.Xaml.Application;

namespace TextSwitcher;

public sealed partial class PrototypeApp : XamlApplication
{
    private SettingsWindow? window;
    private NotifyIcon? tray;
    private ContextMenuStrip? menu;
    private Icon? icon;
    private Icon? windowIcon;
    private Mutex? instance;
    private RawKeyboard? keyboard;
    private DesktopSettings? settings;
    private string hotkeyStatus = "";
    private bool hotkeyError;
    private bool busy;
    private bool autoReplacementRunning;
    private bool exiting;

    public PrototypeApp() => InitializeComponent();

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        instance = new Mutex(true, @"Local\TextSwitcher.Native.Windows", out bool firstInstance);
        if (!firstInstance)
        {
            RawKeyboard.SignalExisting();
            instance.Dispose();
            instance = null;
            Exit();
            return;
        }

        settings = DesktopSettings.Load();
        DispatcherQueue dispatcher = DispatcherQueue.GetForCurrentThread();
        windowIcon = LoadIcon("TextSwitcher.ico");
        icon = settings.DarkTheme
            ? settings.Enabled ? LoadIcon("icon_dark_on.ico") : windowIcon
            : LoadIcon(settings.Enabled ? "icon_white_on.ico" : "icon_white_off.ico");

        menu = new ContextMenuStrip();
        menu.Items.Add(Text("Настройки", "Settings"), null, (_, _) => OpenSettings());
        var startup = new ToolStripMenuItem(Text("Автозапуск Windows", "Start with Windows"));
        startup.Click += (_, _) => ToggleAutostart(startup);
        menu.Items.Add(startup);
        menu.Opening += (_, _) =>
        {
            try { startup.Checked = DesktopSettings.AutostartEnabled(); }
            catch (Exception error) when (error is UnauthorizedAccessException or System.IO.IOException)
            {
                startup.Enabled = false;
                Notify(error.Message, error: true);
            }
        };
        menu.Items.Add(Text("Выход", "Exit"), null, (_, _) => ExitPrototype());
        tray = new NotifyIcon
        {
            Icon = icon,
            Text = "TextSwitcher",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => OpenSettings();

        keyboard = new RawKeyboard(settings, action =>
        {
            if (window?.TryHandlePreviewHotkey(action) == true)
                return;
            if (WindowInput.Capture() is { } target)
                dispatcher.TryEnqueue(() => ApplyToSelection(action, target));
            else
                dispatcher.TryEnqueue(() => SetHotkeyStatus(Text(
                    "Сочетание распознано. Выделите текст во внешнем редакторе.",
                    "Shortcut received. Select text in another editor.")));
        }, inputVersion =>
        {
            if (WindowInput.Capture() is { } target)
                dispatcher.TryEnqueue(() => ApplyAutoReplacement(target, inputVersion));
        }, () =>
        {
            if (!settings.StartInTray && !exiting)
                dispatcher.TryEnqueue(OpenSettings);
        }, () => busy || exiting);
        try { keyboard.Configure(settings); SetListeningStatus(settings); }
        catch (Win32Exception error)
        {
            SetHotkeyStatus(Text("Не удалось включить глобальные сочетания: ",
                "Could not enable global shortcuts: ") + error.Message, error: true);
            Notify(hotkeyStatus, error: true);
        }

        string[] commandLine = Environment.GetCommandLineArgs();
        if (Array.Exists(commandLine, arg => arg == "--settings") ||
            (!settings.StartInTray && !Array.Exists(commandLine, arg => arg == "--tray")))
            OpenSettings();
    }

    private string Text(string russian, string english) => settings?.English == true ? english : russian;

    private async void ApplyAutoReplacement(WindowInput target, uint inputVersion)
    {
        if (autoReplacementRunning || settings is not { AutoReplacementEnabled: true } current)
            return;

        bool CanEdit() => !busy && !exiting && ReferenceEquals(settings, current) &&
            keyboard?.InputVersion == inputVersion && target.IsCurrent() && WindowInput.ModifiersReleased();

        autoReplacementRunning = true;
        try
        {
            await System.Threading.Tasks.Task.Delay(35);
            if (!CanEdit())
                return;

            await System.Threading.Tasks.Task.Run(() =>
            {
                if (!EditAutoReplacement.TryReplace(target, current.ReplacementRules, CanEdit) && CanEdit())
                    AutomationAutoReplacement.TryReplace(target, current.ReplacementRules, CanEdit);
            });
        }
        finally { autoReplacementRunning = false; }
    }

    private static Icon LoadIcon(string name)
    {
        using var resource = typeof(PrototypeApp).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing icon resource: {name}");
        return new Icon(resource);
    }

    private void ToggleAutostart(ToolStripMenuItem item)
    {
        try
        {
            bool enable = !DesktopSettings.AutostartEnabled();
            SetAutostart(enable);
            item.Checked = enable;
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.IO.IOException or InvalidOperationException)
        {
            Notify(error.Message, error: true);
        }
    }

    private async void ApplyToSelection(ConversionAction action, WindowInput target)
    {
        if (busy || exiting || keyboard is null || settings is null)
            return;

        busy = true;
        SetHotkeyStatus(action == ConversionAction.Layout
            ? Text("Сочетание раскладки распознано. Читаю выделенный текст…", "Layout shortcut received. Reading the selection…")
            : Text("Сочетание регистра распознано. Читаю выделенный текст…", "Case shortcut received. Reading the selection…"));
        try
        {
            string warning = await new ClipboardSelection(keyboard.Handle, settings).ConvertAsync(target, action);
            bool hasWarning = warning.Length != 0;
            SetHotkeyStatus(Text("Обработка выделения завершена.", "Selection processing completed."));
            if (hasWarning)
                System.Diagnostics.Trace.TraceWarning(warning);
            else if (settings.Notifications)
                Notify(Text("Преобразование выделенного текста завершено.", "Selection conversion completed."));
        }
        catch (Exception failure) when (failure is Win32Exception or InvalidOperationException or ArgumentException)
        {
            SetListeningStatus(settings);
            System.Diagnostics.Trace.TraceWarning(failure.Message);
        }
        finally
        {
            busy = false;
            if (exiting)
                ExitPrototype();
        }
    }

    private void Notify(string message, bool error = false) =>
        tray?.ShowBalloonTip(3500, "TextSwitcher", message, error ? ToolTipIcon.Warning : ToolTipIcon.Info);

    private void SetHotkeyStatus(string message, bool error = false)
    {
        hotkeyStatus = message;
        hotkeyError = error;
        window?.ShowHotkeyStatus(message, error);
    }

    private void SetListeningStatus(DesktopSettings current)
    {
        bool active = current.Enabled && (current.LayoutHotkey.Enabled || current.CaseHotkey.Enabled);
        SetHotkeyStatus(active ? Text("Глобальные сочетания включены.", "Global shortcuts are enabled.")
            : Text("Глобальные сочетания выключены.", "Global shortcuts are disabled."));
    }

    private void SetAutostart(bool enabled)
    {
        DesktopSettings.SetAutostart(enabled);
        window?.ShowAutostart(enabled);
    }

    private void ApplySettings(DesktopSettings updated)
    {
        if (busy || exiting || settings is not { } previous || keyboard is null)
            throw new InvalidOperationException(Text("Дождитесь окончания операции.", "Wait until the operation completes."));

        bool shortcutsChanged = updated.Enabled != previous.Enabled || updated.Sequential != previous.Sequential ||
            updated.AutoReplacementEnabled != previous.AutoReplacementEnabled ||
            updated.LayoutHotkey != previous.LayoutHotkey || updated.CaseHotkey != previous.CaseHotkey;
        if (shortcutsChanged)
            keyboard.Configure(updated);
        try { updated.Save(); }
        catch
        {
            if (shortcutsChanged)
                keyboard.Configure(previous);
            throw;
        }
        settings = updated;
        if (tray is not null && (previous.Enabled != updated.Enabled || previous.DarkTheme != updated.DarkTheme))
        {
            Icon? oldIcon = icon;
            icon = updated.DarkTheme
                ? updated.Enabled ? LoadIcon("icon_dark_on.ico") : windowIcon
                : LoadIcon(updated.Enabled ? "icon_white_on.ico" : "icon_white_off.ico");
            tray.Icon = icon;
            if (oldIcon != windowIcon)
                oldIcon?.Dispose();
        }
        if (shortcutsChanged)
            SetListeningStatus(updated);
    }

    private void OpenSettings()
    {
        if (window is null)
        {
            if (settings is null)
                return;
            window = new SettingsWindow(settings, ApplySettings, SetAutostart);
            window.ShowHotkeyStatus(hotkeyStatus, hotkeyError);
            if (windowIcon is not null)
                window.AppWindow.SetIcon(Microsoft.UI.Win32Interop.GetIconIdFromIcon(windowIcon.Handle));
            window.AppWindow.Closing += (_, args) =>
            {
                if (exiting)
                    return;

                args.Cancel = true;
                window.AppWindow.Hide();
            };
        }

        try { window.ShowAutostart(DesktopSettings.AutostartEnabled()); }
        catch (Exception error) when (error is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException)
        {
            window.ShowAutostartError(error.Message);
        }
        window.AppWindow.Show();
        window.Activate();
    }

    private void ExitPrototype()
    {
        exiting = true;
        if (busy)
            return;
        keyboard?.Dispose();
        tray?.Dispose();
        menu?.Dispose();
        window?.Close();
        if (icon != windowIcon)
            icon?.Dispose();
        windowIcon?.Dispose();
        instance?.ReleaseMutex();
        instance?.Dispose();
        Exit();
    }
}

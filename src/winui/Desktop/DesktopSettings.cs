using System;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Win32;
using TextSwitcher.Conversion;

namespace TextSwitcher.Desktop;

internal sealed record DesktopSettings(
    bool Enabled, bool StartInTray, bool Notifications, bool English, bool DarkTheme, bool Sequential,
    bool SwitchLanguage, Direction Direction, CaseMode CaseMode, LayoutOptions Layout, bool UseCustomMappings,
    Hotkey LayoutHotkey, Hotkey CaseHotkey)
{
    private const string SettingsPath = @"Software\TextSwitcher";
    private const string ReplacementRulesKey = "ReplacementRules";
    private const string LayoutRulesKey = "LayoutSymbolRules";
    internal ReplacementRule[] ReplacementRules { get; init; } = [];
    internal ReplacementRule[] LayoutSymbolRules { get; init; } = [];
    internal WindowLimits Limits { get; init; } = new();
    internal bool UseExceptions { get; init; }
    internal bool AutoReplacementEnabled => Enabled && UseExceptions && ReplacementRules.Length != 0;
    private const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "TextSwitcher";
    internal LayoutOptions ActiveLayout
    {
        get
        {
            var rules = new Dictionary<char, char>();
            foreach (ReplacementRule rule in LayoutSymbolRules)
            {
                if (rule?.From is { Length: 1 } from && rule.To is { Length: 1 } to &&
                    !char.IsSurrogate(from[0]) && !char.IsSurrogate(to[0]))
                    rules.TryAdd(from[0], to[0]);
            }
            return (UseCustomMappings ? Layout : new LayoutOptions(Layout.PreservePunctuation)) with
                { SymbolRules = rules };
        }
    }

    internal static DesktopSettings Load()
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsPath);
        int Read(string name, int fallback) => key?.GetValue(name) is int value ? value : fallback;
        bool Flag(string name, bool fallback = true) => Read(name, fallback ? 1 : 0) != 0;

        Hotkey ReadHotkey(string prefix, int defaultModifiers)
        {
            object? modifiers = key?.GetValue(prefix + "HotkeyModifiers");
            object? virtualKey = key?.GetValue(prefix + "HotkeyVirtualKey");
            if (prefix == "Layout" && (modifiers is null || virtualKey is null) &&
                Read("HotkeyVirtualKey", 0) is > 0 and <= 255)
            {
                modifiers = key?.GetValue("HotkeyModifiers");
                virtualKey = key?.GetValue("HotkeyVirtualKey");
            }

            bool enabled = Flag(prefix + "HotkeyEnabled");
            if (modifiers is int mask && virtualKey is int code)
            {
                var stored = new Hotkey(mask, code, enabled);
                if (stored.IsValid)
                    return stored;
            }
            return new Hotkey(defaultModifiers, 0, enabled);
        }

        string english = key?.GetValue("CustomEnglishKeys") as string ?? "";
        string russian = key?.GetValue("CustomRussianKeys") as string ?? "";
        bool custom = Flag("UseCustomMappings", false) && LayoutConverter.IsValidCustomMapping(english, russian);
        var layout = new LayoutOptions(Flag("PreservePunctuation", false), english, russian);
        int direction = Read("Direction", 2);
        int caseMode = Read("CaseMode", 4);
        return new DesktopSettings(Flag("Enabled"), Flag("StartInTray"), Flag("ShowNotifications"),
            Flag("EnglishUi", false), Flag("DarkTheme"), Flag("SequentialHotkeys", false), Flag("SwitchInputLanguage"),
            direction is >= 0 and <= 2 ? (Direction)direction : Direction.Detect,
            caseMode is >= 0 and <= 4 ? (CaseMode)caseMode : CaseMode.ToggleCase,
            layout, custom, ReadHotkey("Layout", 3), ReadHotkey("Case", 6))
        {
            ReplacementRules = ReadReplacementRules(key?.GetValue(ReplacementRulesKey) as string),
            LayoutSymbolRules = ReadReplacementRules(key?.GetValue(LayoutRulesKey) as string),
            Limits = WindowLimits.Restore(Flag("LimitMin", true), Read("MinWidth", 600), Read("MinHeight", 750),
                Flag("LimitMax", false), Read("MaxWidth", 1200), Read("MaxHeight", 900)),
            UseExceptions = Flag("UseExceptions", false)
        };
    }

    private static ReplacementRule[] ReadReplacementRules(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return [];
        try { return JsonSerializer.Deserialize<ReplacementRule[]>(value) ?? []; }
        catch (JsonException) { return []; }
    }

    internal void Save()
    {
        using var key = Registry.CurrentUser.CreateSubKey(SettingsPath);
        void WriteHotkey(string prefix, Hotkey hotkey)
        {
            key.SetValue(prefix + "HotkeyModifiers", hotkey.Modifiers);
            key.SetValue(prefix + "HotkeyVirtualKey", hotkey.Key);
            key.SetValue(prefix + "HotkeyEnabled", hotkey.Enabled ? 1 : 0);
        }

        WriteHotkey("Layout", LayoutHotkey);
        WriteHotkey("Case", CaseHotkey);
        key.SetValue("Enabled", Enabled ? 1 : 0);
        key.SetValue("SequentialHotkeys", Sequential ? 1 : 0);
        key.SetValue("ShowNotifications", Notifications ? 1 : 0);
        key.SetValue("DarkTheme", DarkTheme ? 1 : 0);
        key.SetValue("StartInTray", StartInTray ? 1 : 0);
        key.SetValue("Direction", (int)Direction);
        key.SetValue("CaseMode", (int)CaseMode);
        key.SetValue("SwitchInputLanguage", SwitchLanguage ? 1 : 0);
        key.SetValue("PreservePunctuation", Layout.PreservePunctuation ? 1 : 0);
        key.SetValue("UseCustomMappings", UseCustomMappings ? 1 : 0);
        key.SetValue("CustomEnglishKeys", Layout.CustomEnglishKeys ?? "");
        key.SetValue("CustomRussianKeys", Layout.CustomRussianKeys ?? "");
        key.SetValue(ReplacementRulesKey, JsonSerializer.Serialize(ReplacementRules));
        key.SetValue(LayoutRulesKey, JsonSerializer.Serialize(LayoutSymbolRules));
        key.SetValue("LimitMin", Limits.Minimum ? 1 : 0);
        key.SetValue("MinWidth", Limits.MinWidth);
        key.SetValue("MinHeight", Limits.MinHeight);
        key.SetValue("LimitMax", Limits.Maximum ? 1 : 0);
        key.SetValue("MaxWidth", Limits.MaxWidth);
        key.SetValue("MaxHeight", Limits.MaxHeight);
        key.SetValue("UseExceptions", UseExceptions ? 1 : 0);
    }

    internal static bool AutostartEnabled()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunPath);
        return run?.GetValue(RunName) is string { Length: > 0 };
    }

    internal static void SetAutostart(bool enabled)
    {
        using var run = enabled ? Registry.CurrentUser.CreateSubKey(RunPath)
            : Registry.CurrentUser.OpenSubKey(RunPath, writable: true);
        if (enabled)
        {
            string path = Environment.ProcessPath ?? throw new InvalidOperationException("Executable path unavailable.");
            run!.SetValue(RunName, $"\"{path}\"", RegistryValueKind.String);
        }
        else
        {
            run?.DeleteValue(RunName, throwOnMissingValue: false);
        }
    }
}

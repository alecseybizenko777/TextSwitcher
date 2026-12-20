using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Security;
using System.Runtime.InteropServices;
using System.Diagnostics;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TextSwitcher.Conversion;
using TextSwitcher.Desktop;
using Windows.Graphics;

namespace TextSwitcher;

public sealed class ReplacementDraft
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
}

public sealed partial class SettingsWindow : Window
{
    private readonly Action<DesktopSettings> applySettings;
    private readonly Action<bool> setAutostart;
    private readonly ObservableCollection<ReplacementDraft> replacements = [];
    private readonly ObservableCollection<ReplacementDraft> layoutRules = [];
    private DesktopSettings saved;
    private string currentPage = "general";
    private bool autostartEnabled;

    internal SettingsWindow(DesktopSettings settings, Action<DesktopSettings> applySettings, Action<bool> setAutostart)
    {
        saved = settings;
        this.applySettings = applySettings;
        this.setAutostart = setAutostart;
        InitializeComponent();
        ApplyTheme();
        EnableSwitcher.IsChecked = settings.Enabled;
        Notifications.IsChecked = settings.Notifications;
        UseExceptions.IsChecked = settings.UseExceptions;
        DirectionChoice.SelectedIndex = (int)settings.Direction;
        CaseChoice.SelectedIndex = (int)settings.CaseMode;
        SwitchLanguage.IsChecked = settings.SwitchLanguage;
        PreserveSymbols.IsChecked = settings.Layout.PreservePunctuation;
        EnglishKeys.Text = settings.Layout.CustomEnglishKeys ?? "";
        RussianKeys.Text = settings.Layout.CustomRussianKeys ?? "";
        UseCustomMappings.IsChecked = settings.UseCustomMappings;
        Sequential.IsChecked = settings.Sequential;
        StartInTray.IsChecked = settings.StartInTray;
        ShowBindings(settings.LayoutHotkey, settings.CaseHotkey);
        foreach (ReplacementRule rule in settings.ReplacementRules)
        {
            if (rule is not null)
                replacements.Add(new ReplacementDraft { From = rule.From ?? "", To = rule.To ?? "" });
        }
        ReplacementTable.ItemsSource = replacements;
        foreach (ReplacementRule rule in settings.LayoutSymbolRules)
        {
            if (rule is not null)
                layoutRules.Add(new ReplacementDraft { From = rule.From ?? "", To = rule.To ?? "" });
        }
        LayoutRuleTable.ItemsSource = layoutRules;
        UpdateEmptyReplacements();
        Menu.SelectedItem = GeneralItem;
        WindowLimits limits = settings.Limits;
        LimitMin.IsChecked = limits.Minimum;
        LimitMax.IsChecked = limits.Maximum;
        MinWidthInput.Value = limits.MinWidth;
        MinHeightInput.Value = limits.MinHeight;
        MaxWidthInput.Value = limits.MaxWidth;
        MaxHeightInput.Value = limits.MaxHeight;
        UpdateLimitsVisibility();
        ApplyLimits(new SizeInt32(600, 750));
    }

    private void OpenReleases(object sender, RoutedEventArgs args) =>
        Process.Start(new ProcessStartInfo("https://github.com/alecseybizenko777/TextSwitcher/releases")
        { UseShellExecute = true });

    private void Navigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem { Tag: string page } item)
            return;

        currentPage = page;
        sender.IsPaneOpen = false;
        sender.Header = item.Content;
        GeneralPage.Visibility = VisibleWhen(page == "general");
        ExceptionsPage.Visibility = VisibleWhen(page == "exceptions");
        ConversionPage.Visibility = VisibleWhen(page == "conversion");
        ShortcutsPage.Visibility = VisibleWhen(page == "shortcuts");
        StartupPage.Visibility = VisibleWhen(page == "startup");
        PreviewPage.Visibility = VisibleWhen(page == "preview");
        AboutPage.Visibility = VisibleWhen(page == "about");
        SaveButton.Visibility = VisibleWhen(page is not ("preview" or "about"));
        SettingsStatus.IsOpen = false;
        PageScroll.ChangeView(null, 0, null, disableAnimation: true);
        DispatcherQueue.TryEnqueue(EqualizeVisibleCards);
    }

    private static Visibility VisibleWhen(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private void CloseMenu(NavigationView sender, NavigationViewItemInvokedEventArgs args) =>
        sender.IsPaneOpen = false;

    private void HideToTray(object sender, RoutedEventArgs args)
    {
        Menu.IsPaneOpen = false;
        AppWindow.Hide();
    }

    private void ApplyTheme()
    {
        Menu.RequestedTheme = saved.DarkTheme ? ElementTheme.Dark : ElementTheme.Light;
        ThemeIcon.Glyph = saved.DarkTheme ? "\uE706" : "\uE708";
        var bar = AppWindow.TitleBar;
        if (!AppWindowTitleBar.IsCustomizationSupported())
            return;
        var background = saved.DarkTheme ? Windows.UI.Color.FromArgb(255, 32, 32, 32)
                                         : Windows.UI.Color.FromArgb(255, 250, 250, 250);
        var foreground = saved.DarkTheme ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black;
        bar.BackgroundColor = bar.ButtonBackgroundColor = background;
        bar.InactiveBackgroundColor = bar.ButtonInactiveBackgroundColor = background;
        bar.ForegroundColor = bar.ButtonForegroundColor = foreground;
    }

    private void ToggleTheme(object sender, RoutedEventArgs args)
    {
        try
        {
            DesktopSettings updated = saved with { DarkTheme = !saved.DarkTheme };
            applySettings(updated);
            saved = updated;
            ApplyTheme();
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            ShowSettingsStatus(error.Message, error: true);
        }
    }

    private void PageSizeChanged(object sender, SizeChangedEventArgs args) => ArrangePages();

    private void ArrangePages()
    {
        if (PageContent is null || FooterContent is null || GeneralPage is null)
            return;
        double available = Math.Max(280, PageScroll.ActualWidth - 8);
        bool wide = available >= 1040;
        double width = Math.Min(available, wide ? 1200 : 620);
        PageContent.Width = width;
        FooterContent.Width = width;
        foreach (StackPanel page in new[] { GeneralPage, ExceptionsPage, ConversionPage, ShortcutsPage })
        {
            page.Orientation = wide ? Orientation.Horizontal : Orientation.Vertical;
            int count = page.Children.Count;
            foreach (UIElement element in page.Children)
                if (element is Border card)
                {
                    card.Width = wide ? (width - 12 * (count - 1) - 48) / count : width - 48;
                    card.VerticalAlignment = VerticalAlignment.Top;
                    card.MinHeight = 0;
                }
        }
        DispatcherQueue.TryEnqueue(EqualizeVisibleCards);
        foreach (StackPanel page in new[] { StartupPage, PreviewPage, AboutPage })
            foreach (UIElement element in page.Children)
                if (element is Border card)
                    card.Width = Math.Min(width - 48, 720);
    }

    private void EqualizeVisibleCards()
    {
        if (PageScroll.ActualWidth < 1040)
            return;
        StackPanel page = currentPage switch
        {
            "general" => GeneralPage,
            "exceptions" => ExceptionsPage,
            "conversion" => ConversionPage,
            "shortcuts" => ShortcutsPage,
            _ => GeneralPage
        };
        if (page.Visibility != Visibility.Visible)
            return;
        var cards = new System.Collections.Generic.List<Border>();
        double height = 0;
        foreach (UIElement element in page.Children)
            if (element is Border card)
            {
                card.MinHeight = 0;
                card.Measure(new Windows.Foundation.Size(card.Width, double.PositiveInfinity));
                height = Math.Max(height, card.DesiredSize.Height);
                cards.Add(card);
            }
        foreach (Border card in cards)
            card.MinHeight = height;
    }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();

    internal bool TryHandlePreviewHotkey(ConversionAction action)
    {
        if (currentPage != "preview" || Input.FocusState == FocusState.Unfocused ||
            GetForegroundWindow() != Microsoft.UI.Win32Interop.GetWindowFromWindowId(AppWindow.Id))
            return false;
        int start = Input.SelectionStart;
        int length = Input.SelectionLength;
        string source = length > 0 ? Input.Text.Substring(start, length) : Input.Text;
        if (source.Length == 0)
            return true;
        string result;
        if (action == ConversionAction.Layout)
        {
            Direction direction = saved.Direction == Direction.Detect
                ? LayoutConverter.DetectDirection(source) : saved.Direction;
            if (direction == Direction.Detect)
                return true;
            result = LayoutConverter.Convert(source, direction, saved.ActiveLayout);
        }
        else
            result = CaseConverter.Convert(source, saved.CaseMode);
        Input.Text = length > 0 ? Input.Text[..start] + result + Input.Text[(start + length)..] : result;
        Input.SelectionStart = length > 0 ? start + result.Length : result.Length;
        Input.SelectionLength = 0;
        Result.Text = Input.Text;
        return true;
    }

    private void UpdateLimits(object sender, RoutedEventArgs args)
    {
        if (MaxFields is not null)
            UpdateLimitsVisibility();
    }

    private void UpdateLimitsVisibility()
    {
        MinFields.Visibility = VisibleWhen(LimitMin.IsChecked == true);
        MaxFields.Visibility = VisibleWhen(LimitMax.IsChecked == true);
    }

    private WindowLimits ReadLimits()
    {
        static int Pixels(double value)
        {
            if (!(value >= 1 && value <= int.MaxValue) || value != Math.Truncate(value))
                throw new InvalidOperationException("Укажите размеры в целых положительных пикселях.");
            return (int)value;
        }

        bool min = LimitMin.IsChecked == true, max = LimitMax.IsChecked == true;
        var limits = new WindowLimits(min,
            min ? Pixels(MinWidthInput.Value) : saved.Limits.MinWidth,
            min ? Pixels(MinHeightInput.Value) : saved.Limits.MinHeight, max,
            max ? Pixels(MaxWidthInput.Value) : saved.Limits.MaxWidth,
            max ? Pixels(MaxHeightInput.Value) : saved.Limits.MaxHeight);
        if (!limits.Valid)
            throw new InvalidOperationException("Максимальные размеры должны быть не меньше минимальных.");
        double scale = Menu.XamlRoot.RasterizationScale;
        if (max && (limits.MaxWidth < 340 * scale || limits.MaxHeight < 320 * scale))
            throw new InvalidOperationException($"Для доступа к настройкам укажите максимум не меньше {Math.Ceiling(340 * scale)} × {Math.Ceiling(320 * scale)} пикселей.");
        return limits;
    }

    private void ApplyLimits(SizeInt32 size)
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter)
            return;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        WindowLimits limits = saved.Limits;
        presenter.PreferredMaximumWidth = presenter.PreferredMaximumHeight = null;
        presenter.PreferredMinimumWidth = limits.Minimum ? Math.Min(limits.MinWidth, work.Width) : null;
        presenter.PreferredMinimumHeight = limits.Minimum ? Math.Min(limits.MinHeight, work.Height) : null;
        presenter.PreferredMaximumWidth = limits.Maximum ? limits.MaxWidth : null;
        presenter.PreferredMaximumHeight = limits.Maximum ? limits.MaxHeight : null;
        if (limits.Maximum && presenter.State == OverlappedPresenterState.Maximized)
            presenter.Restore();
        presenter.IsMaximizable = !limits.Maximum;
        if (presenter.State == OverlappedPresenterState.Restored)
        {
            var fit = limits.Fit(size.Width, size.Height, work.Width, work.Height);
            AppWindow.Resize(new SizeInt32(fit.Width, fit.Height));
        }
    }

    private void UpdateMappingFields(object sender, RoutedEventArgs args)
    {
        if (MappingFields is not null)
            MappingFields.Visibility = VisibleWhen(UseCustomMappings.IsChecked == true);
    }

    private void ShowBindings(Hotkey layout, Hotkey changeCase)
    {
        LayoutShortcut.Text = HotkeyText.Format(layout);
        CaseShortcut.Text = HotkeyText.Format(changeCase);
        EnableLayoutShortcut.IsChecked = layout.Enabled;
        EnableCaseShortcut.IsChecked = changeCase.Enabled;
    }

    private void ResetShortcuts(object sender, RoutedEventArgs args)
    {
        ShowBindings(new Hotkey(3, 0, true), new Hotkey(6, 0, true));
        ShowSettingsStatus("Сохраните изменения, чтобы применить сочетания по умолчанию.");
    }

    private void SavePage(object sender, RoutedEventArgs args)
    {
        try
        {
            DesktopSettings updated = currentPage switch
            {
                "general" => saved with
                {
                    Enabled = EnableSwitcher.IsChecked == true,
                    Notifications = Notifications.IsChecked == true,
                    Limits = ReadLimits()
                },
                "conversion" => ReadConversionSettings(),
                "exceptions" => saved with
                {
                    UseExceptions = UseExceptions.IsChecked == true,
                    ReplacementRules = ReadReplacements(replacements, symbols: false),
                    LayoutSymbolRules = ReadReplacements(layoutRules, symbols: true)
                },
                "shortcuts" => ReadShortcutSettings(),
                "startup" => saved with { StartInTray = StartInTray.IsChecked == true },
                _ => saved
            };

            applySettings(updated);
            bool resize = saved.Limits != updated.Limits;
            saved = updated;
            if (resize)
                ApplyLimits(AppWindow.Size);
            ApplyTheme();
            if (currentPage == "shortcuts")
                ShowBindings(saved.LayoutHotkey, saved.CaseHotkey);
            ShowSettingsStatus("Настройки сохранены.");
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            ShowSettingsStatus(error.Message, error: true);
        }
    }

    private void AddReplacement(object sender, RoutedEventArgs args)
    {
        replacements.Add(new ReplacementDraft());
        UpdateEmptyReplacements();
        DispatcherQueue.TryEnqueue(EqualizeVisibleCards);
    }

    private void AddLayoutRule(object sender, RoutedEventArgs args)
    {
        layoutRules.Add(new ReplacementDraft());
        UpdateEmptyReplacements();
        DispatcherQueue.TryEnqueue(EqualizeVisibleCards);
    }

    private void RemoveReplacement(object sender, RoutedEventArgs args)
    {
        if (sender is Button { DataContext: ReplacementDraft row } && !replacements.Remove(row))
            layoutRules.Remove(row);
        UpdateEmptyReplacements();
        DispatcherQueue.TryEnqueue(EqualizeVisibleCards);
    }

    private void UpdateEmptyReplacements()
    {
        EmptyReplacements.Visibility = VisibleWhen(replacements.Count == 0);
        EmptyLayoutRules.Visibility = VisibleWhen(layoutRules.Count == 0);
    }

    private static ReplacementRule[] ReadReplacements(IList<ReplacementDraft> rows, bool symbols)
    {
        var triggers = new HashSet<string>(symbols ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        var rules = new List<ReplacementRule>(rows.Count);
        string table = symbols ? "Правила замены" : "Автозамена";
        for (int i = 0; i < rows.Count; i++)
        {
            ReplacementDraft row = rows[i];
            string from = row.From.Trim();
            if (from.Length == 0 && row.To.Length == 0)
                continue;
            if (from.Length == 0 || string.IsNullOrWhiteSpace(row.To))
                throw new InvalidOperationException($"«{table}», строка {i + 1}: заполните оба поля.");
            if (symbols && (from.Length != 1 || row.To.Length != 1 ||
                char.IsSurrogate(from[0]) || char.IsSurrogate(row.To[0])))
                throw new InvalidOperationException($"«{table}», строка {i + 1}: введите по одному символу.");
            if (!triggers.Add(from))
                throw new InvalidOperationException($"«{table}», строка {i + 1}: исходное значение уже указано.");
            rules.Add(new ReplacementRule(from, row.To));
        }
        return rules.ToArray();
    }

    private DesktopSettings ReadConversionSettings()
    {
        bool useMappings = UseCustomMappings.IsChecked == true;
        if (useMappings && !LayoutConverter.IsValidCustomMapping(EnglishKeys.Text, RussianKeys.Text))
            throw new InvalidOperationException("Введите одинаковое число уникальных символов в обоих полях.");

        return saved with
        {
            Direction = (Direction)DirectionChoice.SelectedIndex,
            CaseMode = (CaseMode)CaseChoice.SelectedIndex,
            SwitchLanguage = SwitchLanguage.IsChecked == true,
            UseCustomMappings = useMappings,
            Layout = new LayoutOptions(PreserveSymbols.IsChecked == true, EnglishKeys.Text, RussianKeys.Text)
        };
    }

    private DesktopSettings ReadShortcutSettings()
    {
        if (!HotkeyText.TryParse(LayoutShortcut.Text, EnableLayoutShortcut.IsChecked == true, out Hotkey layout) ||
            !HotkeyText.TryParse(CaseShortcut.Text, EnableCaseShortcut.IsChecked == true, out Hotkey changeCase))
            throw new InvalidOperationException("Укажите две клавиши-модификаторы или модификатор с другой клавишей.");
        if (layout.Enabled && changeCase.Enabled && layout == changeCase)
            throw new InvalidOperationException("Для раскладки и регистра нужны разные сочетания.");

        return saved with
        {
            LayoutHotkey = layout,
            CaseHotkey = changeCase,
            Sequential = Sequential.IsChecked == true
        };
    }

    private void ChangeAutostart(object sender, RoutedEventArgs args)
    {
        try
        {
            setAutostart(AutoStart.IsChecked == true);
            ShowSettingsStatus(autostartEnabled ? "Автозапуск включён." : "Автозапуск выключен.");
        }
        catch (Exception error) when (IsSettingsError(error))
        {
            AutoStart.IsChecked = autostartEnabled;
            ShowAutostartError(error.Message);
        }
    }

    internal void ShowAutostart(bool enabled)
    {
        autostartEnabled = enabled;
        AutoStart.IsChecked = enabled;
    }

    internal void ShowAutostartError(string message) =>
        ShowSettingsStatus("Не удалось обновить автозапуск: " + message, error: true);

    private static bool IsSettingsError(Exception error) => error is InvalidOperationException or
        Win32Exception or UnauthorizedAccessException or IOException or SecurityException;

    private void ShowSettingsStatus(string message, bool error = false) => ShowStatus(SettingsStatus, message, error);

    internal void ShowHotkeyStatus(string message, bool error = false) => ShowStatus(HotkeyStatus, message, error);

    private static void ShowStatus(InfoBar bar, string message, bool error)
    {
        bar.Severity = error ? InfoBarSeverity.Warning : InfoBarSeverity.Informational;
        bar.Message = message;
        bar.IsOpen = message.Length != 0;
    }

    private void ConvertLayout(object sender, RoutedEventArgs args)
    {
        Direction direction = saved.Direction;
        if (direction == Direction.Detect)
            direction = LayoutConverter.DetectDirection(Input.Text);
        if (direction == Direction.Detect)
        {
            Result.Text = "";
            return;
        }
        ShowResult(LayoutConverter.Convert(Input.Text, direction, saved.ActiveLayout));
    }

    private void ConvertCase(object sender, RoutedEventArgs args)
    {
        try
        {
            ShowResult(CaseConverter.Convert(Input.Text, saved.CaseMode));
        }
        catch (Win32Exception)
        {
            Result.Text = "";
        }
    }

    private void ShowResult(string text)
    {
        Result.Text = text;
    }
}

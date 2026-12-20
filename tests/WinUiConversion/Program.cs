using System;
using System.Collections.Generic;
using TextSwitcher.Conversion;
using TextSwitcher.Desktop;

RunLayoutCases();
RunCaseCases();
RunHotkeyCases();
RunHotkeySettingsCases();
RunClipboardVersionCases();
RunReplacementCases();
Check(new WindowLimits().Fit(300, 400, 1920, 1080) == (600, 750));
Check(new WindowLimits(false).Fit(300, 400, 1920, 1080) == (300, 400));
Check(new WindowLimits(Maximum: true).Fit(1800, 400, 1920, 1080) == (1200, 750));
Check(!new WindowLimits(Maximum: true, MaxHeight: 599).Valid);
Check(new WindowLimits().Fit(900, 600, 800, 500) == (800, 500));
Console.WriteLine("All WinUI conversion, hotkey, and clipboard version cases passed.");

static void RunReplacementCases()
{
    var symbols = new LayoutOptions(SymbolRules: new Dictionary<char, char> { ['.'] = '.' });
    Check(LayoutConverter.Convert("Ghbdtn.", Direction.EnglishToRussian, symbols) == "Привет.");
    Check(LayoutConverter.Convert("Руддщ.", Direction.RussianToEnglish, symbols) == "Hello.");
    Check(LayoutConverter.Convert("Ghbdtn.", Direction.EnglishToRussian) == "Приветю");
    var priorities = new LayoutOptions(true, ".", ",",
        new Dictionary<char, char> { ['.'] = '!' });
    Check(LayoutConverter.Convert("Ghbdtn.", Direction.EnglishToRussian, priorities) == "Привет!");

    ReplacementRule[] words = [new("gp", "ПК"), new("pi", "PI"), new("usb gp", "USB ПК")];
    Check(ReplacementRule.MatchBeforeSpace("gp ", 3, words)?.To == "ПК");
    Check(ReplacementRule.MatchBeforeSpace("before GP after", 10, words)?.To == "ПК");
    Check(ReplacementRule.MatchBeforeSpace("usb GP ", 7, words)?.To == "USB ПК");
    Check(ReplacementRule.MatchBeforeSpace("agp ", 4, words) is null);
    Check(ReplacementRule.MatchBeforeSpace("gp", 2, words) is null);
    ReplacementRule[] russian = [new("винда", "Windows")];
    Check(ReplacementRule.MatchBeforeSpace("винда ", 6, russian)?.To == "Windows");
    Check(ReplacementRule.MatchBeforeSpace("система Винда после", 14, russian)?.To == "Windows");
    Check(ReplacementRule.MatchBeforeSpace("подвинда ", 9, russian) is null);
}

static void RunClipboardVersionCases()
{
    var copy = new ClipboardVersion(100, 10, 500);
    Check(copy.Matches(new ClipboardVersion(100, 10)));
    Check(copy.Matches(new ClipboardVersion(100, 11, 500)));
    Check(!copy.Matches(new ClipboardVersion(100, 11, 600)));
    Check(!copy.Matches(new ClipboardVersion(200, 10, 500)));
    Check(!new ClipboardVersion(100, 10).Matches(new ClipboardVersion(100, 11)));
}

static void RunHotkeySettingsCases()
{
    Check(HotkeyText.TryParse(" ctrl + ALT ", true, out var layout) &&
        layout == new Hotkey(3, 0, true));
    Check(HotkeyText.TryParse("Ctrl + Shift + F9", false, out var changeCase) &&
        changeCase == new Hotkey(6, 0x78, false));
    Check(HotkeyText.TryParse(HotkeyText.Format(changeCase), false, out var roundTrip) &&
        roundTrip == changeCase);
    Check(HotkeyText.TryParse("Win + F24", true, out _));
    Check(!HotkeyText.TryParse("Ctrl", true, out _));
    Check(!HotkeyText.TryParse("Ctrl + Ctrl", true, out _));
    Check(!HotkeyText.TryParse("Ctrl + A + B", true, out _));
    Check(!HotkeyText.TryParse("Ctrl + VK_A2", true, out _));

    var gesture = new HotkeyGesture(layout, new Hotkey(6, 0, true), false);
    Check(gesture.Update('Q', true) is null); // An unrelated printable key before the chord.
    Check(gesture.Update(0xA2, true) is null);
    Check(gesture.Update(0xA4, true) is null);
    Check(gesture.Update(0xA4, false) is null);
    Check(gesture.Update(0xA2, false) == ConversionAction.Layout);
}

static void RunHotkeyCases()
{
    const int ctrl = 0xA2, rightCtrl = 0xA3, alt = 0xA4, shift = 0xA0;
    var layout = new Hotkey(3, 0, true);
    var changeCase = new Hotkey(6, 0, true);

    foreach (var (secondModifier, action) in new[]
    {
        (alt, ConversionAction.Layout),
        (shift, ConversionAction.Case)
    })
    foreach (bool sequential in new[] { false, true })
    {
        var gesture = new HotkeyGesture(layout, changeCase, sequential);
        Check(gesture.Update(ctrl, true) is null);
        Check(gesture.Update('A', true) is null);
        Check(gesture.Update('A', false) is null);
        Check(gesture.Update(secondModifier, true) is null);
        Check(gesture.Update(secondModifier, false) is null);
        Check(gesture.Update(ctrl, false) == (sequential ? action : null));
        Check(gesture.Update(ctrl, true) is null);
        Check(gesture.Update(shift, true) is null);
        Check(gesture.Update(shift, false) is null);
        Check(gesture.Update(ctrl, false) == ConversionAction.Case);
    }

    var keyed = new HotkeyGesture(new Hotkey(2, 'Q', true), changeCase, false);
    Check(keyed.Update(rightCtrl, true) is null);
    Check(keyed.Update('Q', true) is null);
    Check(keyed.Update('Q', true) is null);
    Check(keyed.Update(rightCtrl, false) is null);
    Check(keyed.Update('Q', false) == ConversionAction.Layout);

    var conflict = new HotkeyGesture(layout, layout, true);
    Check(conflict.Update(ctrl, true) is null);
    Check(conflict.Update(alt, true) is null);
    Check(conflict.Update(ctrl, false) is null);
    Check(conflict.Update(alt, false) is null);
}

static void Check(bool success, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(success))] string? expression = null)
{
    if (!success) throw new InvalidOperationException(expression);
}

static void RunLayoutCases()
{
    Check(LayoutConverter.Convert("Ghbdtn vbh!", Direction.EnglishToRussian) ==
           "Привет мир!");
    Check(LayoutConverter.Convert("Руддщ цщкдв!", Direction.RussianToEnglish) ==
           "Hello world!");
    Check(LayoutConverter.Convert("GHBDTN", Direction.EnglishToRussian) == "ПРИВЕТ");
    Check(LayoutConverter.Convert("ghbdtn", Direction.EnglishToRussian) == "привет");
    Check(LayoutConverter.Convert("123 !@#$%^&*()-_=+", Direction.EnglishToRussian) ==
           "123 !\"№;%:?*()-_=+");
    Check(LayoutConverter.Convert(",./<>?|", Direction.EnglishToRussian) ==
           "бю.БЮ,/");
    Check(LayoutConverter.Convert("бю.БЮ,/", Direction.RussianToEnglish) ==
           ",./<>?|");
    Check(LayoutConverter.Convert("~", Direction.EnglishToRussian) == "Ё");
    Check(LayoutConverter.Convert("&", Direction.EnglishToRussian) == "?");
    Check(LayoutConverter.Convert("@", Direction.EnglishToRussian) == "\"");
    var preservePunctuation = new LayoutOptions(true);
    Check(LayoutConverter.Convert("hello.&", Direction.EnglishToRussian,
                         preservePunctuation) == "руддщ.&");
    var customPunctuation = new LayoutOptions(false, ".&", ",?");
    Check(LayoutConverter.Convert("hello.&", Direction.EnglishToRussian,
                         customPunctuation) == "руддщ,?");
    Check(LayoutConverter.Convert("руддщ,?", Direction.RussianToEnglish,
                         customPunctuation) == "hello.&");
    var customOverridesPreserve = new LayoutOptions(true, ".", ",");
    Check(LayoutConverter.Convert(".!", Direction.EnglishToRussian,
                         customOverridesPreserve) == ",!");
    Check(LayoutConverter.IsValidCustomMapping(".&", ",?"));
    Check(!LayoutConverter.IsValidCustomMapping("..", ",?"));
    Check(!LayoutConverter.IsValidCustomMapping(".", ",?"));
    var unicodeConverted =
        LayoutConverter.Convert("Привет, мир! 😀", Direction.RussianToEnglish);
    Check(unicodeConverted == "Ghbdtn? vbh! 😀");
    Check(LayoutConverter.Convert("café 中文", Direction.EnglishToRussian) ==
           "сфаé 中文");
    Check(LayoutConverter.DetectDirection("Ghbdtn vbh!") == Direction.EnglishToRussian);
    Check(LayoutConverter.DetectDirection("Руддщ цщкдв!") == Direction.RussianToEnglish);
    Check(LayoutConverter.DetectDirection("123 !?") == Direction.Detect);
    Check(LayoutConverter.DetectDirection("aа") == Direction.Detect);
    Check(LayoutConverter.Convert("hello", Direction.Detect) == "руддщ");
    Check(LayoutConverter.Convert("Привет", Direction.Detect) == "Ghbdtn");
    const string englishKeys =
        "`1234567890-=qwertyuiop[]asdfghjkl;'zxcvbnm,./\\"
        + "~!@#$%^&*()_+QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>?|";
    const string russianKeys =
        "ё1234567890-=йцукенгшщзхъфывапролджэячсмитьбю.\\"
        + "Ё!\"№;%:?*()_+ЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,/";
    Check(LayoutConverter.Convert(
               LayoutConverter.Convert(englishKeys, Direction.EnglishToRussian),
               Direction.RussianToEnglish) == englishKeys);
    Check(LayoutConverter.Convert(
               LayoutConverter.Convert(russianKeys, Direction.RussianToEnglish),
               Direction.EnglishToRussian) == russianKeys);
    bool ambiguousDirectionRejected = false;
    try {
        LayoutConverter.Convert("aа", Direction.Detect);
    } catch (ArgumentException) {
        ambiguousDirectionRejected = true;
    }
    Check(ambiguousDirectionRejected);

    string largeText = new string('q', 2_000_000);
    var converted = LayoutConverter.Convert(largeText, Direction.EnglishToRussian);
    Check(converted.Length == largeText.Length);
    Check(converted[0] == "й"[0] && converted[^1] == "й"[0]);
}

static void RunCaseCases()
{
    Check(CaseConverter.Convert("Hello МИР!", CaseMode.Uppercase) == "HELLO МИР!");
    Check(CaseConverter.Convert("Hello МИР!", CaseMode.Lowercase) == "hello мир!");
    Check(CaseConverter.Convert("hELLO wORLD, МИР нАШ!", CaseMode.TitleCase) ==
           "Hello World, Мир Наш!");
    Check(CaseConverter.Convert("hELLO dON'T wORRY!", CaseMode.TitleCase) ==
           "Hello Don't Worry!");
    Check(CaseConverter.Convert("hELLO WORLD. сЛЕДУЮЩЕЕ! tEST?",
                       CaseMode.SentenceCase) ==
           "Hello world. Следующее! Test?");
    Check(CaseConverter.Convert("hELLO. \"sECOND\" url.test",
                       CaseMode.SentenceCase) ==
           "Hello. \"Second\" url.test");
    Check(CaseConverter.Convert("hELLO МИР! 123 😀", CaseMode.ToggleCase) ==
           "Hello мир! 123 😀");
    Check(CaseConverter.Convert("", CaseMode.Uppercase).Length == 0);
    Check(CaseConverter.Convert("ёЖ, café 中文 😀", CaseMode.Lowercase) ==
           "ёж, café 中文 😀");

    string largeText = new string('a', 1_000_000);
    var largeConverted = CaseConverter.Convert(largeText, CaseMode.Uppercase);
    Check(largeConverted.Length == largeText.Length);
    Check(largeConverted[0] == 'A' &&
           largeConverted[^1] == 'A');
}


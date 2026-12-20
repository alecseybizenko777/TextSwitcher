using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using TextSwitcher.Conversion;

namespace TextSwitcher.Desktop;

internal sealed class ClipboardSelection(nint owner, DesktopSettings settings)
{
    internal async Task<string> ConvertAsync(WindowInput target, ConversionAction action)
    {
        string Text(string ru, string en) => settings.English ? en : ru;
        bool CanSendInput() => target.IsCurrent() && WindowInput.ModifiersReleased();
        InvalidOperationException InputChanged() => new(Text(
            "Фокус или состояние клавиш изменились.", "Focus or keyboard state changed."));
        void RequireTarget()
        {
            if (!CanSendInput())
                throw InputChanged();
        }

        // Raw Input may reach the background window before Ctrl+A reaches the editor.
        await Task.Delay(60);
        RequireTarget();
        using var snapshot = await CopySnapshotAsync();
        ClipboardVersion? copied = null;
        uint copiedFormat = 0;
        bool wroteTemporaryClipboard = false;
        Direction? pastedLayout = null;
        try
        {
            RequireTarget();
            if (!snapshot.Version.Matches(CurrentVersion()))
                throw ChangedClipboard("перед копированием", "before copying");

            WindowInput.SendControl('C');
            string? source = null;
            bool cancelled = false;
            for (int attempt = 0; attempt < 120; attempt++)
            {
                await Task.Delay(25);
                // Ctrl+C may already be queued when focus changes. Account for
                // the editor's clipboard write even if the paste is cancelled.
                cancelled |= !CanSendInput();
                uint sequence = GetClipboardSequenceNumber();
                if (sequence == snapshot.Version.Sequence)
                    continue;

                if (!OpenClipboard(owner))
                    continue;

                try
                {
                    if (GetClipboardSequenceNumber() != sequence)
                        continue;

                    nint clipboardOwner = GetClipboardOwner();
                    if (!target.OwnsClipboard(clipboardOwner))
                        throw ChangedClipboard("во время копирования из редактора", "while copying from the editor");
                    copied = new ClipboardVersion(clipboardOwner, sequence);
                    if (cancelled)
                        throw InputChanged();
                    nint textHandle = 0;
                    try { source = ReadCopiedText(out copiedFormat, out textHandle); }
                    finally
                    {
                        // Win32 can publish more formats while rendering text.
                        copied = new ClipboardVersion(clipboardOwner, GetClipboardSequenceNumber(), textHandle);
                    }
                }
                finally { CloseClipboard(); }

                if (source is not null)
                    break;
            }

            if (cancelled)
                throw InputChanged();
            if (string.IsNullOrEmpty(source))
                throw new InvalidOperationException(Text("Не удалось скопировать выделенный текст.", "Could not copy selected text."));

            Direction direction = settings.Direction;
            string result;
            if (action == ConversionAction.Layout)
            {
                if (direction == Direction.Detect)
                    direction = LayoutConverter.DetectDirection(source);
                if (direction == Direction.Detect)
                    throw new InvalidOperationException(Text("Не удалось определить исходную раскладку.", "Could not detect the source layout."));
                result = LayoutConverter.Convert(source, direction, settings.ActiveLayout);
            }
            else
                result = CaseConverter.Convert(source, settings.CaseMode);

            if (result != source)
            {
                await OpenAsync();
                try
                {
                    RequireTarget();
                    if (copied is not { } copy || !MatchesCopy(copy, copiedFormat))
                        throw ChangedClipboard("перед подготовкой вставки", "before preparing the paste");

                    nint data = AllocateText(result);
                    try
                    {
                        if (!EmptyClipboard())
                            throw new Win32Exception();
                        wroteTemporaryClipboard = true;
                        if (SetClipboardData(13, data) == 0)
                            throw new Win32Exception();
                        data = 0;
                    }
                    finally
                    {
                        if (data != 0) GlobalFree(data);
                    }
                }
                finally { CloseClipboard(); }

                RequireTarget();
                // Closing the clipboard and rendering implicit formats can
                // advance the sequence while our temporary text is still in it.
                if (GetClipboardOwner() != owner)
                    throw ChangedClipboard("перед вставкой", "before pasting");
                WindowInput.SendControl('V');
                await Task.Delay(750);
                if (action == ConversionAction.Layout && settings.SwitchLanguage)
                    pastedLayout = direction;
            }
        }
        finally
        {
            if (wroteTemporaryClipboard || copied.HasValue)
            {
                await OpenAsync();
                try
                {
                    bool canRestore = wroteTemporaryClipboard ? GetClipboardOwner() == owner
                        : copied is { } copy && MatchesCopy(copy, copiedFormat);
                    if (canRestore)
                        snapshot.Restore();
                }
                finally { CloseClipboard(); }
            }
        }

        string? warning = null;
        if (pastedLayout is Direction newLayout && !target.RequestLayout(newLayout))
            warning = Text("Текст изменён, но раскладку ввода переключить не удалось.",
                "Text changed, but the input layout could not be switched.");
        if (snapshot.SkippedFormats)
        {
            string clipboardWarning = Text("Часть форматов исходного буфера не удалось сохранить.", "Some original clipboard formats could not be saved.");
            warning = warning is null ? clipboardWarning : warning + "\n" + clipboardWarning;
        }

        return warning ?? "";
    }

    private InvalidOperationException ChangedClipboard(string stepRu, string stepEn) => new(settings.English
        ? $"The clipboard changed {stepEn}." : $"Буфер обмена изменился {stepRu}.");

    private static ClipboardVersion CurrentVersion() =>
        new(GetClipboardOwner(), GetClipboardSequenceNumber());

    // Called with the clipboard open. A different owner always invalidates a
    // copy, even if a clipboard sequence wraps or a handle is reused.
    private static bool MatchesCopy(ClipboardVersion copy, uint textFormat)
    {
        ClipboardVersion current = CurrentVersion();
        if (copy.Matches(current))
            return true;
        return current.Owner == copy.Owner && copy.TextHandle != 0 && textFormat != 0 &&
            copy.Matches(current with { TextHandle = GetClipboardData(textFormat) });
    }

    private static string? ReadCopiedText(out uint format, out nint handle)
    {
        // Windows synthesizes Unicode text for ANSI clipboard producers.
        format = 13;
        handle = GetClipboardData(format);
        bool utf8 = handle == 0;
        if (utf8)
        {
            format = RegisterClipboardFormatW("UTF8_STRING");
            if (format != 0)
                handle = GetClipboardData(format);
        }
        if (handle == 0)
            return null;

        nint address = GlobalLock(handle);
        if (address == 0)
            return null;
        try
        {
            ulong length = GlobalSize(handle) / (utf8 ? 1u : 2u);
            if (length is 0 or > int.MaxValue)
                return null;

            if (utf8)
            {
                var bytes = new byte[(int)length];
                Marshal.Copy(address, bytes, 0, bytes.Length);
                int end = Array.IndexOf(bytes, (byte)0);
                return end < 0 ? null : new UTF8Encoding(false, true).GetString(bytes, 0, end);
            }

            string? text = Marshal.PtrToStringUni(address, (int)length);
            int terminator = text?.IndexOf('\0') ?? -1;
            return terminator < 0 ? null : text![..terminator];
        }
        finally { GlobalUnlock(handle); }
    }

    private async Task OpenAsync()
    {
        for (int attempt = 0; attempt < 80; attempt++)
        {
            if (OpenClipboard(owner))
                return;
            await Task.Delay(25);
        }
        throw new InvalidOperationException(settings.English
            ? "Could not open the clipboard." : "Не удалось открыть буфер обмена.");
    }

    private async Task<Snapshot> CopySnapshotAsync()
    {
        await OpenAsync();
        var snapshot = new Snapshot();
        try
        {
            for (uint previous = 0;;)
            {
                uint format = EnumClipboardFormats(previous);
                if (format == 0)
                {
                    if (Marshal.GetLastPInvokeError() != 0)
                        throw new Win32Exception();
                    break;
                }
                previous = format;
                if (format == 0x80 || format is >= 0x200 and <= 0x3ff)
                {
                    snapshot.SkippedFormats = true;
                    continue;
                }

                nint original = GetClipboardData(format);
                nint duplicate = original == 0 ? 0 : OleDuplicateData(original, (ushort)format, 2);
                if (duplicate == 0)
                    snapshot.SkippedFormats = true;
                else
                    snapshot.Formats.Add((format, duplicate));
            }
            snapshot.Version = CurrentVersion();
            if (snapshot.SkippedFormats && snapshot.Formats.Count == 0)
                throw new InvalidOperationException(settings.English
                    ? "Could not back up the original clipboard."
                    : "Не удалось сохранить исходное содержимое буфера обмена.");
            return snapshot;
        }
        catch
        {
            snapshot.Dispose();
            throw;
        }
        finally { CloseClipboard(); }
    }

    private static nint AllocateText(string text)
    {
        char[] chars = (text + '\0').ToCharArray();
        nint data = GlobalAlloc(2, checked((nuint)chars.Length * 2));
        if (data == 0)
            throw new Win32Exception();

        try
        {
            nint address = GlobalLock(data);
            if (address == 0)
                throw new Win32Exception();
            try { Marshal.Copy(chars, 0, address, chars.Length); }
            finally { GlobalUnlock(data); }
            return data;
        }
        catch
        {
            GlobalFree(data);
            throw;
        }
    }

    private sealed class Snapshot : IDisposable
    {
        internal readonly List<(uint Format, nint Data)> Formats = [];
        internal ClipboardVersion Version;
        internal bool SkippedFormats;

        internal void Restore()
        {
            if (!EmptyClipboard())
                throw new Win32Exception();

            int error = 0;
            for (int i = 0; i < Formats.Count; i++)
            {
                var (format, data) = Formats[i];
                if (SetClipboardData(format, data) != 0)
                    Formats[i] = (format, 0);
                else
                {
                    int code = Marshal.GetLastPInvokeError();
                    error = code != 0 ? code : 6;
                }
            }
            if (error != 0)
                throw new Win32Exception(error, "Could not restore every clipboard format.");
        }

        public void Dispose()
        {
            foreach (var (format, data) in Formats)
            {
                if (data == 0)
                    continue;
                switch (format)
                {
                    case 2 or 9 or 0x82:
                        DeleteObject(data);
                        break;
                    case 14 or 0x8e:
                        DeleteEnhMetaFile(data);
                        break;
                    case 3 or 0x83:
                        nint picture = GlobalLock(data);
                        if (picture != 0)
                        {
                            DeleteMetaFile(Marshal.ReadIntPtr(picture, 16));
                            GlobalUnlock(data);
                        }
                        GlobalFree(data);
                        break;
                    default:
                        GlobalFree(data);
                        break;
                }
            }
            Formats.Clear();
        }
    }

    [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] private static extern nint GetClipboardOwner();
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint RegisterClipboardFormatW(string format);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(nint owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern uint EnumClipboardFormats(uint previous);
    [DllImport("user32.dll")] private static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetClipboardData(uint format, nint handle);
    [DllImport("ole32.dll")] private static extern nint OleDuplicateData(nint source, ushort format, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint GlobalAlloc(uint flags, nuint bytes);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint GlobalLock(nint handle);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint handle);
    [DllImport("kernel32.dll")] private static extern nint GlobalFree(nint handle);
    [DllImport("kernel32.dll")] private static extern ulong GlobalSize(nint handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteMetaFile(nint handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteEnhMetaFile(nint handle);
}

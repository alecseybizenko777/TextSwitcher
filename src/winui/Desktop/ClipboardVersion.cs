namespace TextSwitcher.Desktop;

internal readonly record struct ClipboardVersion(nint Owner, uint Sequence, nint TextHandle = 0)
{
    internal bool Matches(ClipboardVersion current) =>
        Owner == current.Owner &&
        (Sequence == current.Sequence || (TextHandle != 0 && TextHandle == current.TextHandle));
}

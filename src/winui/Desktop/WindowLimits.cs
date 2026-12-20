using System;

namespace TextSwitcher.Desktop;

internal sealed record WindowLimits(bool Minimum = true, int MinWidth = 600, int MinHeight = 750,
    bool Maximum = false, int MaxWidth = 1200, int MaxHeight = 900)
{
    internal static WindowLimits Restore(bool minimum, int minWidth, int minHeight,
        bool maximum, int maxWidth, int maxHeight)
    {
        var limits = new WindowLimits(minimum, minWidth, minHeight, maximum, maxWidth, maxHeight);
        return limits.Valid ? limits : new();
    }

    internal bool Valid => MinWidth > 0 && MinHeight > 0 && MaxWidth > 0 && MaxHeight > 0 &&
        (!Minimum || !Maximum || (MinWidth <= MaxWidth && MinHeight <= MaxHeight));

    internal (int Width, int Height) Fit(int width, int height, int availableWidth, int availableHeight)
    {
        int FitAxis(int current, int min, int max, int available) =>
            Math.Min(available, Math.Clamp(current, Minimum ? min : 1, Maximum ? max : int.MaxValue));
        return (FitAxis(width, MinWidth, MaxWidth, availableWidth),
                FitAxis(height, MinHeight, MaxHeight, availableHeight));
    }
}

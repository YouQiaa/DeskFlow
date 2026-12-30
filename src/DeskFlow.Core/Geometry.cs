namespace DeskFlow.Core;

public readonly record struct RectD(double X, double Y, double Width, double Height);

/// <summary>Converts between absolute pixels and monitor-relative fractions.</summary>
public static class Geometry
{
    public static (double RelX, double RelY, double RelWidth, double RelHeight) ToRelative(RectD window, RectD workArea)
    {
        if (workArea.Width <= 0 || workArea.Height <= 0)
            return (0, 0, 0.5, 0.5);
        return (
            (window.X - workArea.X) / workArea.Width,
            (window.Y - workArea.Y) / workArea.Height,
            window.Width / workArea.Width,
            window.Height / workArea.Height);
    }

    public static RectD ToAbsolute(WindowSnapshot snapshot, RectD workArea)
    {
        var width = Math.Max(160, snapshot.RelWidth * workArea.Width);
        var height = Math.Max(100, snapshot.RelHeight * workArea.Height);
        var x = workArea.X + snapshot.RelX * workArea.Width;
        var y = workArea.Y + snapshot.RelY * workArea.Height;

        // Keep at least part of the window reachable on the target monitor.
        x = Math.Clamp(x, workArea.X - width + 80, workArea.X + workArea.Width - 80);
        y = Math.Clamp(y, workArea.Y, workArea.Y + workArea.Height - 40);
        return new RectD(x, y, width, height);
    }
}

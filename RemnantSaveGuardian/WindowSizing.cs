using System;

namespace RemnantSaveGuardian;

public static class WindowSizing
{
    // Width and height are screen work area in WPF units, not raw monitor pixels.
    // Zero means first launch. Preserve manual sizing unless it no longer fits.
    public static (double Width, double Height) Fit(double width, double height, double savedWidth, double savedHeight)
    {
        static double FitAxis(double available, double saved, double min, double preferred, double fraction)
        {
            var limit = Math.Max(1, available - Math.Min(28, available * 0.04));
            var target = saved > 0 && double.IsFinite(saved) ? saved : Math.Max(preferred, available * fraction);
            return Math.Floor(Math.Clamp(target, Math.Min(min, limit), limit));
        }

        return (FitAxis(width, savedWidth, 480, 1100, 0.78), FitAxis(height, savedHeight, 360, 700, 0.84));
    }
}

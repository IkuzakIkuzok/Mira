namespace Mira.Controls;

/// <summary>Immutable colors for plot decorations and acquisition-order rendering.</summary>
internal sealed record PlotStyle(
    Color SelectionCursor, Color MeanVector, Color CovarianceEllipse, Color HoverRing,
    Color WeakPoint, Color MajorGrid, Color MinorGrid, Color AxisBorder, OrderPalette OrderPalette)
{
    /// <summary>The original plot colors and acquisition-order palette.</summary>
    internal static PlotStyle Default { get; } = new(
        Color.FromArgb(203, 102, 42), Color.FromArgb(22, 46, 65), Color.FromArgb(89, 104, 118),
        Color.FromArgb(35, 49, 64), Color.Gray, Color.FromArgb(225, 232, 239),
        Color.FromArgb(242, 245, 248), Color.FromArgb(173, 186, 197), OrderPalette.Default);
}

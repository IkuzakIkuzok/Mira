using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace Mira.Controls;

/// <summary>A plotted sample whose coordinates remain in base physical units.</summary>
/// <param name="X">Horizontal physical value, before any logarithmic transformation.</param>
/// <param name="Y">Vertical physical value, before any logarithmic transformation.</param>
/// <param name="Tag">Optional application data returned by point inspection.</param>
/// <param name="Weak">Whether to draw an unreliable point as a gray cross.</param>
/// <param name="Order">Normalized acquisition order from 0 to 1 for gradient coloring.</param>
internal readonly record struct PlotPoint(double X, double Y, object? Tag = null, bool Weak = false, double Order = 0);

/// <summary>Filled marker geometry shared by data points and their legend keys.</summary>
internal enum MarkerShape
{
    Circle,
    TriangleDown,
    TriangleUp,
    Diamond
}

/// <summary>A named curve or point collection with shared rendering options.</summary>
/// <param name="Name">Legend text.</param>
/// <param name="Color">Series color when acquisition-order coloring is disabled.</param>
/// <param name="Points">Points in drawing order; use ascending X for densely sampled line spectra.</param>
/// <param name="Lines">Whether to connect consecutive drawable points.</param>
/// <param name="Markers">Whether to draw point markers and bypass line decimation.</param>
/// <param name="OrderColors">Whether to color reliable points and segments by normalized acquisition order.</param>
internal sealed record PlotSeries(string Name, Color Color, IReadOnlyList<PlotPoint> Points,
    bool Lines = true, bool Markers = false, bool OrderColors = false)
{
    /// <summary>Whether this series contributes a legend entry.</summary>
    internal bool InLegend { get; init; } = true;
    /// <summary>Optional continuity check for consecutive point tags, including decimated and hover points.</summary>
    internal Func<object?, object?, bool>? CanConnect { get; init; }
    /// <summary>Shape of reliable point markers; circles preserve the default rendering of existing plots.</summary>
    internal MarkerShape MarkerShape { get; init; } = MarkerShape.Circle;
}

/// <summary>Dependency-free WinForms plotting with bounded rendering, equal I/Q scales and navigation.</summary>
/// <remarks>Use on the UI thread. Data, cursor values, and events use physical units; viewport bounds use
/// log10 coordinates on logarithmic axes. Configure properties before setting data and invalidate after
/// changing visual properties that do not call <see cref="SetData"/>.</remarks>
[DesignerCategory("Code")]
internal sealed class PlotView : Control
{
    private enum SeriesStyle { Normal, Muted, Focused }

    /// <summary>Absolute lower bound of the logarithmic amplitude display, in base units.</summary>
    internal const double LogFloorMinimum = 1e-15;
    /// <summary>Lower bound of the logarithmic amplitude display relative to the largest visible amplitude.</summary>
    internal const double LogFloorRatio = 1e-9;

    private static readonly Color SecondaryTextColor = Color.FromArgb(103, 119, 134);
    private PlotStyle _style = PlotStyle.Default;

    /// <summary>Gets or sets immutable plot colors.</summary>
    /// <remarks>Null throws ArgumentNullException. The caller invalidates after changing the style.</remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal PlotStyle Style
    {
        get => this._style;
        set => this._style = value ?? throw new ArgumentNullException(nameof(value));
    }

    private IReadOnlyList<PlotSeries> _series = [];
    private double _xMin = 0, _xMax = 1, _yMin = -1, _yMax = 1;
    private (double XMin, double XMax, double YMin, double YMax) _home;
    private Point? _panStart;
    private Point? _areaZoomStart;
    private PointF _areaZoomCorner;
    private Cursor? _areaZoomPreviousCursor;
    private bool _areaZoomAwaitingRelease;
    private (double X, double Y) _panOrigin;
    private PlotPoint? _highlight;
    private bool _highlightIsExternal;
    private PlotSeries? _highlightSeries;
    private IReadOnlyList<PlotPoint> _highlightNeighborhood = [];
    private readonly ToolTip _tooltip = new() { InitialDelay = 150, ReshowDelay = 50, AutoPopDelay = 15000 };
    private string _lastTip = "";
    private bool _logX;
    private bool _logY;
    private double _logFloor;
    private bool _hasDrawablePoints;
    private double? _fixedExtent;
    private double? _automaticExtent;

    /// <summary>Gets or sets a positive finite equal-scale home half-range, applied on the next SetData call.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal double? FixedExtent
    {
        get => this._fixedExtent;
        set
        {
            if (value is { } extent && (!double.IsFinite(extent) || extent <= 0))
                throw new ArgumentOutOfRangeException(nameof(value));
            this._fixedExtent = value;
        }
    }

    /// <summary>Gets the last automatic equal-scale half-range in base units, including while fixed.</summary>
    internal double? AutomaticExtent => this.EqualScale ? this._automaticExtent : null;

    /// <summary>Gets whether user zooming or panning has changed the view since its last reset.</summary>
    internal bool IsViewAdjusted { get; private set; }

    /// <summary>Gets or sets a note drawn over the plot; the caller invalidates after changes.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string? Annotation { get; set; }

    /// <summary>Gets or sets the title drawn above the plotting area.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string Title { get; set; } = "";
    /// <summary>Gets or sets the horizontal axis caption without its physical unit suffix.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string XLabel { get; set; } = "";
    /// <summary>Gets or sets the vertical axis caption without its physical unit suffix.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string YLabel { get; set; } = "";
    /// <summary>Gets or sets the horizontal base-unit symbol, or an empty string to disable SI scaling.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string XUnit { get; set; } = "";
    /// <summary>Gets or sets the vertical base-unit symbol, or an empty string to disable SI scaling.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string YUnit { get; set; } = "";
    /// <summary>Gets or sets whether the vertical caption is rotated along the left edge instead of placed above the axis.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool VerticalYLabel { get; set; }
    /// <summary>Gets or sets the default message shown when no drawable points remain.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string EmptyText { get; set; } = "Open a file to display data.";
    /// <summary>Gets or sets square plotting with equal axis spans and, on linear axes, shared grid intervals.</summary>
    /// <remarks>Intended for linear I/Q plots. Matching unit symbols also share one SI prefix.</remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool EqualScale { get; set; }
    /// <summary>Gets or sets whether left-click and drag select a horizontal value rather than inspect a point.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool SelectX { get; set; }
    /// <summary>Gets or sets whether the linear vertical home bounds never extend below zero, for nonnegative data.</summary>
    /// <remarks>Applied after any fixed limits; ignored for logarithmic and equal-scale vertical axes. Independent of <see cref="SelectX"/>.</remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool NonnegativeY { get; set; }
    /// <summary>Gets or sets the physical horizontal coordinate of the selection cursor, or null to hide it.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal double? CursorX { get; set; }
    /// <summary>Gets or sets a vector from the physical origin to this endpoint, or null to hide it.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal (double X, double Y)? Vector { get; set; }
    /// <summary>Gets or sets a cached physical-coordinate covariance outline; it is not a data or hover series.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal IReadOnlyList<PlotPoint> CovarianceEllipse { get; set; } = [];
    /// <summary>Gets or sets outline visibility without changing data or viewport bounds.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool ShowCovarianceEllipse { get; set; }
    /// <summary>Gets or sets an optional child placed in the spare space beside an equal-scale plot, or below it.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Control? SidePanel { get; set; }
    /// <summary>Gets or sets an optional child placed at the right of the title row.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Control? HeaderControl { get; set; }
    /// <summary>Gets or sets tooltip text generation for a point's application tag.</summary>
    /// <remarks>Null disables tooltip text without disabling hover emphasis or <see cref="PointInspected"/> events.</remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<object, string>? DescribePoint { get; set; }
    /// <summary>Gets or sets original-order neighbors to emphasize around an inspected point's tag.</summary>
    /// <remarks>Called when the hovered point changes. Returned points may include samples omitted from the
    /// displayed series; they share its rendering options. Null disables neighborhood emphasis.</remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<object, IReadOnlyList<PlotPoint>>? HoverNeighborhood { get; set; }
    /// <summary>Occurs when selection chooses a horizontal physical value; logarithmic coordinates are converted back.</summary>
    public event Action<double>? XSelected;
    /// <summary>Occurs when wheel input without Ctrl requests incremental X selection, supplying the raw wheel delta.</summary>
    /// <remarks>Raised only inside the plotting area when <see cref="SelectX"/> is enabled; the owner decides the selection step.</remarks>
    public event Action<int>? XSelectionScrolled;
    /// <summary>Occurs on local inspection or clearing, supplying the point's tag or null; linked updates do not raise it.</summary>
    public event Action<object?>? PointInspected;
    /// <summary>Raised after inspection on a left press selecting a tagged marker point.</summary>
    public event Action<object, Keys>? PointClicked;

    /// <summary>Creates a double-buffered interactive plot using the application's default colors.</summary>
    public PlotView()
    {
        this.DoubleBuffered = true;
        this.ResizeRedraw = true;
        this.BackColor = Color.White;
        this.ForeColor = Color.FromArgb(37, 52, 68);
        this.Dock = DockStyle.Fill;
        this.Margin = new Padding(4);
        this.TabStop = true;
        this.AccessibleRole = AccessibleRole.Chart;
    }

    private RectangleF PlotArea => this.PlotLayout.Area;

    private (RectangleF Area, Rectangle Sidebar, float XLabelY) PlotLayout
    {
        get
        {
            var leftMargin = this.VerticalYLabel ? 106 : 78;
            var area = new RectangleF(leftMargin, 62, Math.Max(1, this.Width - leftMargin - 28), Math.Max(1, this.Height - 112));
            var sidebar = Rectangle.Empty;
            var labelY = this.Height - 23f;
            if (this.EqualScale)
            {
                var size = Math.Min(area.Width, area.Height);
                if (this.SidePanel is not null)
                {
                    var sideX = (int)Math.Ceiling(area.Left + size + 24);
                    if (this.Width - sideX - 14 >= 160)
                    {
                        sidebar = new Rectangle(sideX, 62, this.Width - sideX - 14, Math.Max(1, this.Height - 76));
                    }
                    else
                    {
                        var footerHeight = this.Font.Height * 4 + 32;
                        area.Height = Math.Max(1, area.Height - footerHeight);
                        size = Math.Min(area.Width, area.Height);
                        sidebar = new Rectangle(14, this.Height - footerHeight, Math.Max(1, this.Width - 28), footerHeight);
                        labelY -= footerHeight;
                    }
                    area = new RectangleF(area.X, area.Y + (area.Height - size) / 2, size, size);
                }
                else area = new RectangleF(area.X + (area.Width - size) / 2, area.Y + (area.Height - size) / 2, size, size);
            }
            return (area, sidebar, labelY);
        }
    }

    /// <inheritdoc/>
    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        if (this.SidePanel is { } side) side.Bounds = this.PlotLayout.Sidebar;
        if (this.HeaderControl is { } header) header.Location = new Point(Math.Max(14, this.Width - header.Width - 14), 8);
    }

    /// <summary>Replaces the displayed series and calculates the bounds used when resetting the view.</summary>
    /// <param name="series">Series retained by reference; callers must not mutate their point lists during rendering.</param>
    /// <param name="logarithmic">Whether the vertical axis uses log10 coordinates and omits values below its display floor.</param>
    /// <param name="fixedY">Optional vertical limits in axis coordinates, ignored for equal-scale plots.</param>
    /// <param name="resetView">Whether to adopt the newly calculated bounds immediately.</param>
    /// <param name="logarithmicX">Whether the horizontal axis uses log10 coordinates and omits nonpositive values, including DC.</param>
    /// <remarks>A logarithmic-mode change always resets the view. Filtering and decimation affect drawing only;
    /// the supplied data is not modified.</remarks>
    public void SetData(IReadOnlyList<PlotSeries> series, bool logarithmic = false,
        (double Min, double Max)? fixedY = null, bool resetView = true, bool logarithmicX = false)
    {
        this._series = series;
        var logChanged = this._logY != logarithmic || this._logX != logarithmicX;
        this._logX = logarithmicX;
        this._logY = logarithmic;
        SetHighlight(null, null);
        var bounds = GetDataBounds();
        if (this.EqualScale)
        {
            this._automaticExtent = EqualScaleExtent(bounds);
            var extent = this.FixedExtent ?? this._automaticExtent.Value;
            this._home = (-extent, extent, -extent, extent);
        }
        else
        {
            this._automaticExtent = null;
            this._home = AutomaticHome(bounds, fixedY, logarithmic);
        }
        if (resetView || logChanged) ResetView();
        Invalidate();
    }

    /// <summary>Symmetric half-span covering data, the vector and the cached ellipse with a 15% margin.</summary>
    private double EqualScaleExtent((double XMin, double XMax, double YMin, double YMax) bounds)
    {
        var (xMin, xMax, yMin, yMax) = bounds;
        var extent = Math.Max(1e-9, Math.Max(Math.Max(Math.Abs(xMin), Math.Abs(xMax)), Math.Max(Math.Abs(yMin), Math.Abs(yMax)))) * 1.15;
        if (this.Vector is { } vector) extent = Math.Max(extent, 1.15 * Math.Max(Math.Abs(vector.X), Math.Abs(vector.Y)));
        // Include the cached outline in home bounds regardless of visibility so toggling never changes the view.
        foreach (var point in this.CovarianceEllipse)
            extent = Math.Max(extent, 1.15 * Math.Max(Math.Abs(point.X), Math.Abs(point.Y)));
        return extent;
    }

    /// <summary>Pads data bounds (2% in x, 10% in y), clamps log and non-negative axes, and applies fixed limits.</summary>
    private (double XMin, double XMax, double YMin, double YMax) AutomaticHome(
        (double XMin, double XMax, double YMin, double YMax) bounds, (double Min, double Max)? fixedY, bool logarithmic)
    {
        var (xMin, xMax, yMin, yMax) = bounds;
        var nonnegativeX = xMin >= 0;
        var dx = xMax > xMin ? (xMax - xMin) * 0.02 : Math.Max(0.5, Math.Abs(xMin) * 0.1);
        xMin -= dx;
        xMax += dx;
        if (this._logX)
        {
            xMin = Math.Max(Math.Log10(double.Epsilon), xMin);
            xMax = Math.Min(Math.BitDecrement(Math.Log10(double.MaxValue)), xMax);
        }
        else if (nonnegativeX) xMin = Math.Max(0, xMin);
        var dy = yMax > yMin ? (yMax - yMin) * 0.10 : Math.Max(1e-9, Math.Abs(yMin) * 0.1);
        yMin -= dy;
        yMax += dy;
        if (fixedY.HasValue) (yMin, yMax) = fixedY.Value;
        if (this.NonnegativeY && !logarithmic) yMin = Math.Max(0, yMin);
        return (xMin, xMax, yMin, yMax);
    }

    /// <summary>Scans retained series for axis bounds and the log floor without copying point collections.</summary>
    /// <remarks>X bounds include finite points below the amplitude floor so zero-valued spectra retain their frequency range.</remarks>
    private (double XMin, double XMax, double YMin, double YMax) GetDataBounds()
    {
        var (xMin, xMax, yMin, yMax) = ScanFiniteBounds();
        this._logFloor = Math.Max(LogFloorMinimum, yMax * LogFloorRatio);
        this._hasDrawablePoints = yMin != double.PositiveInfinity && (!this._logY || yMax >= this._logFloor);
        if (this._logY && this._hasDrawablePoints)
        {
            // The floor depends on the maximum across all visible series, so find the eligible minimum in a second pass.
            yMin = Math.Log10(MinimumAtOrAboveFloor());
            yMax = Math.Log10(yMax);
        }
        if (xMin == double.PositiveInfinity) (xMin, xMax) = (0, 1);
        if (!this._hasDrawablePoints) (yMin, yMax) = this._logY ? (-12, -3) : (-1, 1);
        return (xMin, xMax, yMin, yMax);
    }

    /// <summary>Bounds of points with a finite transformed x and finite y; infinities when there are none.</summary>
    private (double XMin, double XMax, double YMin, double YMax) ScanFiniteBounds()
    {
        var xMin = double.PositiveInfinity;
        var xMax = double.NegativeInfinity;
        var yMin = double.PositiveInfinity;
        var yMax = double.NegativeInfinity;
        foreach (var point in this._series.SelectMany(series => series.Points))
        {
            var x = TransformX(point.X);
            if (!double.IsFinite(x) || !double.IsFinite(point.Y)) continue;
            xMin = Math.Min(xMin, x);
            xMax = Math.Max(xMax, x);
            yMin = Math.Min(yMin, point.Y);
            yMax = Math.Max(yMax, point.Y);
        }
        return (xMin, xMax, yMin, yMax);
    }

    private double MinimumAtOrAboveFloor()
    {
        var minimum = double.PositiveInfinity;
        foreach (var point in this._series.SelectMany(series => series.Points))
            if (double.IsFinite(TransformX(point.X)) && double.IsFinite(point.Y) && point.Y >= this._logFloor)
                minimum = Math.Min(minimum, point.Y);
        return minimum;
    }

    /// <summary>Restores the automatic or fixed bounds calculated by the last <see cref="SetData"/> call.</summary>
    public void ResetView()
    {
        this.IsViewAdjusted = false;
        SetHighlight(null, null);
        (this._xMin, this._xMax, this._yMin, this._yMax) = this._home;
        if (this._xMax <= this._xMin) this._xMax = this._xMin + 1;
        if (this._yMax <= this._yMin) this._yMax = this._yMin + 1;
        Invalidate();
    }

    private double TransformX(double x) => this._logX ? x > 0 ? Math.Log10(x) : double.NaN : x;
    private double InverseX(double x) => this._logX ? Math.Pow(10, x) : x;
    private double TransformY(double y) => this._logY ? y >= this._logFloor ? Math.Log10(y) : double.NaN : y;
    /// <summary>Maps a horizontal axis coordinate (log10 on a logarithmic axis) to a clamped pixel position.</summary>
    private float AxisToScreenX(double axisX, RectangleF area) =>
        (float)Math.Clamp(area.Left + (axisX - this._xMin) / (this._xMax - this._xMin) * area.Width, -1e6, 1e6);
    /// <summary>Maps a vertical axis coordinate (log10 on a logarithmic axis) to a clamped pixel position.</summary>
    private float AxisToScreenY(double axisY, RectangleF area) =>
        (float)Math.Clamp(area.Bottom - (axisY - this._yMin) / (this._yMax - this._yMin) * area.Height, -1e6, 1e6);
    private PointF ToScreen(PlotPoint p, RectangleF area) => new(AxisToScreenX(TransformX(p.X), area), AxisToScreenY(TransformY(p.Y), area));
    // View bounds and navigation use axis coordinates; selections return physical hertz.
    private double FromScreenAxisX(float x) => this._xMin + (x - this.PlotArea.Left) / this.PlotArea.Width * (this._xMax - this._xMin);
    private double FromScreenX(float x) => InverseX(FromScreenAxisX(x));
    private double FromScreenY(float y) => this._yMax - (y - this.PlotArea.Top) / this.PlotArea.Height * (this._yMax - this._yMin);
    private bool IsValidXRange(double min, double max) => double.IsFinite(min) && double.IsFinite(max) && max > min &&
        (!this._logX || InverseX(min) > 0 && double.IsFinite(InverseX(max)));

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var area = this.PlotArea;

        DrawHeader(g);
        DrawLegend(g);
        DrawAxes(g, area);
        DrawEmptyState(g, area);
        DrawPlotContent(g, area);
        DrawAnnotation(g, area);
        DrawAreaZoom(g, area);
    }

    /// <summary>Draws a readable note over data without painting outside the plot area.</summary>
    private void DrawAnnotation(Graphics g, RectangleF area)
    {
        if (string.IsNullOrEmpty(this.Annotation)) return;
        var state = g.Save();
        g.SetClip(area);
        var size = g.MeasureString(this.Annotation, this.Font);
        var box = new RectangleF(area.Left + 4, area.Top + 4, size.Width + 8, size.Height + 4);
        using var background = new SolidBrush(Color.FromArgb(255, 249, 230));
        using var text = new SolidBrush(this.ForeColor);
        g.FillRectangle(background, box);
        g.DrawString(this.Annotation, this.Font, text, box.Left + 4, box.Top + 2);
        g.Restore(state);
    }

    /// <summary>Draws the plot title outside the data clipping area.</summary>
    private void DrawHeader(Graphics g)
    {
        using var textBrush = new SolidBrush(this.ForeColor);
        using var titleFont = new Font(this.Font, FontStyle.Bold);
        g.DrawString(this.Title, titleFont, textBrush, 14, 10);
    }

    /// <summary>Draws series keys and, when used, the acquisition-order color legend.</summary>
    private void DrawLegend(Graphics g)
    {
        using var textBrush = new SolidBrush(SecondaryTextColor);
        var legendX = 14f;
        foreach (var series in this._series)
        {
            if (!series.InLegend) continue;
            var sampleWidth = series.OrderColors ? 64 : 18;
            if (series.OrderColors)
            {
                var bounds = new RectangleF(legendX, 39, sampleWidth, 7);
                using var gradient = this.Style.OrderPalette.CreateLegendBrush(bounds);
                g.FillRectangle(gradient, bounds);
            }
            else if (series.Markers && !series.Lines)
            {
                using var brush = new SolidBrush(series.Color);
                FillMarker(g, brush, new PointF(legendX + sampleWidth / 2, 43), series.MarkerShape,
                    series.MarkerShape == MarkerShape.Circle ? 2.5f : 5f);
            }
            else
            {
                using var pen = new Pen(series.Color, 2);
                g.DrawLine(pen, legendX, 43, legendX + sampleWidth, 43);
            }
            g.DrawString(series.Name, this.Font, textBrush, legendX + sampleWidth + 5, 34);
            legendX += sampleWidth + 13 + g.MeasureString(series.Name, this.Font).Width;
        }
    }

    /// <summary>Draws major and minor grids, tick labels, axis captions, and the plot border.</summary>
    private void DrawAxes(Graphics g, RectangleF area)
    {
        using var grid = new Pen(this.Style.MajorGrid);
        using var border = new Pen(this.Style.AxisBorder);
        using var tickBrush = new SolidBrush(SecondaryTextColor);
        using var labelBrush = new SolidBrush(this.ForeColor);

        var (xAxis, yAxis) = CreateAxisDisplays(area);
        DrawMinorGrid(g, area, xAxis.MinorTicks, yAxis.MinorTicks);
        DrawXAxisTicks(g, area, grid, tickBrush, xAxis);
        var yTickWidth = DrawYAxisTicks(g, area, grid, tickBrush, yAxis);
        g.DrawRectangle(border, area.X, area.Y, area.Width, area.Height);

        var labelSize = g.MeasureString(xAxis.Label, this.Font);
        g.DrawString(xAxis.Label, this.Font, labelBrush, area.Left + (area.Width - labelSize.Width) / 2, this.PlotLayout.XLabelY);
        DrawYAxisLabel(g, area, labelBrush, yTickWidth, yAxis.Label);
    }

    private void DrawMinorGrid(Graphics g, RectangleF area,
        IReadOnlyList<AxisTick> xTicks, IReadOnlyList<AxisTick> yTicks)
    {
        using var grid = new Pen(this.Style.MinorGrid);
        foreach (var tick in xTicks)
        {
            var x = AxisToScreenX(tick.Position, area);
            g.DrawLine(grid, x, area.Top, x, area.Bottom);
        }
        foreach (var tick in yTicks)
        {
            var y = AxisToScreenY(tick.Position, area);
            g.DrawLine(grid, area.Left, y, area.Right, y);
        }
    }

    /// <summary>Chooses grids, precision, and SI unit scales for the current viewport.</summary>
    /// <param name="area">Plotting rectangle in pixels, used to limit tick density.</param>
    /// <returns>Horizontal and vertical display conventions; equal linear axes share grid spacing
    /// and, when their unit symbols match, share an SI prefix.</returns>
    internal (AxisDisplay X, AxisDisplay Y) CreateAxisDisplays(RectangleF area)
    {
        var xMagnitude = Math.Max(Math.Abs(this._xMin), Math.Abs(this._xMax));
        var yMagnitude = Math.Max(Math.Abs(this._yMin), Math.Abs(this._yMax));
        if (this.EqualScale && this.XUnit == this.YUnit && !this._logX && !this._logY)
            xMagnitude = yMagnitude = Math.Max(xMagnitude, yMagnitude);
        var xIntervals = Math.Clamp((int)(area.Width / 100), 2, 6);
        var yIntervals = Math.Clamp((int)(area.Height / 36), 2, 4);
        AxisGrid xGrid, yGrid;
        if (this.EqualScale && !this._logX && !this._logY)
        {
            (xGrid, yGrid) = AxisTicks.CreateEqualLinear(
                this._xMin, this._xMax, this._yMin, this._yMax,
                Math.Min(xIntervals, yIntervals), Math.Min(area.Width, area.Height));
        }
        else
        {
            xGrid = AxisTicks.CreateGrid(this._xMin, this._xMax, xIntervals, this._logX, area.Width);
            yGrid = AxisTicks.CreateGrid(this._yMin, this._yMax, yIntervals, this._logY, area.Height);
        }
        return (new(this.XLabel, this.XUnit, xGrid.Major, this._logX, xMagnitude, xGrid.Minor),
            new(this.YLabel, this.YUnit, yGrid.Major, this._logY, yMagnitude, yGrid.Minor));
    }

    private void DrawYAxisLabel(Graphics g, RectangleF area, Brush textBrush, float tickWidth, string label)
    {
        if (string.IsNullOrEmpty(label)) return;
        var labelSize = g.MeasureString(label, this.Font);

        if (!this.VerticalYLabel)
        {
            using var subdued = new SolidBrush(SecondaryTextColor);
            g.DrawString(label, this.Font, subdued, this.Width - labelSize.Width - 14, 10);
            return;
        }

        var centerX = area.Left - 7 - tickWidth - 10 - labelSize.Height / 2;
        var state = g.Save();
        try
        {
            g.TranslateTransform(centerX, area.Top + area.Height / 2);
            g.RotateTransform(-90);
            g.DrawString(label, this.Font, textBrush, -labelSize.Width / 2, -labelSize.Height / 2);
        }
        finally
        {
            g.Restore(state);
        }
    }

    private void DrawXAxisTicks(Graphics g, RectangleF area, Pen grid, Brush textBrush, AxisDisplay axis)
    {
        var buffer = (stackalloc char[32]);

        foreach (var tick in axis.Ticks)
        {
            var x = AxisToScreenX(tick.Position, area);
            g.DrawLine(grid, x, area.Top, x, area.Bottom);
            var xt = axis.FormatTick(buffer, tick.Value);
            var xs = g.MeasureString(xt, this.Font);
            g.DrawString(xt, this.Font, textBrush, x - xs.Width / 2, area.Bottom + 5);
        }
    }

    private float DrawYAxisTicks(Graphics g, RectangleF area, Pen grid, Brush textBrush, AxisDisplay axis)
    {
        var buffer = (stackalloc char[32]);
        var maximumWidth = 0f;

        foreach (var tick in axis.Ticks)
        {
            var y = AxisToScreenY(tick.Position, area);
            g.DrawLine(grid, area.Left, y, area.Right, y);
            var yt = axis.FormatTick(buffer, tick.Value);
            var ys = g.MeasureString(yt, this.Font);
            maximumWidth = Math.Max(maximumWidth, ys.Width);
            g.DrawString(yt, this.Font, textBrush, area.Left - ys.Width - 7, y - ys.Height / 2);
        }
        return maximumWidth;
    }

    private void DrawEmptyState(Graphics g, RectangleF area)
    {
        if (this._hasDrawablePoints) return;

        using var textBrush = new SolidBrush(SecondaryTextColor);
        var message = this._series.Count > 0 && this._logY ? "No amplitudes within the log display range." : this.EmptyText;
        var size = g.MeasureString(message, this.Font);
        g.DrawString(message, this.Font, textBrush, area.Left + (area.Width - size.Width) / 2, area.Top + area.Height / 2);
    }

    /// <summary>Clips data, vectors, cursors, and highlights to the plotting area, then restores the graphics state.</summary>
    private void DrawPlotContent(Graphics g, RectangleF area)
    {
        var state = g.Save();
        try
        {
            g.SetClip(area);
            var emphasize = this._highlightNeighborhood.Count > 0;
            foreach (var series in this._series)
                DrawSeries(g, area, series, emphasize ? SeriesStyle.Muted : SeriesStyle.Normal);
            DrawCovarianceEllipse(g, area);
            DrawVector(g, area);
            DrawCursor(g, area);
            if (emphasize && this._highlightSeries is { } highlighted)
                DrawSeries(g, area, highlighted, SeriesStyle.Focused, this._highlightNeighborhood);
            DrawHighlight(g, area);
        }
        finally
        {
            g.Restore(state);
        }
    }

    /// <summary>Draws the cached one-SD boundary over data, below vectors and hover overlays, without per-frame arrays.</summary>
    private void DrawCovarianceEllipse(Graphics g, RectangleF area)
    {
        if (!this.ShowCovarianceEllipse || this.CovarianceEllipse.Count < 2) return;
        using var halo = new Pen(Color.White, 4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var pen = new Pen(this.Style.CovarianceEllipse, 1.6f) { DashStyle = DashStyle.Dash };
        // Complete the white backing first so adjacent segments cannot erase the foreground stroke.
        DrawCovarianceOutline(g, area, halo);
        DrawCovarianceOutline(g, area, pen);
    }

    /// <summary>Traces the cached ellipse with one stroke, without allocating screen-coordinate arrays.</summary>
    private void DrawCovarianceOutline(Graphics g, RectangleF area, Pen pen)
    {
        var previous = ToScreen(this.CovarianceEllipse[0], area);
        for (var i = 1; i < this.CovarianceEllipse.Count; i++)
        {
            var next = ToScreen(this.CovarianceEllipse[i], area);
            g.DrawLine(pen, previous, next);
            previous = next;
        }
    }

    private void DrawSeries(Graphics g, RectangleF area, PlotSeries series, SeriesStyle style,
        IReadOnlyList<PlotPoint>? points = null)
    {
        using var painter = new SeriesPainter(this, g, area, series, style);
        // Spectrum is reduced to min/max per pixel column; narrow peaks remain visible.
        foreach (var point in points ?? RenderPoints(series, area))
        {
            if (double.IsFinite(TransformX(point.X)) && double.IsFinite(TransformY(point.Y))) painter.Add(point, ToScreen(point, area));
            else painter.Break();
        }
        painter.Finish();
    }

    /// <summary>Draws one series' segments, isolated points and markers in a single pass, reusing native resources.</summary>
    private sealed class SeriesPainter : IDisposable
    {
        private readonly PlotView _view;
        private readonly Graphics _graphics;
        private readonly RectangleF _area;
        private readonly PlotSeries _series;
        private readonly SeriesStyle _style;
        private readonly Pen _pen;
        private readonly SolidBrush? _markerBrush;
        private readonly Pen? _weakPen;
        private PointF? _previous;
        private double _previousOrder;
        private object? _previousTag;
        private PointF? _isolatedPoint;

        internal SeriesPainter(PlotView view, Graphics graphics, RectangleF area, PlotSeries series, SeriesStyle style)
        {
            this._view = view;
            this._graphics = graphics;
            this._area = area;
            this._series = series;
            this._style = style;
            this._pen = new Pen(view.SeriesColor(series.Color, style), style == SeriesStyle.Focused ? 2.6f : 1.6f);
            // Reuse native drawing resources across markers instead of creating and disposing one per point.
            this._markerBrush = series.Markers || series.Lines ? new SolidBrush(view.SeriesColor(series.Color, style)) : null;
            this._weakPen = series.Markers ? new Pen(view.SeriesColor(view.Style.WeakPoint, style), style == SeriesStyle.Focused ? 1.8f : 1.4f) : null;
        }

        /// <summary>Ends the current line at a point that cannot be drawn.</summary>
        internal void Break()
        {
            DrawIsolatedPoint(this._graphics, this._area, this._isolatedPoint, this._markerBrush);
            this._isolatedPoint = null;
            this._previous = null;
        }

        /// <summary>Continues the line to a drawable point, or starts a new one, and draws its marker.</summary>
        internal void Add(PlotPoint point, PointF screen)
        {
            if (this._previous.HasValue && Joins(point)) DrawSegment(this._previous.Value, screen, point.Order);
            else
            {
                DrawIsolatedPoint(this._graphics, this._area, this._isolatedPoint, this._markerBrush);
                this._isolatedPoint = this._series.Lines && !this._series.Markers ? screen : null;
            }
            if (this._weakPen is { } weakPen && this._markerBrush is { } brush && this._area.Contains(screen))
                this._view.DrawMarker(this._graphics, screen, point, this._series, this._style, brush, weakPen);
            this._previous = point.Weak ? null : screen;
            this._previousOrder = point.Order;
            this._previousTag = point.Tag;
        }

        /// <summary>Draws a pending single point once the series ends.</summary>
        internal void Finish() => DrawIsolatedPoint(this._graphics, this._area, this._isolatedPoint, this._markerBrush);

        public void Dispose()
        {
            this._weakPen?.Dispose();
            this._markerBrush?.Dispose();
            this._pen.Dispose();
        }

        /// <summary>Whether a drawable point continues the line from the previous drawable point.</summary>
        private bool Joins(PlotPoint point) =>
            this._series.Lines && !point.Weak && this._series.CanConnect?.Invoke(this._previousTag, point.Tag) != false;

        private void DrawSegment(PointF from, PointF to, double order)
        {
            if (this._series.OrderColors)
                this._pen.Color = this._view.SeriesColor(this._view.Style.OrderPalette.GetColor((this._previousOrder + order) / 2), this._style);
            this._graphics.DrawLine(this._pen, from, to);
            this._isolatedPoint = null;
        }
    }

    /// <summary>Keeps isolated spectral bins visible when neighboring amplitudes are outside the log range.</summary>
    private static void DrawIsolatedPoint(Graphics g, RectangleF area, PointF? point, Brush? brush)
    {
        if (point is { } single && brush is not null && area.Contains(single))
        {
            g.FillEllipse(brush, single.X - 3, single.Y - 3, 6, 6);
        }
    }

    /// <summary>Uses an opaque pale color for context so overlapping trajectories do not accumulate opacity.</summary>
    private Color SeriesColor(Color color, SeriesStyle style) => style == SeriesStyle.Muted
        ? Color.FromArgb((color.R + 7 * this.BackColor.R) / 8,
            (color.G + 7 * this.BackColor.G) / 8, (color.B + 7 * this.BackColor.B) / 8)
        : color;

    private void DrawMarker(Graphics g, PointF screen, PlotPoint point, PlotSeries series, SeriesStyle style,
        SolidBrush brush, Pen weakPen)
    {
        var focused = style == SeriesStyle.Focused;
        var radius = series.MarkerShape == MarkerShape.Circle ? (focused ? 3.5f : 2.5f) : (focused ? 6.5f : 5f);
        if (focused)
        {
            using var halo = new SolidBrush(this.BackColor);
            g.FillEllipse(halo, screen.X - radius - 1.5f, screen.Y - radius - 1.5f, 2 * radius + 3, 2 * radius + 3);
        }
        if (point.Weak)
        {
            g.DrawLine(weakPen, screen.X - 3, screen.Y - 3, screen.X + 3, screen.Y + 3);
            g.DrawLine(weakPen, screen.X - 3, screen.Y + 3, screen.X + 3, screen.Y - 3);
            return;
        }

        var color = series.OrderColors ? this.Style.OrderPalette.GetColor(point.Order) : series.Color;
        brush.Color = SeriesColor(color, style);
        FillMarker(g, brush, screen, series.MarkerShape, radius);
    }

    /// <summary>Fills a centered marker without allocating a vertex array per point.</summary>
    private static void FillMarker(Graphics g, Brush brush, PointF center, MarkerShape shape, float radius)
    {
        if (shape == MarkerShape.Circle)
        {
            g.FillEllipse(brush, center.X - radius, center.Y - radius, 2 * radius, 2 * radius);
            return;
        }
        Span<PointF> vertices = stackalloc PointF[4];
        if (shape == MarkerShape.Diamond)
        {
            vertices[0] = new(center.X, center.Y - radius);
            vertices[1] = new(center.X + radius, center.Y);
            vertices[2] = new(center.X, center.Y + radius);
            vertices[3] = new(center.X - radius, center.Y);
            g.FillPolygon(brush, vertices);
        }
        else
        {
            // Equilateral triangles centered on their centroid cover the underlying circular marker.
            var direction = shape == MarkerShape.TriangleDown ? 1f : -1f;
            var halfWidth = 0.8660254f * radius;
            vertices[0] = new(center.X, center.Y + direction * radius);
            vertices[1] = new(center.X - halfWidth, center.Y - direction * radius / 2);
            vertices[2] = new(center.X + halfWidth, center.Y - direction * radius / 2);
            g.FillPolygon(brush, vertices[..3]);
        }
    }

    private void DrawVector(Graphics g, RectangleF area)
    {
        if (this.Vector is not { } vector) return;

        var origin = ToScreen(new PlotPoint(0, 0), area);
        var end = ToScreen(new PlotPoint(vector.X, vector.Y), area);
        using var pen = new Pen(this.Style.MeanVector, 2.5f) { EndCap = LineCap.ArrowAnchor };
        using var originPen = new Pen(this.Style.AxisBorder);
        g.DrawLine(pen, origin, end);
        g.DrawEllipse(originPen, origin.X - 3, origin.Y - 3, 6, 6);
    }

    private void DrawCursor(Graphics g, RectangleF area)
    {
        if (this.CursorX is not { } cursor || !double.IsFinite(TransformX(cursor))) return;

        var x = AxisToScreenX(TransformX(cursor), area);
        using var pen = new Pen(this.Style.SelectionCursor, 1.5f) { DashStyle = DashStyle.Dash };
        g.DrawLine(pen, x, area.Top, x, area.Bottom);
    }

    private void DrawHighlight(Graphics g, RectangleF area)
    {
        if (this._highlight is not { } highlight) return;

        var screen = ToScreen(highlight, area);
        using var pen = new Pen(this.Style.HoverRing, 2);
        g.DrawEllipse(pen, screen.X - 6, screen.Y - 6, 12, 12);
    }

    /// <summary>Reduces dense line spectra to endpoint and extremum samples per pixel column.</summary>
    /// <param name="series">Series to draw; dense line-only data is expected in ascending X order.</param>
    /// <param name="area">Pixel rectangle used to group adjacent samples.</param>
    /// <returns>Rendering samples without changing the source collection; marker series retain every supplied point.</returns>
    private IEnumerable<PlotPoint> RenderPoints(PlotSeries series, RectangleF area)
    {
        if (series.Markers || series.Points.Count <= area.Width * 3) return series.Points;
        var output = new List<PlotPoint>();
        var bucket = new List<PlotPoint>();
        var lastPixel = int.MinValue;
        foreach (var point in series.Points)
        {
            if (!double.IsFinite(TransformX(point.X))) continue;
            var pixel = (int)ToScreen(point, area).X;
            if (pixel != lastPixel && bucket.Count > 0)
            {
                output.AddRange(new[] { bucket[0], bucket.MinBy(p => p.Y), bucket.MaxBy(p => p.Y), bucket[^1] }.OrderBy(p => p.X));
                bucket.Clear();
            }
            bucket.Add(point);
            lastPixel = pixel;
        }
        if (bucket.Count > 0)
        {
            output.AddRange(
                new[] { bucket[0], bucket.MinBy(p => p.Y), bucket.MaxBy(p => p.Y), bucket[^1] }.OrderBy(p => p.X)
            );
        }
        return output;
    }

    #region mouse

    /// <inheritdoc/>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (this._areaZoomStart.HasValue)
        {
            if (e.Button == MouseButtons.Right) CancelAreaZoom();
            return;
        }
        this._areaZoomAwaitingRelease = false;
        if (!this.PlotArea.Contains(e.Location)) return;
        if (e.Button == MouseButtons.Left && ModifierKeys == Keys.Shift)
        {
            StartAreaZoom(e.Location);
            return;
        }
        if (e.Button == MouseButtons.Right)
        {
            SetHighlight(null, null);
            this._panStart = e.Location;
            this._panOrigin = (this._xMin, this._yMin);
            this.Capture = true;
        }
        if (e.Button == MouseButtons.Left && this.SelectX) XSelected?.Invoke(FromScreenX(e.X));
        else if (e.Button == MouseButtons.Left)
        {
            var modifiers = ModifierKeys;
            var tag = Inspect(e.Location);
            if (tag is not null) PointClicked?.Invoke(tag, modifiers);
        }
    }

    /// <inheritdoc/>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        // A canceled drag whose release happened elsewhere must not keep suppressing hover and selection.
        if (this._areaZoomAwaitingRelease && !this._areaZoomStart.HasValue && (e.Button & MouseButtons.Left) == 0)
            this._areaZoomAwaitingRelease = false;
        if (this._areaZoomAwaitingRelease)
        {
            if (this._areaZoomStart.HasValue) UpdateAreaZoom(e.Location);
            return;
        }
        if (this._panStart is { } start)
        {
            var dx = (e.X - start.X) / this.PlotArea.Width * (this._xMax - this._xMin);
            var dy = (e.Y - start.Y) / this.PlotArea.Height * (this._yMax - this._yMin);
            var width = this._xMax - this._xMin;
            var height = this._yMax - this._yMin;
            if (!IsValidXRange(this._panOrigin.X - dx, this._panOrigin.X - dx + width)) return;
            var previous = (this._xMin, this._xMax, this._yMin, this._yMax);
            this._xMin = this._panOrigin.X - dx;
            this._xMax = this._xMin + width;
            this._yMin = this._panOrigin.Y + dy;
            this._yMax = this._yMin + height;
            this.IsViewAdjusted |= previous != (this._xMin, this._xMax, this._yMin, this._yMax);
            Invalidate();
        }
        else if (e.Button == MouseButtons.Left && this.SelectX && this.PlotArea.Contains(e.Location))
            XSelected?.Invoke(FromScreenX(e.X));
        else Inspect(e.Location);
    }

    private object? Inspect(Point location)
    {
        var area = this.PlotArea;
        if (!area.Contains(location)) { SetHighlight(null, null); return null; }
        var nearest = new NearestPoint(null, null, 100.0);
        // Original neighbors omitted by display decimation remain inspectable in the focused overlay.
        if (this._highlightSeries is { Markers: true } highlighted)
            nearest = FindNearer(nearest, highlighted, this._highlightNeighborhood, location, area);
        foreach (var series in this._series)
            if (series.Markers) nearest = FindNearer(nearest, series, series.Points, location, area);
        SetHighlight(nearest.Point, nearest.Series);
        return nearest.Point?.Tag;
    }

    /// <summary>Closest point found so far within the hover radius, by squared screen distance.</summary>
    private readonly record struct NearestPoint(PlotPoint? Point, PlotSeries? Series, double SquaredDistance);

    /// <summary>Returns the first drawable point of <paramref name="points"/> strictly nearer than <paramref name="best"/>,
    /// scanning in order, or <paramref name="best"/> unchanged.</summary>
    private NearestPoint FindNearer(NearestPoint best, PlotSeries series, IReadOnlyList<PlotPoint> points, Point location, RectangleF area)
    {
        foreach (var point in points)
        {
            if (!double.IsFinite(TransformX(point.X)) || !double.IsFinite(TransformY(point.Y))) continue;
            var screen = ToScreen(point, area);
            if (!area.Contains(screen)) continue;
            var d = Math.Pow(screen.X - location.X, 2) + Math.Pow(screen.Y - location.Y, 2);
            if (d < best.SquaredDistance) best = new NearestPoint(point, series, d);
        }
        return best;
    }

    /// <summary>Highlights an external point using the first marker series, or clears the highlight when null.</summary>
    /// <param name="point">Point in this plot's physical coordinates, possibly omitted from its decimated background.</param>
    /// <remarks>Reuses local hover rendering without changing the viewport, showing a tooltip, or raising
    /// <see cref="PointInspected"/>, so linked plots cannot create notification loops.</remarks>
    internal void HighlightPoint(PlotPoint? point)
    {
        var series = point.HasValue ? this._series.FirstOrDefault(s => s.Markers) : null;
        SetHighlight(series is null ? null : point, series, notify: false);
    }

    /// <summary>Updates hover rendering independently of tooltip text and clears any previous neighborhood.</summary>
    private void SetHighlight(PlotPoint? point, PlotSeries? series, bool notify = true)
    {
        var external = point.HasValue && !notify;
        if (this._highlight == point && ReferenceEquals(this._highlightSeries, series) && this._highlightIsExternal == external) return;
        this._highlight = point;
        this._highlightIsExternal = external;
        this._highlightSeries = series;
        this._highlightNeighborhood = point?.Tag is { } tag && this.HoverNeighborhood is { } neighbors ? neighbors(tag) : [];
        var tip = !external && point?.Tag is { } described ? this.DescribePoint?.Invoke(described) ?? "" : "";
        if (tip != this._lastTip)
        {
            this._tooltip.SetToolTip(this, tip);
            this._lastTip = tip;
        }
        if (notify) PointInspected?.Invoke(point?.Tag);
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        // A delayed leave from this plot must not clear a newer highlight originating in the other plot.
        if (!this._highlightIsExternal) SetHighlight(null, null);
    }

    /// <inheritdoc/>
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (this._areaZoomAwaitingRelease)
        {
            if (e.Button == MouseButtons.Left) FinishAreaZoom(e.Location);
            return;
        }
        this._panStart = null;
        this.Capture = false;
    }
    /// <inheritdoc/>
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!this.Capture)
        {
            this._panStart = null;
            CancelAreaZoom();
        }
    }

    /// <inheritdoc/>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if ((keyData & Keys.KeyCode) == Keys.Escape) CancelAreaZoom();
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void StartAreaZoom(Point location)
    {
        this._panStart = null;
        this._areaZoomStart = location;
        this._areaZoomCorner = location;
        this._areaZoomAwaitingRelease = true;
        this._areaZoomPreviousCursor = this.Cursor;
        this.Cursor = Cursors.Cross;
        SetHighlight(null, null);
        this.Capture = true;
        Invalidate();
    }

    private void UpdateAreaZoom(Point location)
    {
        var area = this.PlotArea;
        this._areaZoomCorner = new PointF(Math.Clamp(location.X, area.Left, area.Right), Math.Clamp(location.Y, area.Top, area.Bottom));
        Invalidate();
    }

    private (double XMin, double XMax, double YMin, double YMax) AreaZoomBounds(PointF start)
    {
        var corner = this._areaZoomCorner;
        var area = this.PlotArea;
        var xMin = this._xMin + (Math.Min(start.X, corner.X) - (double)area.Left) / area.Width * (this._xMax - this._xMin);
        var xMax = this._xMin + (Math.Max(start.X, corner.X) - (double)area.Left) / area.Width * (this._xMax - this._xMin);
        var yMin = this._yMax - (Math.Max(start.Y, corner.Y) - (double)area.Top) / area.Height * (this._yMax - this._yMin);
        var yMax = this._yMax - (Math.Min(start.Y, corner.Y) - (double)area.Top) / area.Height * (this._yMax - this._yMin);
        if (this.EqualScale)
        {
            var side = Math.Max(xMax - xMin, yMax - yMin);
            if (corner.X >= start.X) xMax = xMin + side;
            else xMin = xMax - side;
            if (corner.Y >= start.Y) yMin = yMax - side;
            else yMax = yMin + side;
        }
        return (xMin, xMax, yMin, yMax);
    }

    private void FinishAreaZoom(Point location)
    {
        if (this._areaZoomStart is { } start)
        {
            UpdateAreaZoom(location);
            var (xMin, xMax, yMin, yMax) = AreaZoomBounds(start);
            if (Math.Abs(this._areaZoomCorner.X - start.X) >= 5 && Math.Abs(this._areaZoomCorner.Y - start.Y) >= 5 &&
                IsValidXRange(xMin, xMax) && double.IsFinite(yMin + yMax) && xMax - xMin >= 1e-18 && yMax - yMin >= 1e-18)
            {
                this.IsViewAdjusted |= (this._xMin, this._xMax, this._yMin, this._yMax) != (xMin, xMax, yMin, yMax);
                (this._xMin, this._xMax, this._yMin, this._yMax) = (xMin, xMax, yMin, yMax);
                SetHighlight(null, null);
            }
        }
        CancelAreaZoom();
        this._areaZoomAwaitingRelease = false;
    }

    private void CancelAreaZoom()
    {
        if (!this._areaZoomStart.HasValue) return;
        this._areaZoomStart = null;
        this.Cursor = this._areaZoomPreviousCursor;
        this._areaZoomPreviousCursor = null;
        this.Capture = false;
        Invalidate();
    }

    private void DrawAreaZoom(Graphics g, RectangleF area)
    {
        if (this._areaZoomStart is not { } start) return;
        var (xMin, xMax, yMin, yMax) = AreaZoomBounds(start);
        var rectangle = RectangleF.FromLTRB(AxisToScreenX(xMin, area), AxisToScreenY(yMax, area),
            AxisToScreenX(xMax, area), AxisToScreenY(yMin, area));
        var state = g.Save();
        g.SetClip(area);
        using var fill = new SolidBrush(Color.FromArgb(32, this.Style.SelectionCursor));
        using var outline = new Pen(this.Style.SelectionCursor, 1) { DashStyle = DashStyle.Dash };
        g.FillRectangle(fill, rectangle);
        g.DrawRectangle(outline, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height);
        g.Restore(state);
    }
    /// <inheritdoc/>
    protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); ResetView(); }
    /// <inheritdoc/>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (e is HandledMouseEventArgs { Handled: true } || e.Delta == 0 || !this.PlotArea.Contains(e.Location)) return;
        if ((ModifierKeys & Keys.Control) == 0)
        {
            if (this.SelectX && XSelectionScrolled is { } scroll)
            {
                if (e is HandledMouseEventArgs selectionWheel) selectionWheel.Handled = true;
                scroll(e.Delta);
            }
            return;
        }
        var factor = e.Delta > 0 ? 0.8 : 1.25;
        var x = FromScreenAxisX(e.X);
        var y = FromScreenY(e.Y);
        var xMin = x + (this._xMin - x) * factor;
        var xMax = x + (this._xMax - x) * factor;
        var yMin = y + (this._yMin - y) * factor;
        var yMax = y + (this._yMax - y) * factor;
        if (!IsValidXRange(xMin, xMax) || !double.IsFinite(yMin + yMax) || xMax - xMin < 1e-18 || yMax - yMin < 1e-18) return;
        if (e is HandledMouseEventArgs wheel) wheel.Handled = true;
        this.IsViewAdjusted |= (this._xMin, this._xMax, this._yMin, this._yMax) != (xMin, xMax, yMin, yMax);
        (this._xMin, this._xMax, this._yMin, this._yMax) = (xMin, xMax, yMin, yMax);
        SetHighlight(null, null);
        Invalidate();
    }

    #endregion mouse

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing) this._tooltip.Dispose();
        base.Dispose(disposing);
    }
}

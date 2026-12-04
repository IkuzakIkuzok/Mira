using Mira.Core.Analysis;
using System.Globalization;

namespace Mira.Controls;

/// <summary>Quiet, responsive auxiliary readout for block-distribution shape; never overlays the plot.</summary>
internal sealed class IqStatisticsView : Control
{
    private static readonly string[] Labels = ["SD ratio", "Principal axis", "Corr. ρ(I,Q)", "Blocks"];
    private readonly string[] _values = ["—", "—", "—", "—"];
    private string _note = "1σ axes; not a confidence region";
    private IqCovariance? _statistics;

    internal IqStatisticsView()
    {
        this.DoubleBuffered = true;
        this.ResizeRedraw = true;
        this.BackColor = Color.White;
        this.ForeColor = Color.FromArgb(89, 104, 118);
        this.AccessibleName = "I/Q block covariance statistics";
    }

    /// <summary>Updates cached text only when a new selection's statistics arrive.</summary>
    internal void SetData(IqCovariance statistics)
    {
        if (ReferenceEquals(statistics, this._statistics)) return;
        this._statistics = statistics;
        this._values[0] = FormatSdRatio(statistics.SdRatio);
        this._values[1] = FormatPrincipalAxis(statistics.PrincipalAxisDegrees);
        this._values[2] = statistics.Correlation is { } correlation ? Number(correlation, "0.00") : "—";
        this._values[3] = statistics.Blocks.ToString("N0", CultureInfo.CurrentCulture);
        var details = Details(statistics);
        this._note = (details.Count > 0 ? string.Join("; ", details) + "\n" : "") + "1σ axes; not a confidence region";
        this.AccessibleDescription = string.Join("; ", Labels.Zip(this._values, (label, value) => $"{label}: {value}")) + "; " + this._note;
        Invalidate();
    }

    /// <summary>Major-to-minor SD ratio: two decimals below 1000, three significant digits above, ∞ for a flat minor axis.</summary>
    private static string FormatSdRatio(double? ratio) => ratio switch
    {
        null => "—",
        double.PositiveInfinity => "∞",
        { } value => Number(value, value < 1000 ? "0.00" : "G3") + "×",
    };

    /// <summary>Principal-axis angle: values that display as 90.0° are shown as the equivalent −90.0°.</summary>
    private static string FormatPrincipalAxis(double? degrees) => degrees is { } angle
        ? Number(Math.Round(angle, 1) >= 90 ? -90 : angle, "0.0") + "°"
        : "—";

    /// <summary>Reasons the statistics are limited, in display order.</summary>
    private static List<string> Details(IqCovariance statistics)
    {
        var details = new List<string>();
        if (statistics.Blocks < 2) details.Add("Need 2 blocks");
        else if (!statistics.IsDefined) details.Add("Covariance unavailable");
        else if (statistics.MajorSd == 0) details.Add("No spread");
        if (statistics.Blocks is >= 2 and < IqCovariance.FewBlocksThreshold) details.Add("Few blocks");
        if (statistics.ExcludedBlocks > 0) details.Add($"{statistics.ExcludedBlocks:N0} non-finite omitted");
        return details;
    }

    private static string Number(double value, string format)
    {
        // Avoid a visually significant negative sign for values that round to zero.
        if (format == "0.00" && Math.Abs(value) < 0.005 || format == "0.0" && Math.Abs(value) < 0.05) value = 0;
        return value.ToString(format, CultureInfo.InvariantCulture).Replace('-', '−');
    }

    /// <inheritdoc/>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var compact = this.Width > 280 && this.Height < this.Font.Height * 8;
        var rowHeight = this.Font.Height + 8;
        using var brush = new SolidBrush(this.ForeColor);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        for (var i = 0; i < Labels.Length; i++)
        {
            var width = compact ? this.Width / 2 : this.Width;
            var x = compact ? i % 2 * width : 0;
            var y = (compact ? i / 2 : i) * rowHeight;
            var labelWidth = Math.Min(width * 0.61f, 110f);
            e.Graphics.DrawString(Labels[i], this.Font, brush, new RectangleF(x, y, labelWidth, rowHeight), format);
            e.Graphics.DrawString(this._values[i], this.Font, brush, new RectangleF(x + labelWidth, y, width - labelWidth, rowHeight), format);
        }
        var noteY = rowHeight * (compact ? 2 : 4) + 6;
        e.Graphics.DrawString(this._note, this.Font, brush, new RectangleF(0, noteY, this.Width, Math.Max(1, this.Height - noteY)));
    }
}

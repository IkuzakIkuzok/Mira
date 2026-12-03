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
        this._values[0] = statistics.SdRatio is { } ratio ? double.IsPositiveInfinity(ratio) ? "∞" : Number(ratio, ratio < 1000 ? "0.00" : "G3") + "×" : "—";
        this._values[1] = statistics.PrincipalAxisDegrees is { } angle ? Number(Math.Round(angle, 1) >= 90 ? -90 : angle, "0.0") + "°" : "—";
        this._values[2] = statistics.Correlation is { } correlation ? Number(correlation, "0.00") : "—";
        this._values[3] = statistics.Blocks.ToString("N0", CultureInfo.CurrentCulture);
        var detail = statistics.Blocks < 2 ? "Need 2 blocks" : !statistics.IsDefined ? "Covariance unavailable"
            : statistics.MajorSd == 0 ? "No spread" : "";
        if (statistics.Blocks is >= 2 and < IqCovariance.FewBlocksThreshold)
            detail += (detail.Length > 0 ? "; " : "") + "Few blocks";
        if (statistics.ExcludedBlocks > 0) detail += (detail.Length > 0 ? "; " : "") + $"{statistics.ExcludedBlocks:N0} non-finite omitted";
        this._note = (detail.Length > 0 ? detail + "\n" : "") + "1σ axes; not a confidence region";
        this.AccessibleDescription = string.Join("; ", Labels.Zip(this._values, (label, value) => $"{label}: {value}")) + "; " + this._note;
        Invalidate();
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

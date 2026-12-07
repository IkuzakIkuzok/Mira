using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Formatting;
using System.ComponentModel;
using System.Text;

namespace Mira;

/// <summary>Modeless inspection of raw waveform means, bound only to committed source and population changes.</summary>
[DesignerCategory("Code")]
internal sealed class LongTermAnalysisForm : Form
{
    private readonly PlotSettings _settings;
    private readonly ComboBox _mode = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 215, AccessibleName = "Mean voltage display mode" };
    private readonly Label _file = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _counts = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _details = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(8, 0, 8, 0), BackColor = Color.FromArgb(232, 241, 247) };
    private readonly PlotView _plot = new()
    {
        Title = "Mean waveform voltage vs elapsed time", XLabel = "Elapsed time", XUnit = "s",
        YLabel = "Mean voltage", YUnit = "V", AccessibleName = "Mean waveform voltage vs elapsed time"
    };
    private WaveformSet? _source;
    private bool _exclude;
    private CancellationTokenSource? _operation;
    private LongTermPlotData? _plotData;

    /// <summary>Creates a resizable companion window; the owner supplies data without a separate file reader.</summary>
    internal LongTermAnalysisForm() : this(PlotSettings.Default) { }

    /// <summary>Creates a companion using the shared startup plot settings.</summary>
    /// <remarks>Null settings throw ArgumentNullException.</remarks>
    internal LongTermAnalysisForm(PlotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        this._settings = settings;
        this._plot.Style = settings.Style;
        this.Text = "Mira — Long-term analysis";
        this.ClientSize = new Size(1080, 720);
        this.MinimumSize = new Size(760, 500);
        this.StartPosition = FormStartPosition.CenterParent;
        this.AutoScaleMode = AutoScaleMode.Dpi;
        this.Font = new Font("Segoe UI", 9f);
        this.BackColor = Color.FromArgb(243, 246, 249);
        this.ForeColor = Color.FromArgb(37, 52, 68);
        this._mode.Items.AddRange(["Absolute", "Relative to overall mean"]);
        this._mode.SelectedIndex = 0;
        this._mode.SelectedIndexChanged += (_, _) => RenderPlot();
        this._plot.PointInspected += InspectPoint;
        // Details live below the plot; no tooltip covers a mean-voltage point.
        var reset = new Button { Text = "Reset axes", AutoSize = true };
        reset.Click += (_, _) => this._plot.ResetView();
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        controls.Controls.Add(new Label { Text = "Display", AutoSize = true, Margin = new Padding(0, 7, 8, 0) });
        controls.Controls.Add(this._mode);
        controls.Controls.Add(reset);
        var notes = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(96, 111, 125),
            Text = "Original calibrated means, before FFT preprocessing. Orange markers: possibly clipped.\nCtrl+wheel: zoom   Shift+drag: zoom to area   Right-drag: pan   Double-click: reset. Recording times are software timestamps."
        };
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(12) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        root.Controls.Add(this._file, 0, 0);
        root.Controls.Add(controls, 0, 1);
        root.Controls.Add(this._counts, 0, 2);
        root.Controls.Add(this._plot, 0, 3);
        root.Controls.Add(this._details, 0, 4);
        root.Controls.Add(notes, 0, 5);
        this.Controls.Add(root);
        this._plot.EmptyText = "Open a measurement in the main window.";
        ResetDetails();
    }

    /// <summary>Binds an accepted main-window dataset/population; unchanged FFT or selection settings do not trigger work.</summary>
    /// <param name="data">Committed source; compared by identity, so reopening the same path rebinds.</param>
    /// <param name="excludePossiblyClipped">Committed population setting.</param>
    /// <remarks>The latest operation alone can publish, including A-B-A source changes. Old-file geometry is cleared
    /// while its replacement is prepared. Cancellation never publishes partial mean or display caches.</remarks>
    internal async Task BindAsync(WaveformSet data, bool excludePossiblyClipped)
    {
        if (this.IsDisposed) return;
        if (ReferenceEquals(this._source, data) && this._exclude == excludePossiblyClipped && (this._plotData is not null || this._operation is not null)) return;
        using var operation = new CancellationTokenSource();
        this._operation?.Cancel();
        this._operation = operation;
        this._source = data;
        this._exclude = excludePossiblyClipped;
        this._plotData = null;
        this.Text = $"Mira — Long-term analysis — {Path.GetFileName(data.Source)}";
        this._file.Text = data.Source;
        this._counts.Text = "Preparing original waveform means…";
        this._plot.EmptyText = "Preparing mean waveform voltage…";
        this._plot.SetData([]);
        ResetDetails();
        try
        {
            var prepared = await Task.Run(() => new LongTermPlotData(
                LongTermAnalysis.Create(data, excludePossiblyClipped, operation.Token), this._settings.ClippedMarker, operation.Token), operation.Token);
            if (this.IsDisposed || operation.IsCancellationRequested || this._operation != operation || !ReferenceEquals(this._source, data) || this._exclude != excludePossiblyClipped) return;
            this._plotData = prepared;
            RenderPlot();
        }
        catch (OperationCanceledException) { }
        catch (OutOfMemoryException)
        {
            if (!this.IsDisposed && this._operation == operation)
            {
                this._counts.Text = "Insufficient memory to prepare long-term data. Close and reopen this window to retry.";
                this._plot.EmptyText = "Mean-voltage data unavailable.";
                this._plot.Invalidate();
            }
        }
        finally { if (this._operation == operation) this._operation = null; }
    }

    /// <summary>Whether means are shown relative to the overall mean; the selector's second item is "Relative to overall mean".</summary>
    private bool ShowRelative => this._mode.SelectedIndex == 1;

    // Fixed wording plus bounded count and mean-voltage widths, with margin for wider numbers.
    private const int PlotSummaryTextCapacity = 384;

    private void RenderPlot()
    {
        if (this._plotData is not { } prepared) return;
        var analysis = prepared.Analysis;
        var relative = this.ShowRelative;
        var text = new StringBuilder(PlotSummaryTextCapacity);
        text.Append($"Total {analysis.Data.Count:N0} / {ClippingSummary.Format(analysis.Data)} / Used {analysis.UsedCount:N0}    Exclusion {(analysis.ExcludePossiblyClipped ? "ON" : "OFF")}\n");
        text.Append("Overall mean = ");
        if (analysis.OverallMean is { } mean) text.Append($"{SiUnits.Quantity(mean, "V", 9)}");
        else text.Append('—');
        text.Append(" (all finite used waveform means, including records without a timestamp).\n");
        text.Append($"Plottable {analysis.Points.Count:N0} / Displayed {prepared.Absolute.Count:N0}. Omitted: {analysis.MissingTimeCount:N0} without comparable time, {analysis.InvalidMeanCount:N0} invalid mean.");
        if (analysis.HasNonmonotonicTimes) text.Append(" Times decrease; acquisition-order lines.");
        this._counts.Text = text.ToString();
        this._plot.YLabel = relative ? "Deviation from overall mean" : "Mean voltage";
        this._plot.EmptyText = analysis.UsedCount == 0 ? "No acquisitions used. Change exclusion in the main window."
            : analysis.OverallMean is null ? "No finite waveform means are available."
            : "No comparable recording times; the original first timestamp defines elapsed time.";
        var points = relative ? prepared.Relative : prepared.Absolute;
        var flagged = relative ? prepared.FlaggedRelative : prepared.FlaggedAbsolute;
        // Marker mode bypasses the spectrum renderer's ascending-X reduction: recording times may go backwards.
        var meanSeries = new PlotSeries(relative ? "Mean voltage − overall mean" : "Original waveform mean", this._settings.LongTermMean, points, true, true)
        { CanConnect = LongTermPlotData.CanConnect };
        // Draw flagged markers last without changing the complete mean-voltage line or its continuity.
        this._plot.SetData([meanSeries, .. flagged]);
        ResetDetails();
    }

    // Fixed wording plus bounded acquisition, timestamp, time, and voltage widths, with margin for wider numbers.
    private const int PointDetailsTextCapacity = 192;

    private void InspectPoint(object? tag)
    {
        if (tag is not MeanVoltagePoint point || this._plotData is not { Analysis: var analysis }) return;
        var waveform = analysis.Data.Waveforms[point.AcquisitionIndex];
        var relative = analysis.OverallMean is { } mean ? point.MeanVoltage - mean : double.NaN;
        var text = new StringBuilder(PointDetailsTextCapacity);
        text.Append($"Acquisition {point.AcquisitionIndex + 1:N0}");
        text.Append($"    Recorded {waveform.RecordedAt:yyyy-MM-dd HH:mm:ss.fff}");
        text.Append($"    Elapsed {SiUnits.Quantity(point.ElapsedSeconds, "s", 9)}\n");
        text.Append($"Mean voltage = {SiUnits.Quantity(point.MeanVoltage, "V", 9)}");
        text.Append("    Relative = ");
        if (double.IsFinite(relative)) text.Append($"{SiUnits.Quantity(relative, "V", 9)}");
        else text.Append('—');
        text.Append("    Possibly clipped: ");
        if (waveform.ClippingFlags == ClippingFlags.None) text.Append("No");
        else text.Append($"Yes ({ClippingSummary.CategoryName(waveform.ClippingFlags)})");
        this._details.Text = text.ToString();
    }

    private void ResetDetails() => this._details.Text = "Hover a point to inspect its original acquisition number, recording time, mean voltage and clipping flag.";

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._operation?.Cancel();
            this._plotData = null;
            this._source = null;
        }
        base.Dispose(disposing);
    }
}

using System.ComponentModel;
using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Formatting;

namespace Mira;

/// <summary>Modeless mean-waveform inspection with independent baseline correction.</summary>
[DesignerCategory("Code")]
internal sealed class TimeDomainAnalysisForm : Form
{
    private readonly PlotSettings _settings;
    private readonly ComboBox _preprocess = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180, AccessibleName = "Preprocess", FormattingEnabled = true };
    private readonly Label _file = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _counts = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly PlotView _plot = new()
    {
        Title = "Mean waveform", XLabel = "Time", XUnit = "s",
        YLabel = "Mean voltage", YUnit = "V", AccessibleName = "Mean waveform"
    };
    private WaveformSet? _source;
    private bool _exclude;
    private Preprocessing _preparedPreprocessing;
    private CancellationTokenSource? _operation;
    private MeanWaveform? _meanWaveform;

    /// <summary>Creates a companion with default plot settings and mean removal.</summary>
    internal TimeDomainAnalysisForm() : this(PlotSettings.Default, Preprocessing.RemoveMean) { }

    /// <summary>Creates a companion with shared plot settings and its initial baseline selection.</summary>
    /// <exception cref="ArgumentNullException">Settings are null.</exception>
    /// <exception cref="ArgumentException">The preprocessing value is undefined.</exception>
    internal TimeDomainAnalysisForm(PlotSettings settings, Preprocessing initialPreprocessing)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!Enum.IsDefined(initialPreprocessing)) throw new ArgumentException("Unsupported preprocessing.", nameof(initialPreprocessing));
        this._settings = settings;
        this._plot.Style = settings.Style;
        this.Text = "Mira — Time-domain analysis";
        this.ClientSize = new Size(1080, 640);
        this.MinimumSize = new Size(760, 460);
        this.StartPosition = FormStartPosition.CenterParent;
        this.AutoScaleMode = AutoScaleMode.Dpi;
        this.Font = new Font("Segoe UI", 9f);
        this.BackColor = Color.FromArgb(243, 246, 249);
        this.ForeColor = Color.FromArgb(37, 52, 68);
        this._preprocess.Format += (_, e) => { if (e.ListItem is Preprocessing preprocessing) e.Value = MainForm.PreprocessingText(preprocessing); };
        foreach (var preprocessing in Enum.GetValues<Preprocessing>()) this._preprocess.Items.Add(preprocessing);
        this._preprocess.SelectedItem = initialPreprocessing;
        this._preprocess.SelectedIndexChanged += (_, _) => { if (this._source is { } data) _ = BindAsync(data, this._exclude); };
        var reset = new Button { Text = "Reset axes", AutoSize = true };
        reset.Click += (_, _) => this._plot.ResetView();
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        controls.Controls.Add(new Label { Text = "Preprocess", AutoSize = true, Margin = new Padding(0, 7, 8, 0) });
        controls.Controls.Add(this._preprocess);
        controls.Controls.Add(reset);
        var notes = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(96, 111, 125),
            Text = "Equal-weight average of the used acquisitions after each one's preprocessing; no window is applied.\nComponents not phase-locked to the acquisition start average toward zero.   Ctrl+wheel: zoom   Right-drag: pan   Double-click: reset."
        };
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.Controls.Add(this._file, 0, 0);
        root.Controls.Add(controls, 0, 1);
        root.Controls.Add(this._counts, 0, 2);
        root.Controls.Add(this._plot, 0, 3);
        root.Controls.Add(notes, 0, 4);
        this.Controls.Add(root);
        this._plot.EmptyText = "Open a measurement in the main window.";
    }

    /// <summary>Binds committed data and exclusion, skipping an unchanged prepared or pending selection.</summary>
    /// <remarks>UI-thread only. Each replacement cancels prior work; operation identity rejects stale A-B-A completions.</remarks>
    internal async Task BindAsync(WaveformSet data, bool excludePossiblyClipped)
    {
        if (this.IsDisposed) return;
        var preprocessing = (Preprocessing)this._preprocess.SelectedItem!;
        if (ReferenceEquals(this._source, data) && this._exclude == excludePossiblyClipped && this._preparedPreprocessing == preprocessing &&
            (this._meanWaveform is not null || this._operation is not null)) return;
        using var operation = new CancellationTokenSource();
        this._operation?.Cancel();
        this._operation = operation;
        this._source = data;
        this._exclude = excludePossiblyClipped;
        this._preparedPreprocessing = preprocessing;
        this._meanWaveform = null;
        this.Text = $"Mira — Time-domain analysis — {Path.GetFileName(data.Source)}";
        this._file.Text = data.Source;
        this._counts.Text = "Preparing mean waveform…";
        this._plot.EmptyText = "Preparing mean waveform…";
        this._plot.SetData([]);
        try
        {
            var prepared = await Task.Run(() =>
            {
                var analysis = MeanWaveform.Create(data, preprocessing, excludePossiblyClipped, operation.Token);
                var points = new PlotPoint[analysis.Voltages.Count];
                for (var k = 0; k < points.Length; k++)
                {
                    if ((k & 4095) == 0) operation.Token.ThrowIfCancellationRequested();
                    points[k] = new PlotPoint(data.TimeOrigin + k * data.SampleInterval, analysis.Voltages[k]);
                }
                return (Analysis: analysis, Points: Array.AsReadOnly(points));
            }, operation.Token);
            if (this.IsDisposed || operation.IsCancellationRequested || this._operation != operation || !ReferenceEquals(this._source, data) ||
                this._exclude != excludePossiblyClipped || (Preprocessing)this._preprocess.SelectedItem! != preprocessing) return;
            this._meanWaveform = prepared.Analysis;
            this._counts.Text = $"Total {data.Count:N0} / {ClippingSummary.Format(data)} / Used {prepared.Analysis.UsedCount:N0}    Exclusion {(excludePossiblyClipped ? "ON" : "OFF")}\n" +
                $"Samples {data.SampleCount:N0}    Δt = {SiUnits.Format(data.SampleInterval, "s")}    Time axis [{SiUnits.Format(data.TimeOrigin, "s")}, {SiUnits.Format(data.LastSampleTime, "s")}]";
            this._plot.EmptyText = "No acquisitions used. Change exclusion in the main window.";
            this._plot.SetData([new PlotSeries("Mean of used acquisitions", this._settings.CoherentAmplitude, prepared.Points)]);
        }
        catch (OperationCanceledException) { }
        catch (OutOfMemoryException)
        {
            if (!this.IsDisposed && this._operation == operation)
            {
                this._meanWaveform = null;
                this._counts.Text = "Insufficient memory to prepare time-domain data. Close and reopen this window to retry.";
                this._plot.EmptyText = "Mean-waveform data unavailable.";
                this._plot.Invalidate();
            }
        }
        finally { if (this._operation == operation) this._operation = null; }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._operation?.Cancel();
            this._meanWaveform = null;
            this._source = null;
        }
        base.Dispose(disposing);
    }
}

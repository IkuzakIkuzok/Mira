using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Formatting;
using System.ComponentModel;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Mira;

/// <summary>Modeless mean-waveform inspection with independent baseline correction.</summary>
[DesignerCategory("Code")]
internal sealed partial class TimeDomainAnalysisForm : Form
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
    internal const int MaxSelectedBlocks = 20;
    private readonly CheckBox _showMean = new() { Text = "Mean", Checked = true, AutoSize = true, AccessibleName = "Show mean waveform" };
    private readonly TextBox _blocks = new() { Width = 180, AccessibleName = "Blocks to overlay" };
    private readonly Button _clearBlocks = new() { Text = "Clear", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, AccessibleName = "Clear blocks" };
    private readonly ToolTip _toolTip = new();
    private readonly Label _blocksError = new() { AutoSize = true, ForeColor = Color.FromArgb(176, 48, 32) };
    private int _blockSize = 1;
    private int[] _selectedBlocks = [];
    private PreparedWaveform? _preparedMean;
    private PreparedWaveform[] _preparedBlocks = [];
    private bool _resetPending;
    private sealed record PreparedWaveform(MeanWaveform Analysis, IReadOnlyList<PlotPoint> Points);
    private int TotalBlocks => this._source is { } data ? (data.Count - 1) / this._blockSize + 1 : 0;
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
        this._preprocess.SelectedIndexChanged += (_, _) => { if (this._source is { } data) _ = BindAsync(data, this._exclude, this._blockSize); };
        var reset = new Button { Text = "Reset axes", AutoSize = true, Margin = new Padding(24, 3, 3, 3) };
        reset.Click += (_, _) => this._plot.ResetView();
        this._clearBlocks.Click += (_, _) => SetBlocks([]);
        this._toolTip.SetToolTip(this._clearBlocks, "Remove all block overlays");
        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Margin = Padding.Empty };
        controls.Controls.Add(new Label { Text = "Preprocess", AutoSize = true, Margin = new Padding(0, 7, 8, 0) });
        controls.Controls.Add(this._preprocess);
        controls.Controls.Add(this._showMean);
        controls.Controls.Add(new Label { Text = "Blocks", AutoSize = true, Margin = new Padding(6, 7, 3, 0) });
        controls.Controls.Add(this._blocks);
        controls.Controls.Add(this._clearBlocks);
        controls.Controls.Add(reset);
        controls.SetFlowBreak(reset, true);
        controls.Controls.Add(this._blocksError);
        this._showMean.CheckedChanged += (_, _) => { if (this._operation is null) Publish(false); };
        this._blocks.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            CommitBlocks();
        };
        this._blocks.Leave += (_, _) => { if (this.ActiveControl != this._clearBlocks) CommitBlocks(); };
        var notes = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(96, 111, 125),
            Text = "Equal-weight average of the used acquisitions after each one's preprocessing; no window is applied.\nComponents not phase-locked to the acquisition start average toward zero.   Ctrl+wheel: zoom   Right-drag: pan   Double-click: reset.\nCtrl+click a Phase evolution or Complex plane point in the main window to toggle its block."
        };
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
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
    internal Task BindAsync(WaveformSet data, bool excludePossiblyClipped, int blockSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(blockSize, 1);
        if (this.IsDisposed) return Task.CompletedTask;
        var preprocessing = (Preprocessing)this._preprocess.SelectedItem!;
        var sameData = ReferenceEquals(this._source, data);
        var sameMean = sameData && this._exclude == excludePossiblyClipped && this._preparedPreprocessing == preprocessing;
        var sameBlocks = sameData && this._blockSize == blockSize;
        if (sameMean && sameBlocks && (this._meanWaveform is not null || this._operation is not null)) return Task.CompletedTask;
        if (!sameBlocks)
        {
            this._selectedBlocks = [];
            this._blocks.Text = "";
            this._blocksError.Text = "";
        }
        if (!sameMean) this._preparedMean = null;
        this._source = data;
        this._exclude = excludePossiblyClipped;
        this._blockSize = blockSize;
        this._preparedPreprocessing = preprocessing;
        this.Text = $"Mira — Time-domain analysis — {Path.GetFileName(data.Source)}";
        this._file.Text = data.Source;
        return PrepareAsync(true);
    }

    private async Task PrepareAsync(bool resetView)
    {
        if (this._source is not { } data || this.IsDisposed) return;
        this._resetPending |= resetView;
        using var operation = new CancellationTokenSource();
        this._operation?.Cancel();
        this._operation = operation;
        var preprocessing = this._preparedPreprocessing;
        var exclude = this._exclude;
        var blockSize = this._blockSize;
        var blocks = this._selectedBlocks;
        var cachedMean = this._preparedMean;
        if (cachedMean is null)
        {
            this._meanWaveform = null;
            this._preparedBlocks = [];
            this._plot.EmptyText = "Preparing mean waveform…";
            this._plot.SetData([]);
        }
        this._counts.Text = "Preparing mean waveform…";
        try
        {
            var (preparedMean, preparedBlocks) = await Task.Run(() =>
            {
                PreparedWaveform Prepare(MeanWaveform analysis)
                {
                    var points = new PlotPoint[analysis.Voltages.Count];
                    for (var k = 0; k < points.Length; k++)
                    {
                        if ((k & 4095) == 0) operation.Token.ThrowIfCancellationRequested();
                        points[k] = new PlotPoint(data.TimeOrigin + k * data.SampleInterval, analysis.Voltages[k]);
                    }
                    return new PreparedWaveform(analysis, Array.AsReadOnly(points));
                }
                var mean = cachedMean ?? Prepare(MeanWaveform.Create(data, preprocessing, exclude, operation.Token));
                var overlays = blocks.Select(block =>
                {
                    var first = (block - 1) * blockSize;
                    return Prepare(MeanWaveform.Create(data, preprocessing, exclude, first, Math.Min(blockSize, data.Count - first), operation.Token));
                }).ToArray();
                operation.Token.ThrowIfCancellationRequested();
                return (Mean: mean, Blocks: overlays);
            }, operation.Token);
            if (this.IsDisposed || operation.IsCancellationRequested || this._operation != operation) return;
            this._preparedMean = preparedMean;
            this._meanWaveform = preparedMean.Analysis;
            this._preparedBlocks = preparedBlocks;
            Publish(this._resetPending);
            this._resetPending = false;
        }
        catch (OperationCanceledException) { }
        catch (OutOfMemoryException)
        {
            if (!this.IsDisposed && this._operation == operation)
            {
                this._plot.EmptyText = "Mean-waveform data unavailable.";
                this._plot.SetData([]);
                this._counts.Text = "Insufficient memory to prepare time-domain data. Close and reopen this window to retry.";
            }
        }
        finally { if (this._operation == operation) this._operation = null; }
    }

    private void Publish(bool resetView)
    {
        if (this._source is not { } data || this._preparedMean is not { } mean) return;
        var series = new List<PlotSeries>();
        var unused = new List<int>();
        foreach (var block in this._preparedBlocks)
        {
            var number = block.Analysis.FirstAcquisition / this._blockSize + 1;
            if (block.Analysis.UsedCount == 0) { unused.Add(number); continue; }
            var order = (number - 1) / (double)Math.Max(1, this.TotalBlocks - 1);
            series.Add(new PlotSeries($"Block {number:N0}", this._settings.Style.OrderPalette.GetColor(order), block.Points) { InLegend = false });
        }
        if (this._selectedBlocks.Length > 0)
            series.Add(new PlotSeries("Selected blocks (color: acquisition order)", Color.Empty, [], OrderColors: true));
        // Drawn last so the usually smaller mean stays visible over block waveforms.
        if (this._showMean.Checked) series.Add(new PlotSeries("Mean of used acquisitions", this._settings.CoherentAmplitude, mean.Points));
        this._counts.Text = $"Total {data.Count:N0} / {ClippingSummary.Format(data)} / Used {mean.Analysis.UsedCount:N0}    Exclusion {(this._exclude ? "ON" : "OFF")}\n" +
            $"Samples {data.SampleCount:N0}    Δt = {SiUnits.Format(data.SampleInterval, "s")}    Time axis [{SiUnits.Format(data.TimeOrigin, "s")}, {SiUnits.Format(data.LastSampleTime, "s")}]\n" +
            $"Block size {this._blockSize:N0} ({this.TotalBlocks:N0} blocks)    Shown: {(this._selectedBlocks.Length == 0 ? "none" : Normalize(this._selectedBlocks))}" +
            (unused.Count == 0 ? "" : $"    No used acquisitions: {Normalize(unused)}");
        this._plot.EmptyText = "No acquisitions used. Change exclusion in the main window.";
        this._plot.SetData(series, resetView: resetView || !this._plot.IsViewAdjusted);
    }

    private void CommitBlocks()
    {
        if (this._source is null) { this._blocksError.Text = "Open a measurement first"; return; }
        var selected = new SortedSet<int>();
        foreach (var token in BlockSeparator().Split(this._blocks.Text).Where(t => t.Length > 0))
        {
            var match = BlockToken().Match(token);
            if (!match.Success || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var first) || first < 1 ||
                !int.TryParse(match.Groups[2].Success ? match.Groups[2].Value : match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var last) || last < first)
            { this._blocksError.Text = $"Invalid: {token}"; return; }
            if (first > this.TotalBlocks || last > this.TotalBlocks)
            { this._blocksError.Text = $"Block {(first > this.TotalBlocks ? first : last):N0} exceeds {this.TotalBlocks:N0} blocks"; return; }
            for (var n = first; ; n++)
            {
                selected.Add(n);
                if (selected.Count > MaxSelectedBlocks) { this._blocksError.Text = "At most 20 blocks"; return; }
                if (n == last) break;
            }
        }
        SetBlocks([.. selected]);
    }

    internal void ToggleBlock(int block)
    {
        if (this._source is null || block < 1 || block > this.TotalBlocks) return;
        var selected = new SortedSet<int>(this._selectedBlocks);
        if (!selected.Remove(block))
        {
            if (selected.Count == MaxSelectedBlocks) { this._blocksError.Text = "At most 20 blocks"; return; }
            selected.Add(block);
        }
        SetBlocks([.. selected]);
    }

    private void SetBlocks(int[] blocks)
    {
        this._blocks.Text = Normalize(blocks);
        this._blocksError.Text = "";
        if (this._selectedBlocks.SequenceEqual(blocks)) return;
        this._selectedBlocks = blocks;
        _ = PrepareAsync(false);
    }

    private static string Normalize(IEnumerable<int> blocks)
    {
        var numbers = blocks.ToArray();
        var parts = new List<string>();
        for (var i = 0; i < numbers.Length; i++)
        {
            var end = i;
            while (end + 1 < numbers.Length && numbers[end + 1] == numbers[end] + 1) end++;
            if (end - i >= 2)
            {
                parts.Add($"{numbers[i]}-{numbers[end]}");
                i = end;
            }
            else parts.Add(numbers[i].ToString(CultureInfo.InvariantCulture));
        }
        return string.Join(", ", parts);
    }

    /// <summary>Separators between block-list tokens: commas and/or whitespace.</summary>
    [GeneratedRegex(@"[,\s]+")]
    private static partial Regex BlockSeparator();

    /// <summary>One block-list token: a number or an inclusive range joined by a hyphen or en dash.</summary>
    [GeneratedRegex(@"^([0-9]+)(?:[-–]([0-9]+))?$")]
    private static partial Regex BlockToken();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._toolTip.Dispose();
            this._operation?.Cancel();
            this._meanWaveform = null;
            this._source = null;
        }
        base.Dispose(disposing);
    }
}

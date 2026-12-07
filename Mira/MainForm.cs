using Mira.Controls;
using Mira.Core.Analysis;
using Mira.Core.Data;
using Mira.Core.IO;
using Mira.Formatting;
using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace Mira;

/// <summary>Coordinates file loading, FFT analysis, linked plots, and CSV export on the UI thread.</summary>
[DesignerCategory("Code")]
public sealed class MainForm : Form
{
    private const string Title = "Mira";
    private const string NavigationHint = "Spectrum wheel: select frequency   Ctrl+Wheel: zoom   Shift+drag: zoom to area   Right-drag: pan   Double-click: reset axes";
    private readonly PlotSettings _settings;
    private readonly Icon _applicationIcon = new(typeof(MainForm), "Assets.Mira.ico");
    private readonly Button _open = new() { Text = "Open file…", AutoSize = true };
    private readonly Button _timeDomain = new() { Text = "Time-domain analysis…", AutoSize = true, Enabled = false };
    private readonly Button _longTerm = new() { Text = "Long-term analysis…", AutoSize = true, Enabled = false };
    private readonly Button _export = new() { Text = "Export CSV ▾", AutoSize = true, Enabled = false, AccessibleName = "Export CSV", AccessibleRole = AccessibleRole.ButtonDropDown };
    private readonly ContextMenuStrip _exportMenu = new() { ShowImageMargin = false };
    private readonly Button _cancel = new() { Text = "Cancel", AutoSize = true, Enabled = false };
    private readonly ComboBox _window = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
    private readonly ComboBox _preprocess = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140, FormattingEnabled = true };
    private readonly ComboBox _phaseAxis = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 145 };
    private readonly LogarithmicNumericUpDown _block = new() { Minimum = 1, Maximum = int.MaxValue, Value = 1, Width = 82, ThousandsSeparator = true };
    private readonly NumericUpDown _frequency = new() { Minimum = 0, Maximum = 1e15m, DecimalPlaces = 4, Width = 150 };
    private readonly CheckBox _unwrap = new() { Text = "Unwrap phase", AutoSize = true };
    private readonly CheckBox _trajectory = new() { Text = "I/Q trajectory", AutoSize = true };
    private readonly CheckBox _excludeClipped = new() { Text = "Exclude possibly clipped", AutoSize = true };
    private readonly CheckBox _covarianceEllipse = new() { Text = "Covariance ellipse", AutoSize = true, AccessibleName = "Covariance ellipse" };
    private readonly Button _iqRangeButton = new() { Text = "Range: Auto ▾", AutoSize = true, AccessibleName = "I/Q range", AccessibleRole = AccessibleRole.ButtonDropDown };
    private readonly CheckBox _iqFixedRange = new() { Text = "Fixed range", AutoSize = true, AccessibleName = "Fixed I/Q range" };
    private readonly LogarithmicNumericUpDown _iqRange = new() { Minimum = 0.01m, Maximum = 999.99m, DecimalPlaces = 2, Value = 1m, Width = 82, AccessibleName = "I/Q half-range" };
    private readonly ComboBox _iqRangeUnit = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 55, AccessibleName = "I/Q half-range unit" };
    private readonly ToolStripDropDown _iqRangeMenu = new();
    private static readonly double[] IqRangeFactors = [1, 1e-3, 1e-6, 1e-9];
    private bool _updatingIqRange;
    private bool _iqRangeButtonClosing;
    private readonly IqStatisticsView _iqStatistics = new();
    private readonly CheckBox _rmsVisible = new() { Text = "Single-shot RMS", Checked = true, AutoSize = true };
    private readonly CheckBox _meanVisible = new() { Text = "Coherent amplitude", Checked = true, AutoSize = true };
    private readonly CheckBox _logAmplitude = new() { Text = "Log amplitude", AutoSize = true, Checked = true };
    private readonly CheckBox _logFrequency = new() { Text = "Log frequency", AutoSize = true, Checked = true };
    private readonly Label _file = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly Label _metadata = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    private readonly Label _summary = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, BackColor = Color.FromArgb(232, 241, 247), Padding = new Padding(12, 0, 8, 0) };
    private readonly Label _point = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Padding = new Padding(8, 0, 0, 0) };
    private readonly Label _notes = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = Color.FromArgb(96, 111, 125), Padding = new Padding(8, 0, 0, 0) };
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft, AutoToolTip = true };
    private readonly ToolStripProgressBar _progress = new() { Minimum = 0, Maximum = 100, Width = 150, Visible = false };
    private readonly ToolTip _tips = new() { AutoPopDelay = 25000 };
    private readonly PlotView _spectrum = new() { Title = "Amplitude spectrum", XLabel = "Frequency", XUnit = "Hz", YLabel = "One-sided amplitude", YUnit = "V", SelectX = true, NonnegativeY = true, AccessibleName = "Amplitude spectrum" };
    private readonly PlotView _phase = new() { Title = "Phase evolution", XLabel = "Acquisition index", YLabel = "Phase / °", AccessibleName = "Phase evolution" };
    private readonly PlotView _iq = new() { Title = "Complex plane", XLabel = "Real I", XUnit = "V", YLabel = "Imaginary Q", YUnit = "V", VerticalYLabel = true, EqualScale = true, AccessibleName = "Complex plane" };
    /// <summary>Throttles selection refreshes while the frequency changes; the cursor itself moves immediately.</summary>
    private readonly System.Windows.Forms.Timer _selectionTimer = new() { Interval = 35 };
    private CancellationTokenSource? _operation;
    private CancellationTokenSource? _selectionOperation;
    private CancellationTokenSource? _populationOperation;
    private LongTermAnalysisForm? _longTermWindow;
    private TimeDomainAnalysisForm? _timeDomainWindow;
    private SpectrumResult? _result;
    private (SpectrumResult Result, PlotSeries Rms, PlotSeries Coherent)? _spectrumCache;
    /// <summary>The published selection and its display data; the selection itself is not stored separately.</summary>
    private SelectionPlotData? _selectionPlotData;
    private FrequencySelection? Selection => this._selectionPlotData?.Selection;
    /// <summary>Whether the published selection was computed for the currently requested bin, block size, and unwrapping.</summary>
    /// <remarks>Published selections are discarded whenever the result changes, so they always belong to <see cref="_result"/>.</remarks>
    private bool IsSelectionCurrent => this.Selection is { } selection && selection.Bin == this._bin &&
        selection.BlockSize == (int)this._block.Value && selection.Unwrap == this._unwrap.Checked;
    private int _bin;
    private int _frequencyWheelDelta;
    private bool _suppressEvents;
    private bool _busy;
    private readonly string? _initialPath;

    /// <summary>Creates the analysis workspace and optionally loads a measurement when the form is shown.</summary>
    /// <param name="initialPath">Optional binary measurement path; null starts with an empty workspace.</param>
    public MainForm(string? initialPath = null) : this(initialPath, PlotSettings.Default) { }

    /// <summary>Creates an analysis workspace using the shared startup settings.</summary>
    /// <remarks>Null settings throw ArgumentNullException.</remarks>
    internal MainForm(string? initialPath, PlotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        // Settings and appearance
        this._settings = settings;
        this._spectrum.Style = settings.Style;
        this._phase.Style = settings.Style;
        this._iq.Style = settings.Style;
        this._rmsVisible.ForeColor = settings.SingleShotRms;
        this._meanVisible.ForeColor = settings.CoherentAmplitude;
        this._initialPath = initialPath;
        this.Text = Title;
        this.Icon = this._applicationIcon;
        this.ClientSize = new Size(1320, 940);
        this.MinimumSize = new Size(1080, 820);
        this.StartPosition = FormStartPosition.CenterScreen;
        this.AutoScaleMode = AutoScaleMode.Dpi;
        this.BackColor = Color.FromArgb(243, 246, 249);
        this.ForeColor = Color.FromArgb(37, 52, 68);
        this.Font = new Font("Segoe UI", 9f);
        this.AllowDrop = true;
        this.KeyPreview = true;

        // Layout
        BuildLayout();
        BuildIqRangeMenu();

        // Choices, accessible names and initial texts
        this._window.Items.AddRange([.. Enum.GetValues<WindowFunction>().Cast<object>()]);
        this._window.SelectedItem = WindowFunction.Hann;
        // Items are the enum values themselves; only their display text is mapped.
        this._preprocess.Items.AddRange([.. Enum.GetValues<Preprocessing>().Cast<object>()]);
        this._preprocess.Format += (_, e) => { if (e.ListItem is Preprocessing preprocessing) e.Value = PreprocessingText(preprocessing); };
        this._preprocess.SelectedItem = Preprocessing.RemoveMean;
        this._phaseAxis.Items.AddRange(["Acquisition index", "Elapsed time"]);
        this._phaseAxis.SelectedIndex = 0;
        this._phaseAxis.AccessibleName = "Phase horizontal axis";
        this._window.AccessibleName = "Window function";
        this._preprocess.AccessibleName = "Preprocess";
        this._block.AccessibleName = "Block size";
        this._frequency.AccessibleName = "Selected frequency Hz";
        this._file.Text = "Open a measurement file or drop it here.";
        this._metadata.Text = "Compare the components in individual acquisitions with those retained by complex averaging.";
        this._summary.Text = "Click a frequency in the spectrum to inspect its phase evolution and complex coefficients.";
        this._point.Text = "Hover over a point to inspect its acquisition range, amplitude, phase, and recording time.";
        this._notes.Text = "Acquisition order does not imply consecutive triggers. Recording times may differ from hardware trigger timestamps.";
        this._status.Text = $"Ready  |  {NavigationHint}";

        // Tooltips
        this._tips.SetToolTip(this._block, "Phase is calculated from included acquisitions within fixed original blocks. The final partial block uses its actual included count; empty blocks have no point.");
        this._tips.SetToolTip(this._excludeClipped, "Omit acquisitions containing ADC values 0 or 255 from analysis. Original data and block boundaries are retained. Possible clipping is not proof of saturation; compare both settings for selection bias.");
        this._tips.SetToolTip(this._unwrap, "Differences near 180° are ambiguous. Unwrapping restarts after a low-amplitude or empty block.");
        this._tips.SetToolTip(this._trajectory, $"Connect I/Q points in acquisition order (Ctrl+T). Hover an I/Q point to emphasize it and up to {this._settings.HoverNeighbors} preceding and following points (blocks when averaging). Move away to restore the full view.");
        this._tips.SetToolTip(this._notes, "All acquisitions use the same frequency, time origin, window, and preprocessing. Off-bin components are affected by leakage.\nMatching frequencies alone do not guarantee phase synchronization between files.");
        this._tips.SetToolTip(this._logAmplitude, $"The log plot omits amplitudes below max({SiUnits.Quantity(PlotView.LogFloorMinimum, "V")}, largest visible amplitude × {PlotView.LogFloorRatio.ToString("0e0", CultureInfo.InvariantCulture)}). Numeric readouts and analysis values are unchanged.");
        this._tips.SetToolTip(this._logFrequency, "Use a logarithmic frequency axis. The 0 Hz bin and its cursor are omitted from the plot; analysis and export values are unchanged.");
        this._tips.SetToolTip(this._phaseAxis, "Elapsed time is measured in seconds from the first acquisition's recording time. Blocks use the mean elapsed time of all their acquisitions. Blocks with missing or incompatible recording times are omitted from this view.");
        this._tips.SetToolTip(this._export, "Export selected-frequency details (Ctrl+S) or both frequency spectra (Ctrl+Shift+S), then select where to save the CSV file. The spectra CSV includes both RMS and coherent amplitudes, including DC, regardless of plot visibility or axis scales.");

        // Export menu
        this._exportMenu.Font = this.Font;
        this._exportMenu.Items.Add(new ToolStripMenuItem("Selected frequency details…", null,
            async (_, _) => await ExportAsync(exportSpectrum: false), Keys.Control | Keys.S));
        this._exportMenu.Items.Add(new ToolStripMenuItem("Frequency spectra (RMS + coherent)…", null,
            async (_, _) => await ExportAsync(exportSpectrum: true), Keys.Control | Keys.Shift | Keys.S));

        // Event wiring
        this._open.Click += async (_, _) => await OpenDialogAsync();
        this._longTerm.Click += (_, _) => OpenLongTermAnalysis();
        this._timeDomain.Click += (_, _) => OpenTimeDomainAnalysis();
        this._cancel.Click += (_, _) => CancelUserOperations();
        this._window.SelectedIndexChanged += async (_, _) => await ReanalyzeAsync();
        this._preprocess.SelectedIndexChanged += async (_, _) => await ReanalyzeAsync();
        this._excludeClipped.CheckedChanged += async (_, _) => await UpdatePopulationAsync();
        this._block.ValueChanged += (_, _) => OnBlockSizeChanged();
        this._unwrap.CheckedChanged += (_, _) => QueueSelection();
        this._trajectory.CheckedChanged += (_, _) => RenderSelection();
        this._covarianceEllipse.CheckedChanged += (_, _) =>
        {
            this._iq.ShowCovarianceEllipse = this._covarianceEllipse.Checked;
            this._iq.Invalidate();
        };
        this._phaseAxis.SelectedIndexChanged += (_, _) => RenderPhase();
        this._rmsVisible.CheckedChanged += (_, _) => RenderSpectrum(false);
        this._meanVisible.CheckedChanged += (_, _) => RenderSpectrum(false);
        this._logAmplitude.CheckedChanged += (_, _) => RenderSpectrum(true);
        this._logFrequency.CheckedChanged += (_, _) => RenderSpectrum(true);
        this._frequency.ValueChanged += (_, _) => { if (!this._suppressEvents && this._result is not null) SelectFrequency((double)this._frequency.Value); };
        this._frequency.MouseWheel += OnFrequencyMouseWheel;
        this._spectrum.XSelected += SelectFrequency;
        this._spectrum.XSelectionScrolled += ScrollFrequency;
        this._selectionTimer.Tick += async (_, _) => { this._selectionTimer.Stop(); await UpdateSelectionAsync(); };
        this._phase.DescribePoint = tag => Describe((PhasePoint)tag);
        // I/Q details use the persistent readout so tooltips do not cover the local trajectory.
        this._iq.HoverNeighborhood = tag => PlotNeighborhood(tag, phase: false);
        this._phase.HoverNeighborhood = tag => PlotNeighborhood(tag, phase: true);
        this._phase.PointClicked += ToggleTimeDomainBlock;
        this._iq.PointClicked += ToggleTimeDomainBlock;
        this._phase.PointInspected += InspectPoint;
        this._phase.PointInspected += tag => HighlightLinkedPoint(tag, phase: false);
        this._iq.PointInspected += InspectPoint;
        this._iq.PointInspected += tag => HighlightLinkedPoint(tag, phase: true);
        this._export.Click += (_, _) => ShowExportMenu();
        this._export.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; ShowExportMenu(); }
        };
        this._export.EnabledChanged += (_, _) => { if (!this._export.Enabled) this._exportMenu.Close(); };
        DragEnter += (_, e) => { if (!this._busy && e.Data?.GetDataPresent(DataFormats.FileDrop) == true) e.Effect = DragDropEffects.Copy; };
        DragDrop += async (_, e) => { if (!this._busy && e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) await LoadFileAsync(files[0]); };
        Shown += async (_, _) => { if (this._initialPath is not null) await LoadFileAsync(this._initialPath); };
        KeyDown += OnFormKeyDown;
    }

    /// <summary>Form-wide keys: Ctrl+O opens a file, Escape cancels running work, and Left/Right step the selected
    /// frequency while the spectrum has focus.</summary>
    private async void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.O && !this._busy) { e.SuppressKeyPress = true; await OpenDialogAsync(); }
        if (e.KeyCode == Keys.Escape) CancelUserOperations();
        if (this._spectrum.Focused && this._result is { } result && e.KeyCode is Keys.Left or Keys.Right)
        {
            e.SuppressKeyPress = true;
            StepSelectedBin(result, e.KeyCode == Keys.Right ? 1 : -1);
        }
    }

    /// <summary>Selects the adjacent FFT bin, staying within the spectrum.</summary>
    private void StepSelectedBin(SpectrumResult result, int direction)
    {
        var next = Math.Clamp(this._bin + direction, 0, result.Frequencies.Count - 1);
        SelectFrequency(result.Frequencies[next]);
    }

    /// <summary>Phase blocks follow the new size, and the time-domain window rebinds its block numbering.</summary>
    private void OnBlockSizeChanged()
    {
        QueueSelection();
        if (this._result is { } result)
            _ = this._timeDomainWindow?.BindAsync(result.Data, result.Settings.ExcludePossiblyClipped, (int)this._block.Value);
    }

    /// <inheritdoc/>
    /// <remarks>Handles trajectory and export shortcuts even while a child control has focus or the export menu is closed.</remarks>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.T))
        {
            if (this._trajectory.Enabled) this._trajectory.Checked = !this._trajectory.Checked;
            return true;
        }
        foreach (ToolStripItem item in this._exportMenu.Items)
        {
            if (item is not ToolStripMenuItem command || command.ShortcutKeys != keyData) continue;
            if (this._export.Enabled && !this._busy) command.PerformClick();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9, Padding = new Padding(12), BackColor = this.BackColor };
        foreach (var height in new[] { 34, 38, 34, 34 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        foreach (var height in new[] { 44, 40, 24, 24 }) root.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        var fileBar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        fileBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fileBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fileBar.Controls.Add(this._file, 0, 0);
        fileBar.Controls.Add(Flow(this._open, this._longTerm, this._timeDomain, this._export, this._cancel), 1, 0);
        root.Controls.Add(fileBar, 0, 0);
        root.Controls.Add(this._metadata, 0, 1);
        root.Controls.Add(Flow(Caption("Window"), this._window, Caption("Preprocess"), this._preprocess, this._excludeClipped, Caption("Block size"), this._block, this._unwrap, this._trajectory), 0, 2);
        var reset = new Button { Text = "Reset axes", AutoSize = true };
        reset.Click += (_, _) => { this._spectrum.ResetView(); this._phase.ResetView(); this._iq.ResetView(); };
        root.Controls.Add(Flow(this._rmsVisible, this._meanVisible, this._logAmplitude, this._logFrequency, Caption("Selected f / Hz"), this._frequency, reset, Caption("Phase x"), this._phaseAxis), 0, 3);
        var charts = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 2, Margin = Padding.Empty };
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
        charts.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        charts.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        charts.Controls.Add(this._spectrum, 0, 0);
        charts.SetColumnSpan(this._spectrum, 2);
        charts.Controls.Add(this._phase, 0, 1);
        charts.Controls.Add(this._iq, 1, 1);
        this._iq.SidePanel = this._iqStatistics;
        var iqHeader = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        this._iqRangeButton.Margin = new Padding(0, 0, 4, 0);
        this._covarianceEllipse.Margin = new Padding(0, 5, 0, 0);
        iqHeader.Controls.AddRange([this._iqRangeButton, this._covarianceEllipse]);
        this._iq.HeaderControl = iqHeader;
        this._iq.Controls.Add(this._iqStatistics);
        this._iq.Controls.Add(iqHeader);
        root.Controls.Add(charts, 0, 4);
        root.Controls.Add(this._summary, 0, 5);
        root.Controls.Add(this._point, 0, 6);
        root.Controls.Add(this._notes, 0, 7);
        var status = new StatusStrip { Dock = DockStyle.Fill, SizingGrip = false, BackColor = this.BackColor };
        status.Items.AddRange([this._status, this._progress]);
        root.Controls.Add(status, 0, 8);
        this.Controls.Add(root);
    }

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(6, 7, 2, 0) };

    /// <summary>Builds the persistent controls hosted by the range dropdown.</summary>
    private void BuildIqRangeMenu()
    {
        this._iqRangeUnit.Items.AddRange(["V", "mV", "µV", "nV"]);
        this._iqRangeUnit.SelectedIndex = 0;
        var row = Flow(this._iqFixedRange, Caption("±"), this._iqRange, this._iqRangeUnit);
        row.Dock = DockStyle.None;
        row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        row.Font = this.Font;
        this._iqRangeMenu.Items.Add(new ToolStripControlHost(row) { Margin = Padding.Empty, Padding = Padding.Empty });
        this._iqRangeMenu.Closing += OnIqRangeMenuClosing;
        this._iqRangeButton.Click += (_, _) => ToggleIqRangeMenu();
        this._iqRangeButton.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; ShowIqRangeMenu(); }
        };
        this._iqRange.ValueChanged += (_, _) => EditIqRange();
        this._iqRangeUnit.SelectedIndexChanged += (_, _) => EditIqRange();
        this._iqFixedRange.CheckedChanged += (_, _) =>
        {
            if (this._updatingIqRange) return;
            UpdateIqRangeButton();
            RenderSelection();
        };
        this._tips.SetToolTip(this._iqRangeButton, "Fix both complex-plane axes to ±R so different frequencies can be compared on the same scale. While not fixed, the dropdown shows the automatic range. Editing the value fixes the range.");
    }

    /// <summary>Keeps the editor open while its own controls are used, and remembers when a click on the range button
    /// is what closes it, so that the same click does not reopen it.</summary>
    private void OnIqRangeMenuClosing(object? sender, ToolStripDropDownClosingEventArgs e)
    {
        // Native combo lists are separate windows; selecting a unit must not dismiss the editor.
        if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked ||
            e.CloseReason == ToolStripDropDownCloseReason.AppClicked && this._iqRangeUnit.DroppedDown)
            e.Cancel = true;
        if (!e.Cancel && e.CloseReason == ToolStripDropDownCloseReason.AppClicked &&
            this._iqRangeButton.ClientRectangle.Contains(this._iqRangeButton.PointToClient(Cursor.Position)))
            this._iqRangeButtonClosing = true;
    }

    /// <summary>Opens or closes the editor, ignoring the click that already closed it.</summary>
    private void ToggleIqRangeMenu()
    {
        if (this._iqRangeButtonClosing) { this._iqRangeButtonClosing = false; return; }
        if (this._iqRangeMenu.Visible) this._iqRangeMenu.Close();
        else ShowIqRangeMenu();
    }

    /// <summary>Opens the editor aligned with the right edge of its button.</summary>
    private void ShowIqRangeMenu()
    {
        this._iqRangeMenu.Show(this._iqRangeButton, new Point(this._iqRangeButton.Width, this._iqRangeButton.Height), ToolStripDropDownDirection.BelowLeft);
        this._iqRange.Focus();
    }

    /// <summary>Applies edits immediately while suppressing recursive checkbox notifications.</summary>
    private void EditIqRange()
    {
        if (this._updatingIqRange) return;
        this._updatingIqRange = true;
        try { this._iqFixedRange.Checked = true; }
        finally { this._updatingIqRange = false; }
        UpdateIqRangeButton();
        RenderSelection();
    }

    /// <summary>Shows the current range mode even while the dropdown is closed.</summary>
    private void UpdateIqRangeButton()
    {
        this._iqRangeButton.Text = this._iqFixedRange.Checked
            ? $"Range: ±{this._iqRange.Value.ToString("0.00", CultureInfo.InvariantCulture)} {this._iqRangeUnit.SelectedItem} ▾"
            : "Range: Auto ▾";
        this._iq.PerformLayout();
    }

    /// <summary>Reflects automatic base-unit bounds without treating display updates as edits.</summary>
    private void UpdateAutomaticIqRange()
    {
        if (this._iqFixedRange.Checked || this._iq.AutomaticExtent is not { } extent) return;
        this._updatingIqRange = true;
        try
        {
            var index = Array.FindIndex(IqRangeFactors, factor => factor <= extent);
            if (index < 0) index = IqRangeFactors.Length - 1;
            this._iqRangeUnit.SelectedIndex = index;
            var value = Math.Clamp(Math.Ceiling(extent / IqRangeFactors[index] * 100) / 100,
                (double)this._iqRange.Minimum, (double)this._iqRange.Maximum);
            this._iqRange.Value = (decimal)value;
        }
        finally { this._updatingIqRange = false; }
        UpdateIqRangeButton();
    }
    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
        foreach (var control in controls) { control.Margin = new Padding(4, 4, 6, 2); flow.Controls.Add(control); }
        return flow;
    }

    /// <summary>Whether the phase plot uses elapsed recording time; the selector's second item is "Elapsed time".</summary>
    private bool UseElapsedPhaseAxis => this._phaseAxis.SelectedIndex == 1;

    private AnalysisSettings CurrentSettings => new((WindowFunction)this._window.SelectedItem!, (Preprocessing)this._preprocess.SelectedItem!, this._excludeClipped.Checked);

    /// <summary>Gets the shared user-facing baseline correction label.</summary>
    internal static string PreprocessingText(Preprocessing preprocessing) => preprocessing switch
    {
        Preprocessing.RemoveMean => "Remove mean",
        Preprocessing.LinearDetrend => "Linear detrend",
        Preprocessing.None => "None",
        _ => preprocessing.ToString()
    };

    private async Task OpenDialogAsync()
    {
        using var dialog = new OpenFileDialog { Filter = "Waveform files (*.bin)|*.bin|All files (*.*)|*.*", Title = "Mira — Open measurement" };
        if (dialog.ShowDialog(this) == DialogResult.OK) await LoadFileAsync(dialog.FileName);
    }

    /// <summary>Opens one owned modeless long-term window, or activates the existing instance.</summary>
    private void OpenLongTermAnalysis()
    {
        if (this._result is not { } result || this._busy) return;
        if (this._longTermWindow is not { IsDisposed: false } window)
        {
            window = new LongTermAnalysisForm(this._settings) { Icon = this.Icon };
            this._longTermWindow = window;
            var opened = window;
            window.FormClosed += (_, _) => { if (ReferenceEquals(this._longTermWindow, opened)) this._longTermWindow = null; };
            window.Show(this);
        }
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        _ = window.BindAsync(result.Data, result.Settings.ExcludePossiblyClipped);
        window.Activate();
    }

    /// <summary>Opens one owned modeless time-domain window, or activates the existing instance.</summary>
    private void OpenTimeDomainAnalysis()
    {
        if (this._result is not { } result || this._busy) return;
        if (this._timeDomainWindow is not { IsDisposed: false } window)
        {
            window = new TimeDomainAnalysisForm(this._settings, result.Settings.Preprocessing) { Icon = this.Icon };
            this._timeDomainWindow = window;
            var opened = window;
            window.FormClosed += (_, _) => { if (ReferenceEquals(this._timeDomainWindow, opened)) this._timeDomainWindow = null; };
            window.Show(this);
        }
        if (window.WindowState == FormWindowState.Minimized) window.WindowState = FormWindowState.Normal;
        _ = window.BindAsync(result.Data, result.Settings.ExcludePossiblyClipped, (int)this._block.Value);
        window.Activate();
    }

    /// <summary>Loads and analyzes a measurement in the background, then updates the workspace.</summary>
    /// <param name="path">Path to the binary measurement.</param>
    /// <returns>A task completing when loading and analysis finish; linked frequency selection is queued separately.</returns>
    /// <remarks>Call on the UI thread. Requests while busy are ignored. Cancellation and expected loading or
    /// analysis errors are presented by the UI and preserve the previous analysis.</remarks>
    public async Task LoadFileAsync(string path) => await ProcessAsync(path);
    private async Task ReanalyzeAsync()
    {
        if (!this._suppressEvents && this._result is not null && !this._busy) await ProcessAsync(null);
    }

    /// <summary>Runs one load or reanalysis operation and publishes a new result only after successful computation.</summary>
    /// <param name="path">Measurement to load, or null to reanalyze the cached waveforms with current settings.</param>
    /// <returns>A task covering the operation and UI busy-state cleanup.</returns>
    private async Task ProcessAsync(string? path)
    {
        if (this._busy) return;
        using var operation = new CancellationTokenSource();
        this._operation = operation;
        this._populationOperation?.Cancel();
        this._populationOperation = null;
        this._selectionOperation?.Cancel();
        this._selectionTimer.Stop();
        SetBusy(true);
        var settings = this.CurrentSettings;
        var oldFrequency = this._result?.Frequencies[this._bin] ?? 0;
        var progress = new Progress<int>(value => { if (!this.IsDisposed && this._operation == operation) this._progress.Value = Math.Clamp(value, 0, 100); });
        try
        {
            var data = this._result?.Data;
            if (path is not null)
            {
                this._status.Text = "Reading measurement file…";
                data = await Task.Run(() => WaveformLoader.Load(path, progress, SpectrumAnalyzer.ValidateInput, operation.Token), operation.Token);
            }
            if (data is null) return;
            this._status.Text = "Computing complex FFTs for all acquisitions…";
            this._progress.Value = 0;
            var result = await Task.Run(() => SpectrumAnalyzer.Analyze(data, settings, progress, operation.Token), operation.Token);
            operation.Token.ThrowIfCancellationRequested();
            if (this.IsDisposed) return;
            this._bin = InitialBin(result, isNewFile: path is not null, oldFrequency);
            ShowSource(data, result);
            PublishResult(result, $"Analysis ready  |  {NavigationHint}");
            this._tips.SetToolTip(this._notes, string.Join("\n", SourceWarnings.Describe(data)) + "\n" + this._notes.Text);
        }
        catch (OperationCanceledException) { if (!this.IsDisposed) this._status.Text = "Canceled. The previous analysis is retained."; RestoreSettings(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
        {
            if (!this.IsDisposed)
            {
                this._status.Text = "Loading or analysis failed.";
                MessageBox.Show(this, ex.Message, "Mira — Analysis error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            RestoreSettings();
        }
        finally
        {
            if (this._operation == operation) this._operation = null;
            if (!this.IsDisposed) { SetBusy(false); QueueSelection(); }
        }
    }

    /// <summary>Keeps the previous frequency on reanalysis; a new file starts at its strongest non-DC bin.</summary>
    private static int InitialBin(SpectrumResult result, bool isNewFile, double oldFrequency)
    {
        if (!isNewFile) return result.NearestBin(oldFrequency);
        return result.UsedCount == 0 ? 1 : Enumerable.Range(1, result.Frequencies.Count - 1).MaxBy(b => result.RmsAmplitudes[b]);
    }

    /// <summary>Shows the source path and sets the frequency and block-size limits for the new data.</summary>
    private void ShowSource(WaveformSet data, SpectrumResult result)
    {
        this.Text = $"{Title} - {Path.GetFileName(data.Source)}";
        this._file.Text = data.Source;
        this._tips.SetToolTip(this._file, data.Source);
        this._suppressEvents = true;
        this._frequency.Maximum = (decimal)Math.Min(1e15, result.Frequencies[^1]);
        this._frequency.Increment = Math.Max(0.0001m, (decimal)Math.Min(1e15, 1 / data.Duration));
        this._block.Maximum = data.Count;
        this._suppressEvents = false;
    }

    private void RestoreSettings()
    {
        if (this.IsDisposed || this._result is null) return;
        this._suppressEvents = true;
        this._window.SelectedItem = this._result.Settings.Window;
        this._preprocess.SelectedItem = this._result.Settings.Preprocessing;
        this._excludeClipped.Checked = this._result.Settings.ExcludePossiblyClipped;
        this._suppressEvents = false;
    }

    /// <summary>Reaggregates cached FFTs for the current exclusion setting; only the latest request may publish.</summary>
    /// <remarks>Cancels pending population and selection work. Frequency and block controls stay responsive and their
    /// latest values are used once the new population is published; loading or reanalysis cancels this update.
    /// Publication replaces the result, so spectrum caches, selections and spectrum axes are rebuilt as after an FFT.</remarks>
    private async Task UpdatePopulationAsync()
    {
        if (this._suppressEvents || this._busy || this._result is not { } source) return;
        using var operation = new CancellationTokenSource();
        this._populationOperation?.Cancel();
        this._populationOperation = operation;
        this._selectionOperation?.Cancel();
        this._selectionTimer.Stop();
        UpdateCommandStates();
        this._status.Text = "Updating included acquisitions from cached FFTs…";
        this._summary.Text = "Updating spectra, phase and complex coefficients…";
        var exclude = this._excludeClipped.Checked;
        try
        {
            var result = await Task.Run(() => source.WithClippedExclusion(exclude, operation.Token), operation.Token);
            if (this.IsDisposed || operation.IsCancellationRequested || this._populationOperation != operation || this._result != source) return;
            PublishResult(result, "Analysis population updated.");
        }
        catch (OperationCanceledException)
        {
            if (!this.IsDisposed && this._populationOperation == operation)
            {
                RestoreSettings();
                this._status.Text = "Canceled. The previous analysis is retained.";
            }
        }
        catch (OutOfMemoryException)
        {
            if (!this.IsDisposed && this._populationOperation == operation)
            {
                RestoreSettings();
                this._status.Text = "Insufficient memory to update the analysis population. The previous analysis is retained.";
            }
        }
        finally
        {
            if (this._populationOperation == operation)
            {
                this._populationOperation = null;
                if (!this.IsDisposed) { UpdateCommandStates(); QueueSelection(); }
            }
        }
    }

    /// <summary>Shows source counts separately from the current analysis population and its random-phase reference scale.</summary>
    private void RenderMetadata()
    {
        if (this._result is not { } result) return;
        var data = result.Data;
        var randomRms = result.UsedCount > 0 ? $"{1.0 / Math.Sqrt(result.UsedCount):P2}" : "—";
        this._metadata.Text = $"Acquisitions: Total {data.Count:N0} / {ClippingSummary.Format(data)} / Used {result.UsedCount:N0} (1/√N: {randomRms})    Samples {data.SampleCount:N0}    Δt = {SiUnits.Quantity(data.SampleInterval, "s")}    NΔt = {SiUnits.Quantity(data.Duration, "s")}    Δf = {SiUnits.Quantity(1 / data.Duration, "Hz")}\n" +
            $"Time axis [{SiUnits.Quantity(data.TimeOrigin, "s")}, {SiUnits.Quantity(data.LastSampleTime, "s")}]    Recorded {TimeText(data.FirstRecordedAt)} to {TimeText(data.LastRecordedAt)}";
        this._tips.SetToolTip(this._metadata, this._metadata.Text + "\n1/√N assumes independent random phases; it is not a noise floor or a precision guarantee.");
    }

    /// <summary>Replaces the published analysis and refreshes every view that depends on it.</summary>
    /// <param name="result">Completed analysis to publish; any previous selection belongs to the old result and is discarded.</param>
    /// <param name="readyStatus">Status text shown when the source has no loading warnings.</param>
    private void PublishResult(SpectrumResult result, string readyStatus)
    {
        this._result = result;
        this._selectionPlotData = null;
        RenderMetadata();
        _ = this._longTermWindow?.BindAsync(result.Data, result.Settings.ExcludePossiblyClipped);
        _ = this._timeDomainWindow?.BindAsync(result.Data, result.Settings.ExcludePossiblyClipped, (int)this._block.Value);
        RenderSpectrum(true);
        var data = result.Data;
        var warnings = SourceWarnings.Describe(data);
        this._status.Text = warnings.Count > 0 ? $"{ClippingSummary.Format(data)}  |  {string.Join("  ", warnings)}" : readyStatus;
        UpdateCommandStates();
    }

    private void SetBusy(bool busy)
    {
        this._busy = busy;
        UpdateCommandStates();
    }

    /// <summary>Derives every command's availability from the current operations and published data.</summary>
    /// <remarks>Call after any change to <see cref="_busy"/>, <see cref="_populationOperation"/>, the published
    /// result or selection, or the requested selection parameters.</remarks>
    private void UpdateCommandStates()
    {
        var busy = this._busy;
        var updatingPopulation = this._populationOperation is not null;
        foreach (var control in new Control[] { this._open, this._window, this._preprocess, this._excludeClipped, this._block, this._frequency, this._unwrap }) control.Enabled = !busy;
        this._export.Enabled = !busy && !updatingPopulation && this.IsSelectionCurrent;
        this._longTerm.Enabled = !busy && this._result is not null;
        this._timeDomain.Enabled = !busy && this._result is not null;
        this._cancel.Enabled = busy || updatingPopulation;
        this._progress.Visible = busy;
        this.UseWaitCursor = busy;
    }

    /// <summary>Cancels the user-cancelable load, reanalysis, or population update; selection refreshes are superseded separately.</summary>
    private void CancelUserOperations()
    {
        this._operation?.Cancel();
        this._populationOperation?.Cancel();
    }

    /// <summary>Updates spectrum visibility and axes, reusing point arrays until the analysis result changes.</summary>
    private void RenderSpectrum(bool reset)
    {
        if (this._result is not { } result) return;
        // Key by result identity: reanalysis and reopening the same path must replace both curves.
        if (this._spectrumCache is not { } cache || !ReferenceEquals(cache.Result, result))
        {
            var rms = new PlotPoint[result.Frequencies.Count];
            var coherent = new PlotPoint[result.Frequencies.Count];
            for (var i = 0; i < rms.Length; i++)
            {
                var frequency = result.Frequencies[i];
                rms[i] = new(frequency, result.RmsAmplitudes[i]);
                coherent[i] = new(frequency, result.CoherentAmplitudes[i]);
            }
            cache = (result, new("Single-shot RMS", this._settings.SingleShotRms, rms), new("Coherent amplitude", this._settings.CoherentAmplitude, coherent));
            this._spectrumCache = cache;
        }
        var series = new List<PlotSeries>(2);
        if (result.UsedCount > 0 && this._rmsVisible.Checked) series.Add(cache.Rms);
        if (result.UsedCount > 0 && this._meanVisible.Checked) series.Add(cache.Coherent);
        this._spectrum.EmptyText = result.UsedCount == 0 ? "No acquisitions used. Disable exclusion to include flagged data." : "Select a series to display.";
        this._spectrum.SetData(series, this._logAmplitude.Checked, resetView: reset, logarithmicX: this._logFrequency.Checked);
    }

    private void OnFrequencyMouseWheel(object? sender, MouseEventArgs e)
    {
        if (e is not HandledMouseEventArgs wheel || wheel.Handled) return;
        // Consume the event before NumericUpDown applies the system scroll-line multiplier.
        wheel.Handled = true;
        ScrollFrequency(e.Delta);
    }

    /// <summary>Applies the same wheel stepping from the frequency editor and spectrum, including partial notches.</summary>
    private void ScrollFrequency(int delta)
    {
        if (this._result is null || !this._frequency.Enabled || (ModifierKeys & (Keys.Shift | Keys.Alt)) != 0 || MouseButtons != MouseButtons.None) return;
        this._frequencyWheelDelta += delta;
        var steps = this._frequencyWheelDelta / SystemInformation.MouseWheelScrollDelta;
        this._frequencyWheelDelta %= SystemInformation.MouseWheelScrollDelta;
        // Retain partial notches and use the buttons' validation, increment, and bounds.
        for (var i = 0; i < Math.Abs(steps); i++)
        {
            if (steps > 0) this._frequency.UpButton();
            else this._frequency.DownButton();
        }
    }

    private void SelectFrequency(double frequency)
    {
        if (this._result is null || this._busy) return;
        var bin = this._result.NearestBin(frequency);
        if (this._bin == bin && this.Selection is not null)
        {
            this._suppressEvents = true;
            this._frequency.Value = Math.Clamp((decimal)Math.Min(1e15, this._result.Frequencies[bin]), this._frequency.Minimum, this._frequency.Maximum);
            this._suppressEvents = false;
            return;
        }
        this._bin = bin;
        QueueSelection();
    }

    // Fixed wording plus bounded frequency, period, and bin widths, with margin for wider numbers.
    private const int QueueSelectionTextCapacity = 128;

    /// <summary>Moves the cursor immediately and schedules a throttled refresh of the selected frequency's details.</summary>
    private void QueueSelection()
    {
        if (this._suppressEvents || this._busy || this._result is null) return;
        this._selectionOperation?.Cancel();
        var frequency = this._result.Frequencies[this._bin];
        this._spectrum.CursorX = frequency;
        this._spectrum.Invalidate();
        this._suppressEvents = true;
        this._frequency.Value = Math.Clamp((decimal)Math.Min(1e15, frequency), this._frequency.Minimum, this._frequency.Maximum);
        this._suppressEvents = false;
        var text = new StringBuilder(QueueSelectionTextCapacity);
        AppendFrequency(text, frequency);
        text.Append($"  [bin {this._bin}] — ");
        var pendingPopulation = this._populationOperation is not null;
        if (pendingPopulation) text.Append("Updating included acquisitions…");
        else text.Append("Updating phase and complex coefficients…");
        this._summary.Text = text.ToString();
        // Throttle instead of waiting for the mouse to stop; the cursor itself moves immediately.
        if (!pendingPopulation && !this._selectionTimer.Enabled) this._selectionTimer.Start();
        UpdateCommandStates();
    }

    /// <summary>Calculates block points from cached coefficients and discards canceled or superseded results.</summary>
    /// <returns>A task completing after selection calculation and any applicable UI update.</returns>
    private async Task UpdateSelectionAsync()
    {
        if (this._result is not { } result || this._busy || this._populationOperation is not null) return;
        using var operation = new CancellationTokenSource();
        this._selectionOperation?.Cancel();
        this._selectionOperation = operation;
        var bin = this._bin;
        var block = (int)this._block.Value;
        var unwrap = this._unwrap.Checked;
        var elapsed = this.UseElapsedPhaseAxis;
        try
        {
            var plotData = await Task.Run(() =>
            {
                var selected = result.Select(bin, block, unwrap, cancellationToken: operation.Token);
                var prepared = new SelectionPlotData(selected, operation.Token);
                prepared.PhasePoints(elapsed, operation.Token);
                return prepared;
            }, operation.Token);
            // Check again on the UI thread: even a completed worker may have been superseded while awaiting publication.
            if (this.IsDisposed || operation.IsCancellationRequested || result != this._result) return;
            var selection = plotData.Selection;
            this._selectionPlotData = plotData;
            this._suppressEvents = true;
            this._frequency.Value = Math.Clamp((decimal)Math.Min(1e15, selection.Frequency), this._frequency.Minimum, this._frequency.Maximum);
            this._suppressEvents = false;
            this._spectrum.CursorX = selection.Frequency;
            this._spectrum.Invalidate();
            RenderSelection();
        }
        catch (OperationCanceledException) { }
        finally
        {
            if (this._selectionOperation == operation)
            {
                this._selectionOperation = null;
                if (!this.IsDisposed) UpdateCommandStates();
            }
        }
    }

    // Fixed wording for both summaries plus bounded quantity and count widths, with margin for wider numbers.
    private const int SelectionSummaryTextCapacity = 320;

    private void RenderSelection()
    {
        if (this._selectionPlotData is not { } plotData) return;
        var selection = plotData.Selection;
        RenderPhase();
        this._iq.Vector = selection.IsDefined ? (selection.Mean.Real, selection.Mean.Imaginary) : null;
        this._iq.CovarianceEllipse = plotData.CovarianceEllipse;
        this._iqStatistics.SetData(plotData.Covariance);
        this._iq.EmptyText = "No included blocks.";
        this._iq.FixedExtent = this._iqFixedRange.Checked ? (double)this._iqRange.Value * IqRangeFactors[this._iqRangeUnit.SelectedIndex] : null;
        var outside = this._iq.FixedExtent is { } range
            ? selection.Points.Count(point => Math.Abs(point.Coefficient.Real) > range || Math.Abs(point.Coefficient.Imaginary) > range) : 0;
        this._iq.Annotation = outside == 0 ? null : outside == 1 ? "1 point outside range" : $"{outside:N0} points outside range";
        this._iq.SetData([new PlotSeries("Order: first → last   Arrow: overall mean", this._settings.SingleShotRms, plotData.IqPoints, this._trajectory.Checked, true, true)
        {
            CanConnect = selection.TotalBlocks > selection.Points.Count ? SelectionPlotData.CanConnect : null
        }]);
        UpdateAutomaticIqRange();
        var text = new StringBuilder(SelectionSummaryTextCapacity);
        AppendFrequency(text, selection.Frequency);
        text.Append($"  [bin {selection.Bin}]");
        if (!selection.IsDefined)
        {
            text.Append($"     RMS = —     Coherent = —     Residual = —     Mean phase = —\nNo acquisitions used; {selection.TotalBlocks:N0} empty blocks.");
            this._summary.Text = text.ToString();
            this._point.Text = "No included acquisitions to inspect.";
            return;
        }
        text.Append($"     RMS = {SiUnits.Quantity(selection.RmsAmplitude, "V")}");
        text.Append($"     Coherent = {SiUnits.Quantity(selection.Mean.Magnitude, "V")}");
        text.Append("     Residual = ");
        if (selection.Residual.HasValue) text.Append($"{selection.Residual:P2}");
        else text.Append("undefined");
        text.Append("     Mean phase = ");
        if (selection.Mean.Magnitude > selection.ReliabilityThreshold) text.Append($"{selection.Mean.Phase * 180 / Math.PI:F2}°");
        else text.Append("undefined (low amplitude)");
        text.Append($"\nBlock size {selection.BlockSize:N0}  /  {selection.Points.Count:N0} blocks");
        text.Append($"   Low amplitude: {plotData.WeakCount:N0} (≤ {SiUnits.Quantity(selection.ReliabilityThreshold, "V", 3)})");
        text.Append($"   Displayed {plotData.IqPoints.Count:N0} / analyzed {selection.Points.Count:N0} points");
        if (selection.TotalBlocks > selection.Points.Count) text.Append($"   Empty blocks: {selection.TotalBlocks - selection.Points.Count:N0}");
        this._summary.Text = text.ToString();
        this._point.Text = "Hover over a point to inspect its acquisition range, amplitude, phase, and recording time.";
    }

    /// <summary>Returns up to the configured number of original blocks on either side of the inspected block, including undisplayed neighbors.</summary>
    /// <remarks>Phase elapsed-time mode omits missing times within that original range, without substituting more distant blocks.</remarks>
    private IReadOnlyList<PlotPoint> PlotNeighborhood(object tag, bool phase)
    {
        if (this.Selection is not { Points.Count: > 0 } selection || tag is not PhasePoint point) return [];
        var index = SelectionPlotData.FindPointIndex(selection.Points, point);
        if (index < 0) return [];
        var blockIndex = SelectionPlotData.BlockIndex(selection.Points, index);
        var first = Math.Max(0, index - this._settings.HoverNeighbors);
        var end = (int)Math.Min(selection.Points.Count, (long)index + this._settings.HoverNeighbors + 1);
        var elapsed = phase && this.UseElapsedPhaseAxis;
        return [.. Enumerable.Range(first, end - first)
            .Where(i => Math.Abs((long)SelectionPlotData.BlockIndex(selection.Points, i) - blockIndex) <= this._settings.HoverNeighbors && (!elapsed || selection.Points[i].ElapsedSeconds.HasValue))
            .Select(i => phase ? SelectionPlotData.PhasePlotPoint(selection.Points, i, elapsed) : SelectionPlotData.IqPoint(selection.Points, i))];
    }

    private void RenderPhase()
    {
        // Axis changes also clear I/Q inspection when the previous phase axis could not display its timestamp.
        this._iq.HighlightPoint(null);
        var elapsed = this.UseElapsedPhaseAxis;
        this._phase.XLabel = elapsed ? "Elapsed time" : "Acquisition index";
        this._phase.XUnit = elapsed ? "s" : "";
        if (this._selectionPlotData is not { } plotData) { this._phase.Invalidate(); return; }
        var selection = plotData.Selection;
        var omitted = elapsed ? selection.Points.Count - plotData.TimedCount : 0;
        this._phase.Title = omitted > 0 ? $"Phase evolution — {omitted:N0} blocks without time" : "Phase evolution";
        this._phase.EmptyText = selection.Points.Count == 0 ? "No nonempty blocks in the current analysis population." : elapsed ? "No comparable recording times for elapsed-time display." : "Open a file to display data.";
        var reliable = elapsed ? plotData.HasReliableTimedPoint : plotData.WeakCount < selection.Points.Count;
        this._phase.SetData([new PlotSeries("Order: first → last   ×: undefined phase (at 0°)", this._settings.SingleShotRms, plotData.PhasePoints(elapsed), false, true, true)
        {
            CanConnect = selection.TotalBlocks > selection.Points.Count ? SelectionPlotData.CanConnect : null
        }],
            fixedY: selection.Unwrap && reliable ? null : (-180, 180));
    }

    /// <summary>Links inspection to the same original block in the other plot without generating a new inspection event.</summary>
    private void HighlightLinkedPoint(object? tag, bool phase)
    {
        var points = this.Selection?.Points;
        var target = phase ? this._phase : this._iq;
        var elapsed = phase && this.UseElapsedPhaseAxis;
        if (tag is not PhasePoint point || points is not { Count: > 0 } || elapsed && !point.ElapsedSeconds.HasValue)
        {
            target.HighlightPoint(null);
            return;
        }
        var index = SelectionPlotData.FindPointIndex(points, point);
        if (index < 0) { target.HighlightPoint(null); return; }
        target.HighlightPoint(phase ? SelectionPlotData.PhasePlotPoint(points, index, elapsed) : SelectionPlotData.IqPoint(points, index));
    }

    private void ToggleTimeDomainBlock(object tag, Keys modifiers)
    {
        if (modifiers == Keys.Control && this._timeDomainWindow is { } window && this.IsSelectionCurrent && tag is PhasePoint point)
            window.ToggleBlock(point.BlockIndex + 1);
    }

    private void InspectPoint(object? tag)
    {
        if (tag is PhasePoint point) this._point.Text = Describe(point);
    }

    private static void AppendFrequency(StringBuilder text, double frequency)
    {
        text.Append($"f = {SiUnits.Quantity(frequency, "Hz", 9)} (");
        // DC has no fundamental period; do not divide by zero or format infinity as a duration.
        if (frequency == 0) text.Append("DC; T = N/A");
        else text.Append($"T = {SiUnits.Quantity(1.0 / frequency, "s", 9)}");
        text.Append(')');
    }

    private static string TimeText(DateTime? time) => time?.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.CurrentCulture) ?? "None";

    // Fixed wording plus bounded acquisition, quantity, phase, and timestamp widths, with margin for wider numbers.
    private const int PointDescriptionTextCapacity = 256;

    private string Describe(PhasePoint p)
    {
        var text = new StringBuilder(PointDescriptionTextCapacity);
        if (this.Selection?.BlockSize > 1) text.Append($"Block {p.BlockIndex + 1:N0}: ");
        text.Append($"Acquisitions {p.FirstAcquisition:N0}–{p.LastAcquisition:N0}");
        if (p.UsedAcquisitions < p.AcquisitionCount) text.Append($" (Used {p.UsedAcquisitions:N0})");
        text.Append($"   |C| = {SiUnits.Quantity(p.Amplitude, "V", 7)}");
        text.Append("   Phase = ");
        if (p.PhaseDegrees.HasValue) text.Append($"{p.PhaseDegrees:F3}°");
        else text.Append("undefined (low amplitude)");
        text.Append($"   I = {SiUnits.Quantity(p.Coefficient.Real, "V")}");
        text.Append($"   Q = {SiUnits.Quantity(p.Coefficient.Imaginary, "V")}");
        text.Append("\nElapsed = ");
        if (p.ElapsedSeconds.HasValue) text.Append($"{SiUnits.Quantity(p.ElapsedSeconds.Value, "s", 9)}");
        else text.Append("unavailable");
        text.Append("   Recorded ");
        if (p.FirstRecordedAt.HasValue) text.Append($"{p.FirstRecordedAt:yyyy-MM-dd HH:mm:ss.fff}");
        else text.Append("None");
        text.Append(" to ");
        if (p.LastRecordedAt.HasValue) text.Append($"{p.LastRecordedAt:yyyy-MM-dd HH:mm:ss.fff}");
        else text.Append("None");
        return text.ToString();
    }

    private void ShowExportMenu()
    {
        if (!this._export.Enabled) return;
        this._exportMenu.Show(this._export, new Point(this._export.Width, this._export.Height), ToolStripDropDownDirection.BelowLeft);
        this._exportMenu.Items[0].Select();
    }

    private async Task ExportAsync(bool exportSpectrum)
    {
        if (!this._export.Enabled || this._busy || this.Selection is not { } selection || this._result is not { } result) return;
        using var dialog = CreateCsvSaveDialog(result.Data.Source, exportSpectrum, selection.Frequency);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            await SaveCsvAsync(dialog.FileName, exportSpectrum);
            if (!this.IsDisposed) this._status.Text = $"CSV saved: {dialog.FileName}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { if (!this.IsDisposed) MessageBox.Show(this, ex.Message, "Mira — Export error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
    }

    /// <summary>Creates a destination dialog for the export type already selected in the export menu.</summary>
    /// <param name="source">Measurement source path used to suggest the CSV name.</param>
    /// <param name="exportSpectra">True for both complete spectra; false for selected-frequency block details.</param>
    /// <param name="frequency">Selected frequency in hertz, used only in the details filename.</param>
    /// <returns>A new dialog that the caller must dispose.</returns>
    internal static SaveFileDialog CreateCsvSaveDialog(string source, bool exportSpectra, double frequency) => new()
    {
        Title = exportSpectra ? "Mira — Export frequency spectra" : "Mira — Export selected frequency details",
        Filter = "CSV files (*.csv)|*.csv",
        FilterIndex = 1,
        DefaultExt = "csv",
        AddExtension = true,
        OverwritePrompt = true,
        FileName = exportSpectra
            ? $"{Path.GetFileNameWithoutExtension(source)}_spectra.csv"
            : $"{Path.GetFileNameWithoutExtension(source)}_{frequency.ToString("G9", CultureInfo.InvariantCulture)}Hz.csv"
    };

    /// <summary>Captures the current analysis and selection, then writes the chosen CSV in the background.</summary>
    /// <param name="path">Destination to create or overwrite; must differ from the measurement's absolute source path.</param>
    /// <param name="exportSpectrum">True for both complete spectra including DC; false for all selected-frequency blocks.</param>
    /// <returns>A task completing when the UTF-8 CSV with a byte-order mark has been written and closed.</returns>
    /// <remarks>Call on the UI thread. Later selection or display changes do not affect the captured export.</remarks>
    /// <exception cref="InvalidOperationException">No completed analysis and selection are available.</exception>
    /// <exception cref="IOException">The destination matches the source path or writing fails.</exception>
    internal Task SaveCsvAsync(string path, bool exportSpectrum)
    {
        if (this._result is not { } result || this.Selection is not { } selection)
            throw new InvalidOperationException("Load a measurement before exporting CSV.");
        if (string.Equals(Path.GetFullPath(path), result.Data.Source, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The source measurement file cannot be overwritten.");

        // Capture one analysis/selection before writing; UI changes cannot alter an export in progress.
        return Task.Run(() =>
        {
            // UTF-8 with a byte-order mark so spreadsheet applications detect the encoding.
            using var writer = new StreamWriter(path, false, new UTF8Encoding(true));
            if (exportSpectrum) CsvExporter.WriteSpectrum(writer, result);
            else CsvExporter.WriteSelectedFrequency(writer, selection);
        });
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CancelUserOperations();
            this._selectionOperation?.Cancel();
            this._timeDomainWindow?.Dispose();
            this._timeDomainWindow = null;
            this._longTermWindow?.Dispose();
            this._longTermWindow = null;
            this._selectionTimer.Dispose();
            this._tips.Dispose();
            this._exportMenu.Dispose();
            this._iqRangeMenu.Dispose();
        }
        base.Dispose(disposing);
        if (disposing) this._applicationIcon.Dispose();
    }
}

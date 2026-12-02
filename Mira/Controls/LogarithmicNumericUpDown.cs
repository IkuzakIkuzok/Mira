using System.ComponentModel;

namespace Mira.Controls;

/// <summary>
/// Steps through numeric values using a decimal grid whose spacing grows with their magnitude.
/// </summary>
/// <remarks>With integer precision and zero bias, the sequence is 1, 2, ..., 9, 10, 20, ..., 90, 100.
/// Direct input remains available; the next button action moves to the next grid value in that direction.</remarks>
[DesignerCategory("Code")]
internal partial class LogarithmicNumericUpDown : NumericUpDown
{
    protected Func<decimal, string>? _formatter;
    private int _incrementOrderBias;
    private int _wheelDelta;

    /// <summary>
    /// Gets or sets the power-of-ten offset of the step size; negative values give finer steps.
    /// </summary>
    /// <remarks>Steps never fall below the displayed decimal precision or exceed the supported decimal range.</remarks>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int IncrementOrderBias
    {
        get => this._incrementOrderBias;
        set
        {
            this._incrementOrderBias = value;
            this.Increment = CalcIncrement(this.Value);
        }
    }

    /// <summary>
    /// Gets or sets the formatter for the text displayed in the spin box.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<decimal, string>? Formatter
    {
        get => this._formatter;
        set
        {
            this._formatter = value;
            UpdateEditText();
        }
    }

    protected decimal Decrement => CalcDecrement();

    /// <inheritdoc/>
    public override void UpButton() => Step(increasing: true);

    /// <inheritdoc/>
    public override void DownButton() => Step(increasing: false);

    /// <summary>Commits pending input and moves to the next decimal grid value, clamping safely at either bound.</summary>
    private void Step(bool increasing)
    {
        if (this.UserEdit) ValidateEditText();
        var value = this.Value;
        var step = increasing ? DirectionalIncrement(value, increasing: true) : this.Decrement;
        var remainder = value % step;
        var distance = increasing ? remainder < 0 ? -remainder : step - remainder
            : remainder > 0 ? remainder : step + remainder;
        decimal next;
        try { next = increasing ? checked(value + distance) : checked(value - distance); }
        catch (OverflowException) { next = increasing ? this.Maximum : this.Minimum; }
        this.Value = Math.Clamp(next, this.Minimum, this.Maximum);
    }

    /// <inheritdoc/>
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs { Handled: true }) return;
        var wheel = e as HandledMouseEventArgs ?? new HandledMouseEventArgs(e.Button, e.Clicks, e.X, e.Y, e.Delta);
        wheel.Handled = true;
        // Raise the normal event without allowing UpDownBase to apply the system scroll-line multiplier.
        base.OnMouseWheel(wheel);
        if (!this.Enabled || (ModifierKeys & (Keys.Shift | Keys.Alt)) != 0 || MouseButtons != MouseButtons.None)
        {
            this._wheelDelta = 0;
            return;
        }

        var delta = (long)this._wheelDelta + e.Delta;
        var steps = delta / SystemInformation.MouseWheelScrollDelta;
        this._wheelDelta = (int)(delta % SystemInformation.MouseWheelScrollDelta);
        for (var i = 0L; i < Math.Abs(steps); i++)
        {
            var before = this.Value;
            if (steps > 0) UpButton(); else DownButton();
            if (this.Value == before) break;
        }
    }

    /// <inheritdoc/>
    protected override void OnValueChanged(EventArgs e)
    {
        this.Increment = CalcIncrement(this.Value);
        base.OnValueChanged(e);
    }

    /// <summary>Calculates a positive decimal step without converting the value to floating point.</summary>
    /// <param name="value">Current value; zero uses the smallest displayed unit before applying the bias.</param>
    /// <returns>A positive power of ten, limited by display precision and the decimal range.</returns>
    protected virtual decimal CalcIncrement(decimal value)
    {
        var minimumOrder = -Math.Min(28, this.DecimalPlaces);
        var order = value == 0 ? minimumOrder : MagnitudeOrder(value);
        return PowerOfTen((int)Math.Clamp((long)order + this.IncrementOrderBias, minimumOrder, 28));
    }

    /// <summary>Gets the downward step, using the finer decade when moving toward zero at an exact power of ten.</summary>
    protected virtual decimal CalcDecrement() => DirectionalIncrement(this.Value, increasing: false);

    private decimal DirectionalIncrement(decimal value, bool increasing)
    {
        var step = CalcIncrement(value);
        if (value != 0 && increasing == (value < 0) && Math.Abs(value) == PowerOfTen(MagnitudeOrder(value)))
            step = Math.Max(PowerOfTen(-Math.Min(28, this.DecimalPlaces)), step / 10);
        return step;
    }

    private static int MagnitudeOrder(decimal value)
    {
        var magnitude = Math.Abs(value);
        var order = 0;
        while (magnitude >= 10) { magnitude /= 10; order++; }
        while (magnitude is > 0 and < 1) { magnitude *= 10; order--; }
        return order;
    }

    private static decimal PowerOfTen(int order)
    {
        var power = 1m;
        for (var i = 0; i < order; i++) power *= 10;
        for (var i = 0; i > order; i--) power /= 10;
        return power;
    }

    /// <inheritdoc/>
    protected override void UpdateEditText()
    {
        if (this.Formatter is null) { base.UpdateEditText(); return; }
        if (this.UserEdit) ParseEditText();
        this.ChangingText = true;
        this.Text = this.Formatter(this.Value);
    }
}

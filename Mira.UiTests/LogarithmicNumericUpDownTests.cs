using Mira.Controls;
using Mira.Core.Analysis;
using System.Globalization;
using System.Reflection;

namespace Mira.UiTests;

internal static class LogarithmicNumericUpDownTests
{
    public static void Run()
    {
        var failures = new List<string>();
        void Check(string name, Action action)
        {
            try { action(); }
            catch (Exception error) { failures.Add($"{name}: {error.Message}"); }
        }

        Check("Decade boundaries and arbitrary values", () =>
        {
            using var input = new Probe { Maximum = 1001, Value = 1001 };
            input.DownButton(); Equal(input.Value, 1000);
            input.DownButton(); Equal(input.Value, 900);
            input.UpButton(); Equal(input.Value, 1000);
            input.UpButton(); Equal(input.Value, 1001);
            input.Value = 95;
            input.UpButton(); Equal(input.Value, 100);
            input.DownButton(); Equal(input.Value, 90);
            input.Value = 17;
            input.UpButton(); Equal(input.Value, 20);
            input.DownButton(); Equal(input.Value, 10);
            input.DownButton(); Equal(input.Value, 9);
            input.Value = 1;
            for (var i = 0; i < 27; i++) input.UpButton();
            Equal(input.Value, 1000);
            for (var i = 0; i < 27; i++) input.DownButton();
            Equal(input.Value, 1);
        });
        Check("Wheel notches, partial input and handled events", () =>
        {
            using var input = new Probe { Maximum = 10000, Value = 8 };
            input.Wheel(0); Equal(input.Value, 8);
            input.Wheel(60); Equal(input.Value, 8);
            input.Wheel(60); Equal(input.Value, 9);
            input.Wheel(240); Equal(input.Value, 20);
            input.Wheel(-240); Equal(input.Value, 9);
            input.Wheel(60); input.Wheel(-60); Equal(input.Value, 9);
            input.Wheel(120, handled: true); Equal(input.Value, 9);
            input.Enabled = false;
            input.Wheel(120); Equal(input.Value, 9);
        });
        Check("Zero, signed values and decimal overflow", () =>
        {
            using var input = new Probe { Minimum = decimal.MinValue, Maximum = decimal.MaxValue, Value = 0 };
            input.UpButton(); Equal(input.Value, 1);
            input.DownButton(); Equal(input.Value, 0);
            input.DownButton(); Equal(input.Value, -1);
            input.Value = -10;
            input.UpButton(); Equal(input.Value, -9);
            input.DownButton(); Equal(input.Value, -10);
            input.Value = decimal.MaxValue;
            input.UpButton(); Equal(input.Value, decimal.MaxValue);
            input.Value = decimal.MinValue;
            input.DownButton(); Equal(input.Value, decimal.MinValue);
            input.Value = 9999999999999999999999999999m;
            input.UpButton(); Equal(input.Value, 10000000000000000000000000000m);
        });
        Check("Bias updates and displayed precision", () =>
        {
            using var input = new Probe { Maximum = 10000, Value = 100 };
            input.IncrementOrderBias = -1;
            Equal(input.Increment, 10);
            input.DownButton(); Equal(input.Value, 99);
            input.UpButton(); Equal(input.Value, 100);
            input.Value = 10;
            input.DownButton(); Equal(input.Value, 9);
            input.IncrementOrderBias = int.MinValue;
            input.UpButton(); Equal(input.Value, 10);
            input.IncrementOrderBias = int.MaxValue;
            input.UpButton(); Equal(input.Value, 10000);
            input.Minimum = 0;
            input.DecimalPlaces = 2;
            input.IncrementOrderBias = 0;
            input.Value = 0;
            input.UpButton(); Equal(input.Value, 0.01m);
            input.Value = 1;
            input.DownButton(); Equal(input.Value, 0.9m);
        });
        Check("Pending edits and formatted text", () =>
        {
            using var input = new Probe { Maximum = 10000, ThousandsSeparator = true };
            input.Text = "95";
            input.UpButton(); Equal(input.Value, 100);
            input.Text = "1,001";
            input.DownButton(); Equal(input.Value, 1000);
            input.Text = "invalid";
            input.DownButton(); Equal(input.Value, 900);
            input.Formatter = value => value.ToString("N0", CultureInfo.InvariantCulture);
            Assert(!input.HasPendingEdit, "Formatter output must not count as an uncommitted user edit.");
            input.Text = "1,001";
            input.DownButton(); Equal(input.Value, 1000);
            Assert(!input.HasPendingEdit, "Formatted button updates must remain committed.");
        });

        if (failures.Count > 0) throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine("PASS logarithmic input: decade boundaries, off-grid values, wheel deltas, zero, signed/decimal limits, bias, precision and pending edits.");
    }

    public static async Task CheckFormAsync(MainForm form)
    {
        var input = Field<LogarithmicNumericUpDown>(form, "_block");
        var original = input.Value;
        var result = Field<SpectrumResult>(form, "_result");
        try
        {
            input.Value = 95;
            input.UpButton(); Equal(input.Value, 100);
            await WaitForBlock(100);
            input.DownButton(); Equal(input.Value, 90);
            await WaitForBlock(90);
            Assert(ReferenceEquals(result, Field<SpectrumResult>(form, "_result")), "Block stepping must reuse the FFT cache.");
        }
        finally
        {
            input.Value = original;
            await WaitForBlock((int)original);
        }
        Console.WriteLine("PASS logarithmic block input: button changes update block selection and retain the FFT cache.");

        async Task WaitForBlock(int size)
        {
            var deadline = DateTime.UtcNow.AddSeconds(15);
            while (Field<SelectionPlotData?>(form, "_selectionPlotData")?.Selection is not { } selection ||
                selection.Points[0].LastAcquisition != size || !Field<Button>(form, "_export").Enabled)
            {
                if (DateTime.UtcNow > deadline) throw new TimeoutException("Block selection was not updated.");
                await Task.Delay(25);
            }
        }
    }

    private sealed class Probe : LogarithmicNumericUpDown
    {
        public Probe() { this.Minimum = 1; this.Value = 1; }
        public bool HasPendingEdit => this.UserEdit;
        public void Wheel(int delta, bool handled = false)
        {
            var args = new HandledMouseEventArgs(MouseButtons.None, 0, 0, 0, delta) { Handled = handled };
            OnMouseWheel(args);
            Assert(args.Handled, "Wheel input must be consumed without a second default change.");
        }
    }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;
    private static void Equal(decimal actual, decimal expected) => Assert(actual == expected, $"Expected {expected}, got {actual}.");
    private static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
}

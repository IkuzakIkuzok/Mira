using Mira.Formatting;
using System.Globalization;
using System.Text;

namespace Mira.UiTests;

[Trait("Category", "UI")]
public sealed class SiQuantityTests
{
    [Fact]
    public void FormattingMatchesSiUnitsAcrossValuesPrecisionsUnitsAndCultures()
    {
        double[] values = [0, -0.0, 1e-31, -1e-31, 1e-30, 999.9999e-3, 999.9995, -1234.5, 1e33,
            double.NaN, double.PositiveInfinity, double.NegativeInfinity];
        var original = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { "en-US", "fr-FR" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                foreach (var value in values)
                    foreach (var digits in new[] { 1, 3, 6, 9, 17 })
                        foreach (var unit in new[] { "V", "Hz", "s" })
                        {
                            var expected = SiUnits.Format(value, unit, digits);
                            var quantity = SiUnits.Quantity(value, unit, digits);
                            Assert.Equal(expected, quantity.ToString());
                            Assert.Equal(expected, quantity.ToString("F2", CultureInfo.CurrentCulture));
                            Assert.Equal(expected, $"{quantity}");
                            Assert.Equal(expected, new StringBuilder().Append($"{quantity}").ToString());
                        }
            }
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(-1.2345678901234567e40, 17)]
    public void TryFormatRequiresEnoughSpaceForTheCompleteText(double value, int digits)
    {
        var expected = SiUnits.Format(value, "V", digits);
        var quantity = SiUnits.Quantity(value, "V", digits);
        for (var length = 0; length <= expected.Length + 1; length++)
        {
            var destination = new char[length];
            var success = quantity.TryFormat(destination, out var written, "F2", CultureInfo.GetCultureInfo("fr-FR"));
            Assert.Equal(length >= expected.Length, success);
            Assert.Equal(success ? expected.Length : 0, written);
            if (success) Assert.Equal(expected, new string(destination, 0, written));
        }
    }
}

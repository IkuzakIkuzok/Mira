namespace Mira.Core.Data;

/// <summary>Raw ADC endpoints present in an acquisition; possible clipping, not proof of saturation.</summary>
[Flags]
public enum ClippingFlags
{
    /// <summary>No samples equal either ADC endpoint.</summary>
    None = 0,
    /// <summary>At least one original unsigned ADC sample equals 0.</summary>
    Lower = 1,
    /// <summary>At least one original unsigned ADC sample equals 255; combine with Lower when both occur.</summary>
    Upper = 2
}

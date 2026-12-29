using System;
using System.Globalization;

namespace Ms2.Formats.Options;

/// <summary>
/// What the start values of a phone go by beside its screen (<see cref="PhonePreset"/>): its memory in bytes (0: not known) and
/// the graphics chip's name as the driver gives it (null or empty: not known).
/// </summary>
public readonly record struct PhoneDevice(long Memory, string Chip)
{
    /// <summary>4 GB or less. A phone sold with 4 GB tells less than that, one with 6 GB more.</summary>
    public bool LittleMemory => Memory > 0 && Memory <= 4L << 30;

    /// <summary>
    /// The Mali chips up to the G5x class by number: the small ones (G31 to G57), and the first two large ones (2016 and 2017),
    /// which are older than the G57. A name with three digits (G310, G610) is a later design, so the whole number counts.
    /// </summary>
    static readonly int[] SlowMali = { 31, 51, 52, 57, 71, 72 };

    /// <summary>The chip is in the lowest class that runs the game: Adreno up to 619 (the 5xx, and the small ones of the 6xx),
    /// every Mali-T, and <see cref="SlowMali"/>. Any other name is not.</summary>
    public bool SlowChip
    {
        get
        {
            if (string.IsNullOrEmpty(Chip)) return false;
            if (After("Adreno") is { } adreno) return adreno is >= 300 and < 620;
            if (Chip.Contains("Mali-T", StringComparison.OrdinalIgnoreCase)) return true;
            return After("Mali-G") is { } mali && Array.IndexOf(SlowMali, mali) >= 0;
        }
    }

    /// <summary>The first number behind <paramref name="family"/> in the name ("Adreno (TM) 610", "Mali-G52 MC2"); null without one.</summary>
    int? After(string family)
    {
        int at = Chip.IndexOf(family, StringComparison.OrdinalIgnoreCase);
        if (at < 0) return null;
        at += family.Length;
        while (at < Chip.Length && !char.IsAsciiDigit(Chip[at])) at++;
        int end = at;
        while (end < Chip.Length && char.IsAsciiDigit(Chip[end])) end++;
        return int.TryParse(Chip.AsSpan(at, end - at), NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : null;
    }
}

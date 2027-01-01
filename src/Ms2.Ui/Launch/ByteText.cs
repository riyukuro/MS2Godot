using System.Globalization;

namespace Ms2.Ui.Launch;

/// <summary>A download's size as the player reads it, with its unit: 512 KB, 12 MB, 2.4 GB.</summary>
public static class ByteText
{
    const double Kilo = 1024, Mega = Kilo * 1024, Giga = Mega * 1024;

    /// <summary>Never less than the size: a small one is rounded up.</summary>
    public static string Of(long bytes)
    {
        double size = Math.Max(0, bytes);
        if (size <= 999 * Kilo) return Whole(size / Kilo) + " KB";
        if (size <= 999 * Mega) return Whole(size / Mega) + " MB";
        return (Math.Ceiling(size / Giga * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
    }

    static string Whole(double n) => Math.Ceiling(n).ToString("0", CultureInfo.InvariantCulture);
}

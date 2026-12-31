using System.Globalization;
using Ms2.Net.Extended;

namespace Ms2.Ui.Extended;

/// <summary>The values a damage meter of an extended server can show, in the order a click on the title goes through them.</summary>
public enum SnapshotFigure { Damage, BossDamage, PerSecond, BossPerSecond, HitRate, CritRate, Taken, Exp, Meso, Healing, Kills, RaidDamage, OwnDamage }

/// <summary>What each value is called, how it is read from a member's count and how it is written.</summary>
public static class SnapshotMeterFigures
{
    public const int Count = (int)SnapshotFigure.OwnDamage + 1;

    /// <summary>The text of the client's data that names the value.</summary>
    public static string Key(SnapshotFigure figure, bool bossOnly) => "s_dps_type_" + (figure switch
    {
        SnapshotFigure.Damage => bossOnly ? "caster_damage_boss" : "caster_damage",
        SnapshotFigure.BossDamage => "caster_damage_boss",
        SnapshotFigure.PerSecond => bossOnly ? "dps_boss" : "dps",
        SnapshotFigure.BossPerSecond => "dps_boss",
        SnapshotFigure.HitRate => bossOnly ? "hit_rate_boss" : "hit_rate",
        SnapshotFigure.CritRate => bossOnly ? "critical_rate_boss" : "critical_rate",
        SnapshotFigure.Taken => "target_damage",
        SnapshotFigure.Exp => "gain_exp",
        SnapshotFigure.Meso => "gain_meso",
        SnapshotFigure.Healing => "healing",
        SnapshotFigure.Kills => "kills",
        SnapshotFigure.RaidDamage => bossOnly ? "rdps_boss" : "rdps",
        _ => bossOnly ? "ndps_boss" : "ndps",
    });

    public static bool IsRate(SnapshotFigure figure) => figure is SnapshotFigure.HitRate or SnapshotFigure.CritRate;

    /// <summary>With "boss only" on, the damage and the damage per second are the boss's already, so the two values of their own are left out.</summary>
    public static bool Offered(SnapshotFigure figure, bool bossOnly) => !bossOnly || figure is not (SnapshotFigure.BossDamage or SnapshotFigure.BossPerSecond);

    /// <summary>The value after this one, round to the first again.</summary>
    public static SnapshotFigure Next(SnapshotFigure figure, bool bossOnly)
    {
        do figure = (SnapshotFigure)(((int)figure + 1) % Count);
        while (!Offered(figure, bossOnly));
        return figure;
    }

    /// <summary>The same value as it is called with "boss only" on.</summary>
    public static SnapshotFigure Fitting(SnapshotFigure figure, bool bossOnly) => !bossOnly ? figure : figure switch
    {
        SnapshotFigure.BossDamage => SnapshotFigure.Damage,
        SnapshotFigure.BossPerSecond => SnapshotFigure.PerSecond,
        _ => figure,
    };

    /// <summary>A member's value; a rate in hundredths of a percent.</summary>
    public static long Of(in MeterMember m, SnapshotFigure figure, bool bossOnly, long fightMs)
    {
        var line = bossOnly ? m.Boss : m.All;
        return figure switch
        {
            SnapshotFigure.Damage => line.Damage,
            SnapshotFigure.BossDamage => m.Boss.Damage,
            SnapshotFigure.PerSecond => line.PerSecond,
            SnapshotFigure.BossPerSecond => m.Boss.PerSecond,
            SnapshotFigure.HitRate => line.Accuracy,
            SnapshotFigure.CritRate => line.Critical,
            SnapshotFigure.Taken => m.Taken,
            SnapshotFigure.Exp => m.Exp,
            SnapshotFigure.Meso => m.Meso,
            SnapshotFigure.Healing => Sum(m.HealSelf, m.HealOther),
            SnapshotFigure.Kills => m.Kills,
            // the raid's and the own damage by their names are values a second (inferred), and the packet has the second one only as a sum
            SnapshotFigure.RaidDamage => line.RaidPerSecond,
            _ => PerSecond(line.OwnDamage, fightMs),
        };
    }

    static long Sum(long a, long b) => (long)Int128.Clamp((Int128)a + b, long.MinValue, long.MaxValue);
    static long PerSecond(long amount, long ms) => ms <= 0 ? 0 : (long)Int128.Clamp((Int128)amount * 1000 / ms, long.MinValue, long.MaxValue);

    /// <summary>A value in full: its digits in groups, a rate as "12.34%".</summary>
    public static int Write(Span<char> to, long value, bool rate)
    {
        if (rate) return Rate(to, value);
        value.TryFormat(to, out int n, provider: CultureInfo.InvariantCulture);
        int first = value < 0 ? 1 : 0;
        for (int at = n - 3; at > first; at -= 3, n++)
        {
            to[at..n].CopyTo(to[(at + 1)..]);
            to[at] = ',';
        }
        return n;
    }

    public static string Text(long value, bool rate)
    {
        Span<char> to = stackalloc char[32];
        return to[..Write(to, value, rate)].ToString();
    }

    /// <summary>A value short enough for a narrow column: three or four digits and K, M, B or T.</summary>
    public static int WriteShort(Span<char> to, long value, bool rate)
    {
        if (rate) return Rate(to, value);
        if (value is > -10000 and < 10000) return Write(to, value, false);
        int n = 0;
        ulong left = value < 0 ? (ulong)-(value + 1) + 1 : (ulong)value;
        if (value < 0) to[n++] = '-';
        ulong unit = 1000;
        int letter = 0;
        while (letter < 3 && left / unit >= 1000) (unit, letter) = (unit * 1000, letter + 1);
        ulong whole = left / unit;
        whole.TryFormat(to[n..], out int digits, provider: CultureInfo.InvariantCulture);
        n += digits;
        if (digits < 3)
        {
            // cut, not rounded: 99,999 is 99.9K and never 100.0K
            to[n++] = '.';
            to[n++] = (char)('0' + (int)(left % unit / (unit / 10)));
        }
        to[n++] = "KMBT"[letter];
        return n;
    }

    static int Rate(Span<char> to, long hundredths)
    {
        var (percent, part) = Math.DivRem(hundredths, 100);
        percent.TryFormat(to, out int n, provider: CultureInfo.InvariantCulture);
        to[n++] = '.';
        to[n++] = (char)('0' + part / 10);
        to[n++] = (char)('0' + part % 10);
        to[n++] = '%';
        return n;
    }
}

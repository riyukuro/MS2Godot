using System.Globalization;
using Ms2.Net.Extended;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>What of the window beside the damage meter changed: what is chosen in it, or the count it shows.</summary>
[Flags]
public enum DamageCountMarks { None = 0, Choice = 1, Count = 2, All = Choice | Count }

/// <summary>Somebody whose breakdown can be looked at.</summary>
public readonly record struct DamageCountMember(long Id, string Name);

/// <summary>A line of a breakdown: the head of a section with its total, or what a skill, a buff or a pet did. <see cref="Rate"/> is its
/// part of the whole, <see cref="MeterSnapshot.Whole"/> for all of it.</summary>
public readonly record struct DamageCountLine(bool Head, string Name, string Icon, long Amount, long Rate)
{
    public string AmountText => DamageCountView.Number(Amount);
    public string RateText => SnapshotMeterFigures.Text(Rate, true);
}

/// <summary>
/// The window beside a damage meter of an extended server, as it stands: one page with the breakdown of a member's count by skills, buffs
/// and pets, one with the meter's further columns, their order and its colour. "Boss only" counts for both and for the meter. The window
/// with a mouse and the page for fingers both show this.
/// </summary>
public sealed class DamageCountView : WindowView
{
    /// <summary>What a breakdown can be of, in the order it is offered.</summary>
    public static readonly IReadOnlyList<MeterTopic> Topics = [MeterTopic.Damage, MeterTopic.RaidDamage, MeterTopic.OwnDamage, MeterTopic.Healing];
    public const string BreakdownLabel = "$s_ms2godot_meter_breakdown", ColumnsLabel = "$s_ms2godot_meter_columns", BossOnlyLabel = "$s_ms2godot_meter_boss_only", ColourLabel = "$s_ms2godot_meter_colour",
        DarkLabel = "$s_ms2godot_meter_dark", YellowLabel = "$s_ms2godot_meter_yellow", FullLabel = "$s_ms2godot_meter_columns_most", PerSecondLabel = "$s_ms2godot_meter_per_second",
        EmptyLabel = "$s_ms2godot_meter_empty", WaitLabel = "$s_ms2godot_shop_wait", ResetLabel = "s_gameoption_input_reset_title";

    public Action<DamageCountMarks> Moved = static _ => { };
    /// <summary>The text of a key with its values: a "$key" of the windows' table, any other of the game's common one.</summary>
    public Func<string, object[], string> Words = static (k, _) => k;
    /// <summary>The server is to count anew.</summary>
    public Action ResetAsked = static () => { };
    public SnapshotMeterChoices Choices = new();

    readonly List<DamageCountMember> members = new();
    readonly List<DamageCountLine> lines = new();
    readonly List<SnapshotFigure> figures = new();

    public MeterDialog Dialog { get; private set; }
    /// <summary>The page with the columns shows, not the breakdown.</summary>
    public bool OnColumns { get; private set; }
    public MeterTopic Topic { get; private set; }
    /// <summary>Whose breakdown shows, 0 for nobody's.</summary>
    public long Member { get; private set; }
    public IReadOnlyList<DamageCountMember> Members => members;
    public IReadOnlyList<DamageCountLine> Lines => lines;
    public long Total { get; private set; }
    public long PerSecond { get; private set; }
    public int FightMs { get; private set; }
    /// <summary>The answer is still out and there is none to show meanwhile.</summary>
    public bool Waits { get; private set; }
    /// <summary>Goes up when another breakdown shows: its first line does.</summary>
    public int Opened { get; private set; }

    public SnapshotMeterChoices.Side Side => Choices.Of(Dialog);
    /// <summary>What the server is asked for, null while no breakdown shows.</summary>
    public MeterQuestion? Question => OnColumns || Member == 0 ? null : new(Dialog, Member, Side.BossOnly, Topic);

    // ---- what is chosen

    /// <summary>At a meter and at somebody's breakdown; with 0 whoever showed before, else the first of the list.</summary>
    public void Show(MeterDialog dialog, long member)
    {
        if (dialog != Dialog) (Dialog, Member) = (dialog, 0);
        if (member != 0) (Member, OnColumns) = (member, false);
        Anew();
    }

    public void SetMembers(IReadOnlyList<DamageCountMember> list)
    {
        members.Clear();
        members.AddRange(list);
        if (IndexOf(Member) < 0) { Member = members.Count > 0 ? members[0].Id : 0; Anew(); }
        else Moved(DamageCountMarks.Choice);
    }

    public int IndexOf(long member)
    {
        for (int i = 0; i < members.Count; i++) if (members[i].Id == member) return i;
        return -1;
    }

    public void PickPage(bool columns)
    {
        if (columns == OnColumns) return;
        OnColumns = columns;
        Anew();
    }

    public void PickTopic(MeterTopic topic)
    {
        if (topic == Topic) return;
        Topic = topic;
        Anew();
    }

    public void PickMember(long member)
    {
        if (member == Member || IndexOf(member) < 0) return;
        Member = member;
        Anew();
    }

    void Anew()
    {
        Opened++;
        Empty(false);
        Moved(DamageCountMarks.All);
    }

    // the choices go up by a version, which whoever holds the window sees (ChoicesChanged)
    public void SwitchBossOnly() => Choices.SetBossOnly(Dialog, !Side.BossOnly);
    public void PickTheme(SnapshotTheme theme) => Choices.SetTheme(theme);
    public void Switch(SnapshotFigure figure) => Choices.Toggle(Dialog, figure);
    public void Shift(SnapshotFigure figure, int by) => Choices.Move(Dialog, figure, by);
    public void ChoicesChanged(bool anotherCount) { if (anotherCount) Anew(); else Moved(DamageCountMarks.Choice); }

    /// <summary>The figures that can be columns: those that differ, and those that are columns already.</summary>
    public IReadOnlyList<SnapshotFigure> Figures
    {
        get
        {
            figures.Clear();
            for (int i = 0; i < SnapshotMeterFigures.Count; i++)
                if (SnapshotMeterFigures.Offered((SnapshotFigure)i, Side.BossOnly) || IsColumn((SnapshotFigure)i)) figures.Add((SnapshotFigure)i);
            return figures;
        }
    }
    public bool IsColumn(SnapshotFigure figure)
    {
        for (int i = 0; i < Side.Columns.Count; i++) if (Side.Columns[i] == figure) return true;
        return false;
    }
    public bool CanSwitch(SnapshotFigure figure) => IsColumn(figure) || Side.Columns.Count < SnapshotMeterChoices.MostColumns;

    // ---- the count

    /// <summary>The breakdown's lines have come.</summary>
    public void SetCount(long total, long perSecond, int fightMs, IReadOnlyList<DamageCountLine> list)
    {
        (Total, PerSecond, FightMs, Waits) = (total, perSecond, fightMs, false);
        lines.Clear();
        lines.AddRange(list);
        Moved(DamageCountMarks.Count);
    }

    /// <summary>There is no breakdown to show, or not yet.</summary>
    public void SetNone(bool waits)
    {
        if (waits == Waits && lines.Count == 0) return;
        Empty(waits);
        Moved(DamageCountMarks.Count);
    }

    void Empty(bool waits)
    {
        (Total, PerSecond, FightMs, Waits) = (0, 0, 0, waits);
        lines.Clear();
    }

    // ---- the words

    public string Say(string key, params object[] values) => Words(key, values);
    /// <summary>The meter's name: its title without a value behind it.</summary>
    public string TitleText => Say(Dialog == MeterDialog.Party ? "s_partydps_titlebar" : "s_individualdps_titlebar", "").Trim();
    public string NameOf(SnapshotFigure figure) => Say(SnapshotMeterFigures.Key(figure, Side.BossOnly));
    public string NameOf(MeterTopic topic) => NameOf(topic switch
    {
        MeterTopic.RaidDamage => SnapshotFigure.RaidDamage, MeterTopic.OwnDamage => SnapshotFigure.OwnDamage, MeterTopic.Healing => SnapshotFigure.Healing, _ => SnapshotFigure.Damage,
    });
    public string TotalText => Number(Total);
    public string PerSecondText => Say(PerSecondLabel, Number(PerSecond));
    public string TimeText => SnapshotMeterFeed.Clock(FightMs);
    public string MostText => Say(FullLabel, SnapshotMeterChoices.MostColumns);
    /// <summary>What stands where the lines would.</summary>
    public string NoneText => Say(Waits ? WaitLabel : EmptyLabel);
    public static string Number(long n) => n.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>The key of the head over a section of a breakdown. The packet names none: which is which is inferred from how their totals
    /// add up and from the texts the data has for them. Only the heads depend on it, not the numbers.</summary>
    public static string HeadKey(MeterTopic topic, int section) => (topic, section) switch
    {
        (MeterTopic.Healing, 0) => "s_dps_breakdown_heal_self",
        (MeterTopic.Healing, _) => "s_dps_breakdown_heal_other",
        (_, 0) => "s_dps_breakdown_own",
        (MeterTopic.RaidDamage, _) => "s_dps_breakdown_given",
        _ => "s_dps_breakdown_received",
    };
}

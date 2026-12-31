using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>
/// The server's snapshots in one of the two damage meters. The party's meter ranks the members of the party, each with the count the
/// snapshot has of them or with nothing; somebody the snapshot counts who is not in the party is left out, there is no name to show. The
/// player's own meter shows their count. A click on the title goes to the next value, a click on a member opens their breakdown.
/// </summary>
public sealed class SnapshotMeterFeed : MeterCount
{
    /// <summary>The colour laid over the meter's plate.</summary>
    public const uint Yellow = 0x66FFC400;

    readonly record struct Rank(long Id, long Value, string Name, int Level, int Job, MeterMember Of);

    readonly SnapshotMeterBook book;
    readonly SnapshotMeterChoices choices;
    readonly MeterDialog dialog;
    readonly PartyBook party;
    /// <summary>A text of the client's data by its key.</summary>
    readonly Func<string, string> words;

    /// <summary>The player's character.</summary>
    public Func<long> Self = static () => 0;
    /// <summary>Opens the window of the breakdown and the columns, at a member's breakdown or, with 0, as it is.</summary>
    public Action<long> Open = static _ => { };

    Rank[] ranks = new Rank[16];
    int count;
    int chosen = -1;
    string title = "";
    string[] heads = [];

    public SnapshotMeterFeed(SnapshotMeterBook book, SnapshotMeterChoices choices, MeterDialog dialog, PartyBook party, Func<string, string> words)
    {
        (this.book, this.choices, this.dialog, this.party, this.words) = (book, choices, dialog, party, words);
        picked = id => Open(id);
    }

    readonly Action<long> picked;

    public override bool Fill(NativeDamageMeter meter)
    {
        if (!book.Counts(dialog))
        {
            meter.Picked = null;
            return false;
        }
        var side = choices.Of(dialog);
        if (chosen != choices.Version)
        {
            chosen = choices.Version;
            title = ClientFormat.Format(words(dialog == MeterDialog.Party ? "s_partydps_titlebar" : "s_individualdps_titlebar"), Name(side.Value));
            heads = new string[side.Columns.Count];
            for (int i = 0; i < heads.Length; i++) heads[i] = Name(side.Columns[i]);
        }
        meter.Picked = picked;
        meter.SetTitle(title);
        meter.Dress(heads, choices.Theme == SnapshotTheme.Yellow ? Yellow : 0);
        meter.SetTime((uint)Math.Max(0, book.Of(dialog).FightMs));
        if (dialog == MeterDialog.Party) FillParty(meter, side);
        else FillOwn(meter, side);
        return true;
    }

    string Name(SnapshotFigure figure) => words(SnapshotMeterFigures.Key(figure, choices.Of(dialog).BossOnly));

    void FillOwn(NativeDamageMeter meter, SnapshotMeterChoices.Side side)
    {
        long self = Self();
        var of = Find(self);
        Span<char> text = stackalloc char[32];
        long value = SnapshotMeterFigures.Of(of, side.Value, side.BossOnly, book.Of(dialog).FightMs);
        meter.SetOwn(self, 0, 0, 0, "", 1, text[..SnapshotMeterFigures.Write(text, value, SnapshotMeterFigures.IsRate(side.Value))]);
        FillMore(meter, side, of, -1, true);
    }

    void FillParty(NativeDamageMeter meter, SnapshotMeterChoices.Side side)
    {
        Collect(side);
        meter.SetCount(count);
        if (count == 0) return;
        long self = Self();
        long most = Math.Max(ranks[0].Value, ranks[count - 1].Value);
        Span<char> text = stackalloc char[32];
        for (int i = 0; i < count; i++)
        {
            ref readonly var r = ref ranks[i];
            bool own = self != 0 && r.Id == self, listed = i < meter.Rows.Count;
            if (!listed && !own) continue;
            var value = text[..SnapshotMeterFigures.Write(text, r.Value, SnapshotMeterFigures.IsRate(side.Value))];
            double share = most > 0 ? Math.Clamp((double)r.Value / most, 0, 1) : 1;
            string name = ShownName(r.Name, own);
            if (listed) meter.Set(i, r.Id, r.Level, r.Job, name, share, value);
            if (own) meter.SetOwn(r.Id, i + 1, r.Level, r.Job, name, share, value);
            FillMore(meter, side, r.Of, listed ? i : -1, own);
        }
    }

    void FillMore(NativeDamageMeter meter, SnapshotMeterChoices.Side side, in MeterMember of, int place, bool own)
    {
        Span<char> text = stackalloc char[32];
        for (int c = 0; c < side.Columns.Count; c++)
        {
            var figure = side.Columns[c];
            var value = text[..SnapshotMeterFigures.WriteShort(text, SnapshotMeterFigures.Of(of, figure, side.BossOnly, book.Of(dialog).FightMs), SnapshotMeterFigures.IsRate(figure))];
            if (place >= 0) meter.SetMore(place, c, value);
            if (own) meter.SetOwnMore(c, value);
        }
    }

    /// <summary>The party's members by their value, the most first; of the damage taken the least first, as the client's own ranking has it.
    /// Members with the same value keep the party's order.</summary>
    void Collect(SnapshotMeterChoices.Side side)
    {
        count = 0;
        int sign = side.Value == SnapshotFigure.Taken ? -1 : 1;
        for (int i = 0; i < party.Members.Count; i++)
        {
            if (party.Members[i] is not { } m || Listed(m.CharacterId)) continue;
            var of = Find(m.CharacterId);
            var rank = new Rank(m.CharacterId, SnapshotMeterFigures.Of(of, side.Value, side.BossOnly, book.Of(dialog).FightMs), m.User.Name, m.User.Level, m.User.Job, of);
            if (count == ranks.Length) Array.Resize(ref ranks, count * 2);
            int at = count++;
            for (; at > 0 && (sign > 0 ? ranks[at - 1].Value < rank.Value : ranks[at - 1].Value > rank.Value); at--) ranks[at] = ranks[at - 1];
            ranks[at] = rank;
        }
    }

    bool Listed(long id)
    {
        for (int i = 0; i < count; i++) if (ranks[i].Id == id) return true;
        return false;
    }

    MeterMember Find(long id)
    {
        foreach (ref readonly var r in book.Of(dialog).Rows) if (r.CharacterId == id) return r;
        return default;
    }

    public override bool Press(string name)
    {
        if (name == "onMore") { Open(0); return true; }
        if (!book.Counts(dialog)) return false;
        if (name == "onTextToggle") choices.NextValue(dialog);
        else if (name == "onReset") book.Reset(dialog);
        else return false;
        return true;
    }

    public override (string Value, IReadOnlyList<(string Name, string Text)> Rows, string Time) Notice()
    {
        var side = choices.Of(dialog);
        Collect(side);
        var rows = new (string, string)[count];
        long self = Self();
        Span<char> text = stackalloc char[32];
        for (int i = 0; i < count; i++)
            rows[i] = (ranks[i].Name, text[..SnapshotMeterFigures.Write(text, ranks[i].Value, SnapshotMeterFigures.IsRate(side.Value))].ToString());
        return (Name(side.Value), rows, Clock(book.Of(dialog).FightMs));
    }

    /// <summary>A fight's time as hours, minutes and seconds.</summary>
    public static string Clock(int ms) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", ms / 3600000, ms / 60000 % 60, ms / 1000 % 60);
}

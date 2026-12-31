using System.Globalization;
using Ms2.Avm2;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>
/// The window beside the damage meters of an extended server: a member's breakdown over <see cref="SnapshotMeterBook"/>, and what the
/// meters show (<see cref="SnapshotMeterChoices"/>). It is ours: the client's data has no movie for it, so it only exists drawn by the
/// engine, on the panel of the original's window for what is picked up.
/// </summary>
public sealed class DamageCountDialogController : UiController
{
    public const string Name = "DamageCountDialog", MovieName = "uiitemgetoptiondialog";
    public override string Movie => MovieName;
    public override string TypeName => Name;
    protected override string EntityMethod => null;
    protected override bool TweenEnabled => true;

    public SnapshotMeterBook Book;
    public SnapshotMeterChoices Choices;
    public PartyBook Party;
    /// <summary>The player's character.</summary>
    public Func<long> Self = static () => 0;

    MeterDialog dialog;
    long member;
    int choices = -1, answers = -1;
    bool bossOnly;
    readonly List<DamageCountMember> members = new();
    readonly List<string> named = new();        // the members' names as the party has them, for which the list was made
    readonly List<DamageCountLine> lines = new();
    readonly List<MeterPiece> pieces = new();

    public DamageCountView Native
    {
        get => native;
        set
        {
            native = value;
            if (value == null) return;
            value.Words = (key, values) => values.Length == 0 ? Localize(key) : ClientFormat.Format(Localize(key), values);
            value.ResetAsked = () => Book?.Reset(value.Dialog);
            value.Choices = Choices;
        }
    }
    DamageCountView native;
    /// <summary>A "$key" is one of the windows' table, where our own words are; any other is one of the game's common table, where the meters take the names of the values from.</summary>
    string Localize(string key) => (key.StartsWith('$') ? Host?.Player?.Translate?.Invoke(key) : Model?.Tables?.Common(key)) ?? key;

    /// <summary>The members' names as the mode shows them now.</summary>
    public override void OnStreamerModeChanged()
    {
        if (!IsClosed && Native is { } v && Host?.Entity != null) SetMembers(v, true);
    }

    /// <summary>The meter it is open for, and whether it is.</summary>
    public MeterDialog Dialog => dialog;

    /// <summary>At one of the two meters, at somebody's breakdown or, with 0, as it is.</summary>
    public void Show(MeterDialog of, long id)
    {
        (dialog, member) = (of, id);
        if (Host?.Entity != null) Fill();
    }

    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true };
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        Fill();
    }

    void Fill()
    {
        if (Native is not { } v) return;
        v.Model = Model;
        v.Show(dialog, member);
        // the same view opened again keeps what the player looked at
        member = 0;
        named.Clear();
        SetMembers(v, true);
        (choices, bossOnly) = (Choices.Version, v.Side.BossOnly);
        answers = -1;
        Tick();
    }

    /// <summary>Each frame.</summary>
    public void Tick()
    {
        if (IsClosed || Native is not { } v || Host?.Entity == null) return;
        SetMembers(v, false);
        if (choices != Choices.Version)
        {
            choices = Choices.Version;
            bool another = bossOnly != v.Side.BossOnly;
            bossOnly = v.Side.BossOnly;
            v.ChoicesChanged(another);
        }
        Book.Look(v.Question);
        if (answers == Book.Answers) return;
        answers = Book.Answers;
        if (v.Question != null) FillLines(v);
    }

    /// <summary>The party's members, or the player alone.</summary>
    void SetMembers(DamageCountView v, bool anew)
    {
        int count = dialog == MeterDialog.Party ? Party?.Members.Count ?? 0 : 0;
        bool same = !anew && members.Count == Math.Max(1, count) && named.Count == count;
        for (int i = 0; same && i < count; i++) same = members[i].Id == Party.Members[i].CharacterId && named[i] == Party.Members[i].User.Name;
        long self = Self();
        if (same && count == 0) same = members[0].Id == self;
        if (same) return;
        members.Clear();
        named.Clear();
        for (int i = 0; i < count; i++)
        {
            var m = Party.Members[i];
            named.Add(m.User.Name);
            members.Add(new(m.CharacterId, ShownName(m.User.Name, m.CharacterId == self)));
        }
        if (count == 0) members.Add(new(self, ShownName(Model is { HasLocalPlayer: true } ? Model.Player.Name : "", true)));
        if (v.Member == 0 && Listed(self)) v.Show(dialog, self);
        v.SetMembers(members);
    }

    bool Listed(long id)
    {
        foreach (var m in members) if (m.Id == id) return true;
        return false;
    }

    void FillLines(DamageCountView v)
    {
        // an answer that is asked for again stays until the next one is there
        if (Book.Answer is not { } a) { v.SetNone(Book.Waits); return; }
        lines.Clear();
        for (int i = 0; i < a.Sections.Length; i++)
        {
            var s = a.Sections[i];
            if (s.Total == 0 && s.Entries.Length == 0) continue;
            lines.Add(new(true, v.Say(DamageCountView.HeadKey(a.Question.View, i)), "", s.Total, RateOf(s.Total, a.Total)));
            pieces.Clear();
            pieces.AddRange(s.Entries);
            pieces.Sort(static (x, y) => y.Amount.CompareTo(x.Amount));
            foreach (var p in pieces) lines.Add(new(false, NameOf(v, p), IconOf(p), p.Amount, RateOf(p.Amount, a.Total)));
            if (s.Other != 0) lines.Add(new(false, v.Say("s_dps_breakdown_other"), "", s.Other, RateOf(s.Other, a.Total)));
        }
        v.SetCount(a.Total, a.PerSecond, a.FightMs, lines);
    }

    static long RateOf(long part, long whole) => whole <= 0 ? 0 : (long)Int128.Clamp((Int128)part * MeterSnapshot.Whole / whole, 0, MeterSnapshot.Whole);

    /// <summary>What did it, by its name in the data, else by its number. Whether a pet comes by its item or by its npc is not known: the
    /// item is looked for first.</summary>
    string NameOf(DamageCountView v, MeterPiece p)
    {
        var t = Model?.Tables;
        string name = p.Source switch
        {
            MeterSource.Skill => t?.SkillName((uint)p.Id),
            MeterSource.Buff => t?.AdditionalDescription((uint)p.Id, 1, "name"),
            MeterSource.Pet => PetItem(p.Id) != null ? t.ItemName(p.Id) : t?.NpcName(p.Id),
            _ => v.Say("s_dps_breakdown_onkill"),
        };
        return string.IsNullOrEmpty(name) ? p.Id.ToString(CultureInfo.InvariantCulture) : name;
    }

    string IconOf(MeterPiece p) => p.Source switch
    {
        MeterSource.Skill => Model?.Tables.Skills.GetSkillData((uint)p.Id)?.Icon,
        MeterSource.Buff => Model?.Tables.Additional.GetLevel((uint)p.Id, 1)?.Icon,
        MeterSource.Pet => PetItem(p.Id)?.IconPath,
        _ => null,
    } ?? "";

    Items.ItemData PetItem(int id) => Model?.Tables.Items.Get(id) is { StandIn: false } d ? d : null;

    public override void Close()
    {
        Book?.Look(null);
        base.Close();
    }

    protected internal override void OnUnload()
    {
        Book?.Look(null);
        base.OnUnload();
    }
}

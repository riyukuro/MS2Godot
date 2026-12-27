using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The abilities laid out for fingers: the kinds one under the other with their abilities as large cells, the points and the reset at the
/// foot. A tap opens an ability's panel, and the panel's button spends the point. What it shows and does is <see cref="CharacterAbilityView"/>'s.
/// </summary>
public sealed class PhoneCharacterAbilityWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double CellWide = 210, ResetWide = 460;
    public const string TitlePicture = "component_v1#export_common_mainmanu@210";
    public static readonly string[] Pictures = [TitlePicture];

    readonly PhoneArea list;
    public CharacterAbilityView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea List => list;
    int open;

    public PhoneCharacterAbilityWindow(PhoneKit kit) : base(kit)
    {
        list = AddArea("abilities", Inside.X, Inside.W, true);
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(T("$s_characterability_title"), TitlePicture); MarkAll(); }

    void Changes(TraitChange what)
    {
        Mark(list);
        if ((what & TraitChange.List) == 0 || PopupName == null || open == 0) return;
        if (View.Find(open) is { } t) ShowTrait(t); else ClosePopup();
    }

    protected override void Build(PhoneArea area)
    {
        if (area != list) return;
        var content = ContentOf(list);
        var l = list.List;
        l.Clear();
        int g = M.Gap;
        if (View.Shut.Length > 0)
        {
            l.View = default;
            Barred(list);
            var (lines, size) = Kit.Fit(PhoneMarkup.Text(View.Shut), M.S(44), content.W - 4 * g, content.H, 6);
            for (int i = 0; i < lines.Length; i++)
                list.Parts.Add(Kit.Text("shut " + Id(i), lines[i], size, Soft, content.X + content.W / 2, content.Y + content.H / 2 + (2 * i - lines.Length + 1) * PhoneKit.LinePitch(size) / 2, PhoneAlign.Middle, content.W - 4 * g));
            return;
        }
        l.Rim = M.Rim;
        l.View = new PhoneRect(content.X, content.Y, content.W, FootTop - g - content.Y);
        int head = M.S(70), y = 0, columns = Math.Max(1, (l.View.W + g) / (M.S(CellWide) + g)), wide = (l.View.W + g) / columns - g, pic = wide - 2 * M.S(20), tall = pic + M.S(96);
        foreach (var kind in View.Kinds)
        {
            l.Parts.Add(Kit.Text("kind " + Id(kind.Id), PhoneMarkup.Text(kind.Name), M.S(44), PhoneKit.Gold, g, y + head / 2, width: l.View.W - 2 * g));
            y += head;
            for (int i = 0; i < kind.Traits.Count; i++) BuildTrait(l, kind.Traits[i], new PhoneRect(i % columns * (wide + g), y + i / columns * (tall + g), wide, tall), pic);
            y += (kind.Traits.Count + columns - 1) / columns * (tall + g);
        }
        l.Content = Math.Max(0, y - g);
        Barred(list);
        int reset = M.S(ResetWide), room = content.W - reset - 3 * g;
        list.Parts.Add(Kit.Text("points", PhoneMarkup.Text(View.Points), M.S(48), PhoneKit.Gold, content.X + g, FootTop + M.S(46), width: room));
        list.Parts.Add(Kit.Text("about", PhoneMarkup.Text(T("$s_characterability_bottom_desc")), M.S(36), Soft, content.X + g, FootTop + M.S(106), width: room));
        list.Parts.Add(Kit.Button("reset", new PhoneRect(content.Right - reset, FootTop, reset, M.Foot), View.Cooling ? View.Wait : T("$s_characterability_reset_button"), View.PickReset, View.Cooling ? PhoneLook.Grey : PhoneLook.Yellow,
            View.CanReset ? null : View.AnyLearned || View.Cooling ? T(WaitLabel) : T("$s_characterability_bottom_desc"), M.S(44)));
    }

    void BuildTrait(PhoneList l, Trait t, PhoneRect box, int pic)
    {
        var p = Card("ability " + Id(t.Id), box, () => ShowTrait(t), t.Locked ? PhoneLook.Cell : t.Learned ? PhoneLook.CardOn : PhoneLook.Card);
        p.Key = Id(t.Id);
        p.Icons.Add(new PhoneIcon(t.Icon, new PhoneRect(box.X + M.S(20), box.Y + M.S(10), pic, pic), t.Locked ? 0x5a5a5au : 0xffffff));
        string word = t.Locked ? LevelWord(t) : t.Learned ? "\u2713" : "+";
        Kit.Put(p, word, M.S(t.Locked ? 36 : 46), t.Locked ? Soft : t.Learned ? Good : PhoneKit.Gold, box.X + box.W / 2, box.Bottom - M.S(38), box.W - M.Gap, align: PhoneAlign.Middle);
        l.Parts.Add(p);
    }

    string LevelWord(Trait t) => PhoneMarkup.Text(T("$s_characterability_level")).Replace("{0}", Id(t.Level));

    /// <summary>An ability's panel. Its button spends a point; an ability that is learned or locked says so in its place.</summary>
    void ShowTrait(Trait t)
    {
        open = t.Id;
        string why = View.CanLearn(t.Id) ? null : t.Locked ? LevelWord(t) : t.Learned ? "\u2713" : T(WaitLabel);
        ShowText(View.Tip("ability", t.Id), list, t.Icon, new PhoneKit.Cell("learn", T("$s_ms2godot_bag_learn"), () => View.PickLearn(t.Id), why, Look: PhoneLook.Yellow));
    }
}

using System.Globalization;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2.Ui.Hud;

/// <summary>The sets of skills laid out for fingers: the sets in a column with what is done to the open one, and beside them its skills, of
/// which a tap puts one in or takes it out. A held finger tells about a skill.</summary>
public sealed class PhoneSkillSetWindow : PhoneProgressWindow
{
    public const int LayoutWidth = 2360;
    const double SetsWide = 620, SkillLeast = 520, Picture = 116;

    readonly PhoneArea sets, list;
    public PhoneArea Sets => sets;
    public PhoneArea List => list;
    public SkillSetView View { get; }
    public override WindowView Shown => View;

    const string PlacesPopup = "touch places";
    /// <summary>The round buttons of the touch controls: how many a page shows, and the pages.</summary>
    public (int Places, int Pages) TouchPages = (TouchLayout.CompactPlaces, TouchLayout.CompactPages);
    /// <summary>What a button holds now, as a picture, and whether it can hold a set: not where the game gave the slot a skill of its own.</summary>
    public Func<int, string> QuickIcon = static _ => null;
    public Func<int, bool> QuickFree = static _ => true;
    /// <summary>Whether a keyboard or a gamepad is joined to the phone, whose keys a set can take: without one it has no use for a key.</summary>
    public Func<bool> HasKeys = static () => false;

    public PhoneSkillSetWindow(PhoneKit kit, SkillSetView view) : base(kit)
    {
        View = view;
        int wide = Math.Min(Math.Max(M.S(SetsWide), 3 * M.Tap + 4 * M.Gap), Inside.W * 2 / 5);
        sets = AddArea("sets", Inside.X, wide, true);
        list = AddArea("skills", Inside.X + wide + M.Gap, Inside.W - wide - M.Gap, true);
        view.Moved = skills =>
        {
            if (skills && view.Current != shown) list.List.Scroll.Jump(0);
            if (skills) shown = view.Current;
            Mark(sets);
            Mark(list);
        };
        Take(view);
    }
    string shown;

    public override void Start()
    {
        SetTitle(T(SkillSetView.TitleLabel), null);
        MarkAll();
    }

    protected override void Build(PhoneArea area)
    {
        if (area == sets) BuildSets(); else if (area == list) BuildSkills();
    }

    void BuildSets()
    {
        int g = M.Gap, size = M.S(38), open = View.CurrentIndex;
        // no buttons stand below the sets
        var content = ContentOf(sets);
        content = content with { H = FootOf(sets).Y + M.Foot - content.Y };
        var l = sets.List;
        l.Clear();
        (l.Rim, l.View) = (M.Rim, content);
        int y = 0;
        for (int i = 0; i < View.Tabs.Count; i++)
        {
            int tab = i;
            var p = Card("set " + Id(i), new PhoneRect(0, y, content.W, M.Tap), () => { View.LeaveKey(); View.PickTab(tab); });
            p.Chosen = i == open;
            Kit.Put(p, View.Tabs[i], M.S(44), i == open ? PhoneKit.Gold : PhoneKit.White, 2 * g, y + M.Tap / 2, content.W - 4 * g, cut: true);
            l.Parts.Add(p);
            y += M.Tap + g;
        }
        if (View.CanAdd)
        {
            l.Parts.Add(Kit.Button("add", new PhoneRect(0, y, content.W, M.Tap), T(SkillSetView.AddLabel), Then(View.Add), size: size));
            y += M.Tap + g;
        }
        if (open >= 0)
        {
            int half = (content.W - g) / 2;
            l.Parts.Add(Kit.Button("rename", new PhoneRect(0, y, half, M.Tap), T(SkillSetView.RenameLabel), Then(() => View.Rename(View.CurrentIndex)), size: size));
            l.Parts.Add(Kit.Button("remove", new PhoneRect(half + g, y, content.W - half - g, M.Tap), T(SkillSetView.RemoveLabel), Then(() => View.Remove(View.CurrentIndex)), why: SkillSetView.CanRemove(open) ? null : "", size: size));
            y += M.Tap + g;
            if (HasKeys())
            {
                var key = Kit.Button("key", new PhoneRect(0, y, content.W, M.Tap), View.Asking ? "..." : View.KeyName.Length > 0 ? T(SkillSetView.KeyLabel) + ": " + View.KeyName : T(SkillSetView.KeyLabel),
                    () => { if (View.Asking) View.LeaveKey(); else View.AskKey(); }, size: size);
                key.Chosen = View.Asking;
                l.Parts.Add(key);
                y += M.Tap + g;
            }
            if (View.HasTouch)
            {
                var touch = Kit.Button("touch", new PhoneRect(0, y, content.W, M.Tap), View.TouchPlace < 0 ? T(SkillSetView.TouchLabel) : PlaceName(View.TouchPlace), Then(PickPlace), size: size);
                touch.Chosen = View.TouchPlace >= 0;
                l.Parts.Add(touch);
                y += M.Tap + g;
            }
        }
        int small = M.S(34), pitch = PhoneKit.LinePitch(small), n = 0;
        foreach (var line in Kit.Wrap([new(PhoneMarkup.Text(T(SkillSetView.HelpLabel)), Soft)], small, content.W - 2 * g))
        {
            l.Parts.Add(Kit.Line("help " + Id(n++), line, small, g, y, pitch));
            y += pitch;
        }
        (l.Content, l.Row) = (y, M.Tap + g);
        Barred(sets);
    }

    string PlaceName(int slot) =>
        string.Format(CultureInfo.InvariantCulture, T(SkillSetView.TouchPlaceLabel), slot / TouchPages.Places + 1, slot % TouchPages.Places + 1);

    /// <summary>The round buttons page by page, as they are in play; a tap on one puts the open set there.</summary>
    void PickPlace()
    {
        var room = new PhoneRect(Inside.X, Inside.Y, Inside.W, Inside.H);
        OpenPopup(PlacesPopup, room, () =>
        {
            var (places, pages) = TouchPages;
            int g = M.Gap, title = M.S(70), small = M.S(34), pitch = PhoneKit.LinePitch(small), word = M.S(230), foot = M.Button;
            int cell = Math.Clamp(Math.Min((room.W - 4 * g - word) / places, (room.H - title - foot - 2 * pitch - 7 * g) / pages) - g, M.Tap, M.S(190));
            int w = Math.Max(word + places * (cell + g) + 3 * g, M.S(1100));
            var help = Kit.Wrap([new(PhoneMarkup.Text(T(SkillSetView.TouchHelpLabel)), Soft)], small, w - 4 * g);
            int h = title + help.Count * pitch + 2 * g + pages * (cell + g) + g + foot + 2 * g;
            var inside = PopupPanel(room.X + (room.W - w) / 2, room.Y + (room.H - h) / 2, w, h);
            int y = inside.Y + title;
            Popup.Parts.Add(Kit.Text("title", T("$s_ms2godot_bag_place"), M.S(42), PhoneKit.Gold, inside.X + g, inside.Y + title / 2, width: inside.W - 2 * g));
            for (int i = 0; i < help.Count; i++, y += pitch) Popup.Parts.Add(Kit.Line("touch help " + Id(i), help[i], small, inside.X + g, y, pitch));
            y += 2 * g;     // the frame round the chosen one stands clear of the words
            int left = inside.X + (inside.W - word - places * (cell + g) + g) / 2;
            for (int page = 0; page < pages; page++, y += cell + g)
            {
                Popup.Parts.Add(Kit.Text("page " + Id(page + 1), string.Format(CultureInfo.InvariantCulture, T("$s_ms2godot_skill_page"), page + 1), M.S(36), PhoneKit.White, left, y + cell / 2, width: word - g));
                for (int i = 0; i < places; i++)
                {
                    int slot = page * places + i;
                    if (slot >= TouchLayout.Slots || !QuickFree(slot)) continue;
                    var box = new PhoneRect(left + word + i * (cell + g), y, cell, cell);
                    var p = Kit.SlotAt("touch " + Id(slot), -1, box, () => { ClosePopup(); View.PutOnTouch(slot); });
                    p.Chosen = slot == View.TouchPlace;
                    if (QuickIcon(slot) is { Length: > 0 } icon) p.Icons.Add(new PhoneIcon(icon, box.Less(Math.Max(1, cell / 9))));
                    Popup.Parts.Add(p);
                }
            }
            y += g;
            Kit.ButtonRow(Popup.Parts, "touch foot", new PhoneRect(inside.X + g, y, inside.W - 2 * g, foot),
                [new("touch off", T("$s_ms2godot_skill_take_out"), () => { ClosePopup(); View.PutOnTouch(-1); }, View.TouchPlace < 0 ? "" : null), new("touch close", T(OkLabel), ClosePopup, Look: PhoneLook.Yellow)], M.S(42));
        });
    }

    Action Then(Action then) => () => { View.LeaveKey(); then(); };

    void BuildSkills()
    {
        int g = M.Gap, count = View.Skills.Count;
        var content = ContentOf(list);
        var l = list.List;
        int columns = Math.Max(1, (content.W + g) / (M.S(SkillLeast) + g)), wide = (content.W - (columns - 1) * g) / columns, pic = M.S(Picture), high = Rows(l, content, Math.Max(M.Tap, pic + g), (count + columns - 1) / columns), tick = M.S(56);
        for (int i = 0; i < count; i++)
        {
            int at = i, x = i % columns * (wide + g), y = i / columns * l.Row;
            var s = View.Skills[i];
            var p = Card("skill " + Id((int)s.Id), new PhoneRect(x, y, wide, high), s.Learnt ? Then(() => View.Tick(at)) : () => About(s));
            (p.Hold, p.Key) = (() => About(s), s.On ? "on" : "off");
            p.Icons.Add(new PhoneIcon(s.Icon, new PhoneRect(x + g, y + (high - pic) / 2, pic, pic), s.Learnt ? PhoneKit.White : 0x5a5a5au));
            if (s.Learnt) p.Icons.Add(new PhoneIcon(s.On ? PhoneOptionWindow.BoxOn : PhoneOptionWindow.BoxOff, new PhoneRect(x + wide - g - tick, y + (high - tick) / 2, tick, tick), PhoneKit.White));
            Kit.Put(p, s.Name, M.S(36), s.Learnt ? PhoneKit.White : Soft, x + 2 * g + pic, y + high / 2, wide - pic - tick - 5 * g, cut: true);
            l.Parts.Add(p);
        }
        Barred(list);
        Kit.ButtonRow(list.Parts, "foot", FootOf(list), [new("reset", T(SkillSetView.ResetLabel), Then(View.Reset)), new("all", T(SkillSetView.AllLabel), Then(View.All))], M.S(46));
    }

    void About(in SetSkill s)
    {
        if (View.TipOfSkill(s.Id) is not IReadOnlyDictionary<string, object> tip) return;
        Sheet.Clear();
        SkillSheet.Fill(Sheet, s.Name, tip);
        Sheet.Slot = 0;
        string icon = s.Icon;
        ShowSheet(list, p => p.Icons.Add(new PhoneIcon(icon, p.Box.Less(M.S(10)))));
    }
}

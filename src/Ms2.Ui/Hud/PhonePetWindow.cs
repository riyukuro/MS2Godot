using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The pets laid out for fingers: the pages at the left edge, the pet or the pets of the work in the middle, what there is to pick from at the
/// right. A tap picks or tells, the buttons in the feet act. What it shows and what a tap does is <see cref="PetSystemView"/>'s, as for the
/// window with a mouse. Another player's pet is the first page alone.
/// </summary>
public sealed partial class PhonePetWindow : PhoneProgressWindow
{
    /// <summary>The width the layout needs at the reference height, between the safe edges.</summary>
    public const int LayoutWidth = 2360;
    const double PagesWidth = 300, PetSide = 840, FigureHigh = 600, HeadSlot = 150, CellSize = 150;
    const string TakeOut = "$s_ms2godot_pad_take";

    readonly PhoneArea pages, pet, list;
    public PetSystemView View { get; } = new();
    public override WindowView Shown => View;
    public PhoneArea Pages => pages;
    public PhoneArea Pet => pet;
    public PhoneArea List => list;

    public PhonePetWindow(PhoneKit kit) : base(kit)
    {
        int first = M.S(PagesWidth), side = M.S(PetSide);
        pages = AddArea("pages", Inside.X, first, true);
        pet = AddArea("pet", Inside.X + first + M.Gap, side, true);
        list = AddArea("list", Inside.X, Inside.W, true);
        Place();
        View.Moved = Changes;
        Take(View);
    }

    public override void Start() { SetTitle(PhoneMarkup.Text(T(View.Title)), null); MarkAll(); }

    /// <summary>Without pages to choose from, as for another player's pet, the rest has the whole width.</summary>
    void Place()
    {
        pages.Hidden = View.Tabs.Count < 2;
        int x = pages.Hidden ? Inside.X : pages.Box.Right + M.Gap;
        pet.Box = pet.Box with { X = x };
        list.Box = list.Box with { X = pet.Box.Right + M.Gap, W = Inside.Right - pet.Box.Right - M.Gap };
    }

    string page = "";
    int group = -1, phase, said;
    /// <summary>The right side shows the second of its two lists: the pet's bag, what is used up, the items that lock.</summary>
    public bool Second { get; private set; }

    void Changes(PetChange what)
    {
        if ((what & PetChange.Tabs) != 0) { SetTitle(PhoneMarkup.Text(T(View.Title)), null); Place(); MarkAll(); }
        if ((what & PetChange.Page) != 0)
        {
            if (page != View.Page || group != View.Group || phase != View.Remake.Phase)
            {
                if (page != View.Page) Second = false;
                if (PopupName != null) ClosePopup();
                list.List.Scroll.Jump(0);
                (page, group, phase) = (View.Page, View.Group, View.Remake.Phase);
            }
            // the panel of an item that is not there any more goes
            if (PopupName == SheetPopup && told != 0 && View.ItemIn(toldSlot) != told) ClosePopup();
            Mark(pages);
        }
        if (said != View.SaidNo) { said = View.SaidNo; if (PhoneMarkup.Text(View.Said) is { Length: > 0 } words) Say(words); }
        Mark(pet);
        if (what != PetChange.Picture) Mark(list);
    }

    void ShowList(bool second)
    {
        if (Second == second) return;
        Second = second;
        list.List.Scroll.Jump(0);
        Mark(list);
    }

    /// <summary>How much larger the texts to read are than the reference: the option's size, or less where an area without a list has no room for it.</summary>
    double grow = 1;
    bool spills;
    int Read(double reference) => M.S(reference * grow);
    /// <summary>What was laid out has to end above this.</summary>
    void Ends(int bottom, int limit) { if (bottom > limit) spills = true; }

    protected override void Build(PhoneArea area)
    {
        for (grow = M.TextScale; ; grow = Math.Max(1, grow - 0.125))
        {
            spills = false;
            Lay(area);
            if (!spills || grow <= 1) return;
            area.Parts.Clear();
        }
    }

    void Lay(PhoneArea area)
    {
        if (area == pages) { if (!pages.Hidden) BuildPages(); }
        else if (area == pet)
            switch (View.Page)
            {
                case PetCollectPage.Frame: BuildAlbumPet(); break;
                case PetComposePage.Frame: BuildWork(false); break;
                case PetEvolutionPage.Frame: BuildWork(true); break;
                case PetRemakeOptionPage.Frame: BuildTalentWork(); break;
                default: BuildPet(); break;
            }
        else if (area == list)
            switch (View.Page)
            {
                case PetCollectPage.Frame: BuildAlbum(); break;
                case PetComposePage.Frame: BuildCards("$s_petsystem_compose_title1", "$s_petsystem_compose_title2"); break;
                case PetEvolutionPage.Frame: BuildCards("$s_petsystem_evolution_title1", "$s_petsystem_evolution_title2"); break;
                case PetRemakeOptionPage.Frame: if (View.Remake.Phase == PetRemakeLook.Choosing) BuildChoice(); else BuildRemakeCards(); break;
                default: BuildPetList(); break;
            }
    }

    void BuildPages()
    {
        var cells = new PhoneKit.Cell[View.Tabs.Count];
        for (int i = 0; i < cells.Length; i++) { int n = i; cells[i] = new("page " + Id(i), PhoneMarkup.Text(T(View.Tabs[i].Label)), () => View.PickTab(n)); }
        Kit.Column(pages, "pages", pages.Box.Less(M.CellGap), Math.Max(M.S(190), M.Button + M.RowGap), cells, View.Tab);
    }

    // ---- what the pages have in common

    PhoneRect Foot(PhoneArea a) => new(a.Box.X + M.Gap, FootTop, a.Box.W - 2 * M.Gap, M.Foot);

    /// <summary>A text in at most so many lines, smaller when it needs more; the y after it.</summary>
    int Lines(PhoneArea a, string name, string html, int size, uint color, int x, int y, int width, int most = 2, bool middle = false)
    {
        string text = PhoneMarkup.Text(html);
        if (text.Length == 0) return y;
        var (lines, z) = Kit.Fit(text, size, width, most * PhoneKit.LinePitch(size), most);
        int step = PhoneKit.LinePitch(z);
        for (int i = 0; i < lines.Length; i++, y += step)
            a.Parts.Add(Kit.Text(lines.Length == 1 ? name : name + " " + Id(i), lines[i], z, color, middle ? x + width / 2 : x, y + step / 2, middle ? PhoneAlign.Middle : PhoneAlign.Left, width));
        return y;
    }

    /// <summary>The page has no pet to work on: what to do first.</summary>
    void Nothing(PhoneArea a, string text)
    {
        var c = ContentOf(a);
        Lines(a, "nothing", text, Read(44), Soft, c.X + M.Gap, c.Y + c.H / 2 - Read(90), c.W - 2 * M.Gap, 4, true);
    }

    /// <summary>A pet with its name and a line under it; the y after it. A line too long for the place beside the pet goes under it, whole.</summary>
    int Head(PetCell cell, string name, string text, uint color, int y, string part = "pet")
    {
        var c = ContentOf(pet);
        int slot = Math.Max(M.S(HeadSlot), M.Tap), x = c.X + slot + M.Gap, room = c.W - slot - 2 * M.Gap;
        pet.Parts.Add(CellAt(part, new PhoneRect(c.X, y, slot, slot), cell, () => TellOf(cell, pet)));
        string note = PhoneMarkup.Text(text);
        bool two = note.Length > 0 && Kit.Width(note, Read(38)) <= room;
        int high = two ? Math.Max(slot, Read(HeadSlot)) : slot;
        var (lines, size) = Kit.Fit(PhoneMarkup.Text(name), Read(46), room, two ? Read(100) : M.S(130), 2);
        int step = PhoneKit.LinePitch(size), top = y + (two ? (Read(100) - lines.Length * step) / 2 : (slot - lines.Length * step) / 2);
        for (int i = 0; i < lines.Length; i++) pet.Parts.Add(Kit.Text(part + " name" + (i == 0 ? "" : " " + Id(i)), lines[i], size, color, x, top + i * step + step / 2, width: room));
        if (two) pet.Parts.Add(Kit.Text(part + " text", note, Read(38), Soft, x, y + high - Read(26), width: room));
        y += high + M.Gap;
        return two ? y : Under(text, y, part);
    }

    /// <summary>A note over the whole width, in as many lines as it needs; the y after it.</summary>
    int Under(string text, int y, string part)
    {
        if (PhoneMarkup.Text(text).Length == 0) return y;
        var c = ContentOf(pet);
        int n = 0;
        foreach (var line in PhoneMarkup.Paragraphs(text, Soft)) y = Kit.Paragraph(pet.Parts, part + " text " + Id(n++), line, Read(38), c.X + M.Gap, y, c.W - 2 * M.Gap);
        return y + M.Gap;
    }

    /// <summary>A pet and what it becomes side by side, their names next to them: one name when both have the same.</summary>
    int Pair(PetWorkLook w, int y)
    {
        var c = ContentOf(pet);
        int slot = Math.Max(M.S(HeadSlot), M.Tap), x = c.X + 2 * (slot + M.Gap), room = c.W - 2 * slot - 3 * M.Gap;
        pet.Parts.Add(CellAt("pet", new PhoneRect(c.X, y, slot, slot), w.Target, () => TellOf(w.Target, pet)));
        pet.Parts.Add(CellAt("result", new PhoneRect(c.X + slot + M.Gap, y, slot, slot), w.Result, () => TellOf(w.Result, pet)));
        string from = PhoneMarkup.Text(w.Name), to = PhoneMarkup.Text(w.ResultName);
        int high = slot;
        if (from != to)
        {
            high = Math.Max(slot, Read(HeadSlot));
            pet.Parts.Add(Kit.Text("pet name", from, Read(46), ColorOf(w.Target), x, y + high * 3 / 10, width: room));
            pet.Parts.Add(Kit.Text("result name", to, Read(46), ColorOf(w.Result), x, y + high * 7 / 10, width: room));
        }
        else
        {
            var (lines, size) = Kit.Fit(to, Read(46), room, slot, 2);
            int step = PhoneKit.LinePitch(size), top = y + (slot - lines.Length * step) / 2;
            for (int i = 0; i < lines.Length; i++) pet.Parts.Add(Kit.Text("result name" + (i == 0 ? "" : " " + Id(i)), lines[i], size, ColorOf(w.Result), x, top + i * step + step / 2, width: room));
        }
        return y + high + M.Gap;
    }

    uint ColorOf(PetCell cell) => cell?.Slot?.Item is { } item ? ItemTooltipLayout.RowColor(item.Rarity) ?? PhoneKit.White : PhoneKit.White;

    PhonePart CellAt(string name, PhoneRect box, PetCell cell, Action tap, string row = null)
    {
        var p = Kit.SlotAt(name, 0, box, tap, row);
        p.Shows = cell?.Slot;
        return p;
    }

    /// <summary>The cells of a list side by side: a tap does <paramref name="pick"/>, a finger that stays tells about the item.</summary>
    void Cells(PhoneRect view, string name, IReadOnlyList<PetCell> cells, int mark, Action<int> pick)
    {
        int least = Math.Max(M.S(CellSize), M.Tap), columns = Math.Max(1, (view.W + M.Gap) / (least + M.Gap)), cell = (view.W + M.Gap) / columns - M.Gap;
        Kit.Slots(list.List, view, columns, cell, cells.Count, i => name + " " + Id(i), pick);
        for (int i = 0; i < cells.Count; i++)
        {
            var c = cells[i];
            var p = list.List.Parts[i];
            (p.Shows, p.Chosen, p.Key) = (c.Slot, i == mark, c.Binding);
            if (c.Slot == null) p.Tap = null; else p.Hold = () => TellOf(c, list);
        }
        Barred(list);
    }

    long told;
    string toldSlot = "";
    /// <summary>The panel of an item in a slot of the page.</summary>
    void TellOf(PetCell cell, PhoneArea over, PhoneKit.Cell? act = null)
    {
        if (cell?.Slot is not { } item || View.SlotTip(cell.Binding) is not IReadOnlyDictionary<string, object> tip) return;
        (told, toldSlot) = (View.ItemIn(cell.Binding), cell.Binding);
        Sheet.Clear();
        ItemSheet.Fill(Sheet, tip, "", "");
        (Sheet.Slot, Sheet.Main) = (0, act);
        ShowSheet(over, p => p.Shows = item);
    }

    /// <summary>The two lists of the right side as tabs; the place under them.</summary>
    PhoneRect Two(string first, string second)
    {
        var c = ContentOf(list);
        var tabs = new PhoneKit.Cell[] { new("list 0", first, () => ShowList(false)), new("list 1", second, () => ShowList(true)) };
        Kit.TabRow(list.Parts, "lists", new PhoneRect(c.X, c.Y, c.W, M.Foot), tabs, Second ? 1 : 0, M.S(42));
        return Under(c, M.Foot);
    }
    /// <summary>What is left of the area under a row at its top, down to its edge: there are no buttons in its foot.</summary>
    PhoneRect Under(PhoneRect c, int high)
    {
        int y = c.Y + high + M.Gap + M.Rim;
        return new PhoneRect(c.X, y, c.W, FootTop + M.Foot - y);
    }

    /// <summary>The button of a work, in the foot.</summary>
    void Act(PhoneArea a, string label, bool can, string why, Action tap) =>
        a.Parts.Add(Kit.Button("submit", Foot(a), label, tap, PhoneLook.Yellow, View.Waits ? T(WaitLabel) : can ? null : why, M.S(46)));

    // ---- the pet at the player's side

    /// <summary>The place of the drawn pet: as large on every page, so it is not made anew.</summary>
    PhoneRect FigureAt(int y) { var c = ContentOf(pet); return new PhoneRect(c.X, y, c.W, Math.Min(M.S(FigureHigh), c.H - M.S(330 + (M.TextScale - 1) * 192))); }
    PhoneRect figure;
    bool turning;
    double turnedTo;

    public override (PhoneArea Area, PhoneRect Box)? Figure => figure.Empty || View.Avatar == null ? null : (pet, figure);

    int AddFigure(int y)
    {
        figure = FigureAt(y);
        if (View.Avatar != null) pet.Parts.Add(new PhonePart { Name = "figure", Kind = PhoneKind.Field, Look = PhoneLook.None, Box = figure, Slide = Turn });
        return figure.Bottom + M.Gap;
    }

    void Turn(double at)
    {
        double x = at * figure.W;
        if (!turning) { turning = true; View.TakePet(); }
        else if (x != turnedTo) View.TurnPet(x - turnedTo);
        turnedTo = x;
    }
    public override bool Counting => base.Counting || turning;
    public override void Advance(double dt)
    {
        base.Advance(dt);
        if (turning && !Pressing) turning = false;
    }

    void BuildPet()
    {
        figure = default;
        var info = View.Info;
        if (!info.Has)
        {
            Nothing(pet, T("$s_petsystem_nonexistent") + "\n" + T("$s_petsystem_promote"));
            return;
        }
        var c = ContentOf(pet);
        int y = Head(info.Slot, info.Name, info.Level, ColorOf(info.Slot), c.Y);
        y = AddFigure(y);
        Gauge(pet.Parts, "exp", new PhoneRect(c.X, y, c.W, M.S(42)), info.Top ? 1 : info.ExpPart, PhoneMarkup.Text(info.ExpText));
        Ends(y + M.S(42), info.CanRename ? FootTop - M.Gap : FootTop + M.Foot);
        if (info.CanRename) pet.Parts.Add(Kit.Button("rename", Foot(pet), PhoneMarkup.Text(info.RenameLabel), View.Rename, size: M.S(44)));
    }

    void BuildPetList()
    {
        var info = View.Info;
        list.List.Clear();
        if (!info.Has) { Barred(list); return; }
        var view = ContentOf(list);
        if (info.HasBag) view = Two(T("$s_petsystem_pet_stat"), PhoneMarkup.Text(info.Count));
        else view = view with { H = FootTop + M.Foot - view.Y };
        if (info.HasBag && Second)
            Cells(view, "item", info.Bag, -1, i => { if (i < View.Info.Bag.Count) { var cell = View.Info.Bag[i]; TellOf(cell, list, new("take", T(TakeOut), () => { ClosePopup(); if (!View.Waits) View.UseSlot(cell, 1); }, Look: PhoneLook.Yellow)); } });
        else BuildTalents(view, info);
    }

    void BuildTalents(PhoneRect view, PetInfoLook info)
    {
        var l = list.List;
        (l.View, l.Rim, l.Row) = (view, M.Rim, 0);
        int g = M.Gap, y = 0, n = 0;
        foreach (var line in PhoneMarkup.Paragraphs(info.Options, PhoneKit.White)) y = Kit.Paragraph(l.Parts, "talent " + Id(n++), line, Read(40), g, y, view.W - 2 * g);
        if (info.Talents.Count > 0)
        {
            if (n > 0) y += g;
            l.Parts.Add(Kit.Text("abilities", T("$s_petsystem_pet_skill"), Read(44), PhoneKit.Gold, g, y + Read(36), width: view.W - 2 * g));
            y += Read(72);
        }
        int pic = M.S(120), high = Math.Max(Math.Max(M.Tap, pic) + 2 * g, Read(152));
        for (int i = 0; i < info.Talents.Count; i++, y += high + g)
        {
            int at = i;
            var t = info.Talents[i];
            var p = Card("ability " + Id(i), new PhoneRect(0, y, view.W, high), null);
            p.Icons.Add(new PhoneIcon(t.Icon, new PhoneRect(g, y + (high - pic) / 2, pic, pic)));
            int x = pic + 3 * g, room = view.W - x - 2 * g - (t.Press != null ? M.Tap + g : 0);
            Kit.Put(p, PhoneMarkup.Text(T(t.Name)), Read(44), PhoneKit.White, x, y + high / 2 - Read(36), room);
            var (lines, size) = Kit.Fit(PhoneMarkup.Text(T(t.About)), Read(36), room, Read(88), 2);
            int step = PhoneKit.LinePitch(size);
            for (int k = 0; k < lines.Length; k++) Kit.Put(p, lines[k], size, Soft, x, y + high / 2 + Read(14) + k * step - (lines.Length - 1) * step / 4 + Read(14), room);
            l.Parts.Add(p);
            if (t.Press != null)
                l.Parts.Add(Kit.Button("settings " + Id(i), new PhoneRect(view.W - M.Tap - g, y + (high - M.Tap) / 2, M.Tap, M.Tap), "", () => View.PressTalent(at), icon: "gear", iconHeight: M.S(70)));
        }
        if (!info.HasBag && PhoneMarkup.Text(info.NoBag) is { Length: > 0 } none)
        {
            l.Parts.Add(Kit.Text("no bag", none, Read(38), Soft, g, y + Read(40), width: view.W - 2 * g));
            y += Read(80);
        }
        l.Content = Math.Max(0, y - g);
        Barred(list);
    }

    // ---- the album

    void BuildAlbumPet()
    {
        figure = default;
        var c = ContentOf(pet);
        int at = -1;
        for (int i = 0; i < View.GroupPets.Count; i++) if (View.GroupPets[i].Pet == View.AlbumPet) at = i;
        var tip = at >= 0 ? View.PetTip(at) as IReadOnlyDictionary<string, object> : null;
        if (tip == null) { Nothing(pet, T("$s_petsystem_collect_desc")); return; }
        int y = AddFigure(c.Y);
        var l = pet.List;
        l.Clear();
        l.View = new PhoneRect(c.X, y, c.W, FootTop + M.Foot - y);
        (l.Rim, l.Row) = (M.Rim, 0);
        int line = 0, n = 0;
        foreach (var text in PhoneMarkup.Paragraphs(tip.TryGetValue("text", out var v) ? v as string ?? "" : "", PhoneKit.White)) line = Kit.Paragraph(l.Parts, "about " + Id(n++), text, Read(38), M.Gap, line, c.W - 2 * M.Gap);
        l.Content = line;
        Barred(pet);
    }

    void BuildAlbum()
    {
        var c = ContentOf(list);
        int g = M.Gap, step = Math.Max(M.Foot, M.Tap);
        if (View.Album.Count == 0) { list.List.Clear(); Nothing(list, T("$s_petsystem_collect_desc")); return; }
        list.Parts.Add(Kit.Button("previous", new PhoneRect(c.X, c.Y, step, M.Foot), "", () => View.PickGroup(View.Group - 1), icon: "back", iconHeight: M.S(60), why: View.Group > 0 ? null : ""));
        list.Parts.Add(Kit.Button("groups", new PhoneRect(c.X + step + g, c.Y, c.W - 2 * (step + g), M.Foot), PhoneMarkup.Text(View.GroupName) + "  (" + Id(View.Group + 1) + "/" + Id(View.Album.Count) + ")", ShowGroups, size: M.S(42)));
        list.Parts.Add(Kit.Button("next", new PhoneRect(c.Right - step, c.Y, step, M.Foot), "", () => View.PickGroup(View.Group + 1), icon: "arrow", iconHeight: M.S(60), why: View.Group < View.Album.Count - 1 ? null : ""));
        int total = Read(64);
        var view = Under(c, M.Foot);
        list.Parts.Add(Kit.Text("total", PhoneMarkup.Text(View.AlbumTotal), Read(40), PhoneKit.Gold, view.Right - g, FootTop + M.Foot - total / 2, PhoneAlign.Right, c.W - 2 * g));
        view = view with { H = view.H - total };
        var pets = View.GroupPets;
        int least = Math.Max(M.S(190), M.Tap), columns = Math.Max(1, (view.W + g) / (least + g)), cell = (view.W + g) / columns - g;
        Kit.Slots(list.List, view, columns, cell, pets.Count, i => "pet " + Id((int)pets[i].Pet), i => View.PickPet(i));
        int pic = cell - M.S(70);      // the word of its grade stands below it, clear of a picture that fills its square
        for (int i = 0; i < pets.Count; i++)
        {
            var p = list.List.Parts[i];
            if (!string.IsNullOrEmpty(pets[i].Icon)) p.Icons.Add(new PhoneIcon(pets[i].Icon, new PhoneRect(p.Box.X + (cell - pic) / 2, p.Box.Y + M.S(8), pic, pic), pets[i].Grade > 0 ? PhoneKit.White : NotMet));
            p.Chosen = pets[i].Pet == View.AlbumPet;
            if (pets[i].Grade > 0 && GradeWord(pets[i].Grade) is { } word)
                p.Texts.Add(new PhoneText(Kit.Fit(word, M.S(34), cell - 2 * g, M.S(48), 1).Lines[0], Kit.Fit(word, M.S(34), cell - 2 * g, M.S(48), 1).Size, ItemTooltipLayout.RowColor(pets[i].Grade) ?? PhoneKit.White,
                    p.Box.X + p.Box.W / 2, p.Box.Bottom - M.S(28), PhoneAlign.Middle, Math.Max(1, M.S(4))));
        }
        Barred(list);
    }
    /// <summary>A pet that was never at the player's side stands dark in the album.</summary>
    const uint NotMet = 0x303030;
    string GradeWord(int grade) => grade is >= 1 and <= 4 ? T("$s_petsystem_collect_grade" + Id(grade)) : null;

    void ShowGroups()
    {
        var cells = new PhoneKit.Cell[View.Album.Count];
        for (int i = 0; i < cells.Length; i++)
        {
            int n = i;
            cells[i] = new("group " + Id(View.Album[i].Id), PhoneMarkup.Text(View.Album[i].Name), () => { ClosePopup(); View.PickGroup(n); }, Look: i == View.Group ? PhoneLook.CellOn : PhoneLook.Grey);
        }
        ShowMenu("groups", list, cells, list.Box.W - 2 * M.Gap);
    }
}

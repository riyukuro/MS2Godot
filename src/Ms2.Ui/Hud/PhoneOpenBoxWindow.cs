using System.Globalization;
using Ms2.Avm2;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>
/// The windows of the capsule machine, the Lullu box and the pet box laid out for fingers: the machine or the box with what came out under
/// it, everything that can come out, and what the item tapped last is, over the check boxes and the two buttons that open one or ten. The
/// pets that came out lie over the page until they are put away.
/// </summary>
public sealed class PhoneOpenBoxWindow : PhoneUpgradeWindow, IRewardWindow<OpenBoxBoard>
{
    public static new readonly string[] Pictures = [PhoneQuestWindow.BoxOff, PhoneQuestWindow.BoxOn];
    /// <summary>The slots of what came out count from here, those of what can come out from 0.</summary>
    const int CameSlot = 20000;
    const string CardsName = "cards";

    public OpenBoxBoard Board { get; private set; }
    public OpenBoxFilm Film { get; }
    internal Func<UiHost, AsObject> Opening;
    internal Action<bool> Open, SetSkip, SetPays;
    internal Action<OpenBoxLink> Link;
    internal Action CardsAway;
    readonly PhoneSheet said = new();
    readonly List<(OpenBoxCard Card, PhoneRect Box)> cards = new();
    string told;
    bool ready;
    PhoneRect film;
    int filmRan = -1;

    public PhoneOpenBoxWindow(PhoneKit kit, OpenBoxKind kind, OpenBoxFilm film) : base(kit)
    {
        (Film, Board, ready) = (film, new OpenBoxBoard { Kind = kind }, film.Ready);
        ItemAt = binding => At(Board.Listed, binding) + 1;
    }

    static int At(IReadOnlyList<string> slots, string binding)
    {
        for (int i = 0; i < slots.Count; i++) if (slots[i] == binding) return i;
        return -1;
    }

    // ---- the film: the part of the desktop's window with the machine or the box

    /// <summary>
    /// What of the desktop's window shows: its machine from the head on its roof down to the buttons, with its wings as far as they beat, its
    /// box from the open lid down to the items.
    /// </summary>
    public static ScrollRect FilmPart(OpenBoxKind kind) => kind == OpenBoxKind.Capsule ? new(-13, -31, 730, 739) : new(-30, -190, 666, 620);
    public override bool ShowsFilm => true;
    protected override (double Width, double Height) FilmSize => (FilmPart(Board.Kind).Width, FilmPart(Board.Kind).Height);
    protected override PhoneRect FilmRoom => film;
    protected override bool CutsFilm => true;

    AsObject IRewardWindow.Open(UiHost host) => Opening(host);
    bool IRewardWindow.CoversStage => true;
    bool IRewardWindow.StepBack() => TakeBack();

    public void Show(OpenBoxBoard board)
    {
        bool came = board.Result.Count > 0 && !ReferenceEquals(board.Result, Board.Result) && !board.Result.SequenceEqual(Board.Result);
        if (board.Title != Board.Title) SetTitle(PhoneMarkup.Text(board.Title), null);
        // the best of what came out is what the player wants to read about
        if (came || Film.Since == 0 && board.Result.Count > 0) told = (board.Result.FirstOrDefault(static r => r.Special) is { Slot: not null } best ? best : board.Result[0]).Slot;
        Board = board;
        ready = Film.Ready;
        MarkAll();
        if (board.Cards.Count > 0 && PopupName != CardsName)
            OpenPopup(CardsName, new PhoneRect(0, 0, M.Screen.Width, M.Screen.Height), BuildCards);
        else if (board.Cards.Count == 0 && PopupName == CardsName) ClosePopup();
        Wake();
    }

    protected override void PopupClosed() { if (Board.Cards.Count > 0) CardsAway(); }

    /// <summary>The machine's items never stand still.</summary>
    public override bool Counting => base.Counting || Board.Kind == OpenBoxKind.Capsule || Film.Counts;
    public override bool Idles => !base.Counting && !Film.Counts;

    /// <summary>A frame of the film waits to be drawn: nothing else says that the picture moved.</summary>
    public override bool Dirty => base.Dirty || filmRan != Film.Ran;
    /// <summary>Whether the film went on since this was last asked.</summary>
    public bool TakeFilm()
    {
        bool went = filmRan != Film.Ran;
        filmRan = Film.Ran;
        return went;
    }

    public override void Advance(double dt)
    {
        base.Advance(dt);
        Film.Advance(dt);
        if (ready == Film.Ready) return;
        ready = Film.Ready;
        Mark(materials);
    }

    // ---- the areas

    protected override void BuildItem()
    {
        item.List.Clear();
        item.List.Bar = default;
        var room = Whole(item);
        const int columns = OpenBoxBoard.MostResults / 2;
        // the picture keeps its size and its place whatever comes out: there is room for all under it
        int g = M.Gap, count = Board.Result.Count, cell = Math.Min(M.S(162), (room.W - (columns - 1) * g) / columns), under = Math.Max(M.Button, 2 * cell + g);
        film = new PhoneRect(room.X, room.Y, room.W, room.H - under - g);
        var (width, height) = FilmSize;
        film = film with { H = Math.Min(film.H, (int)Math.Ceiling(film.W * height / width)) };
        var rest = new PhoneRect(room.X, film.Bottom + g, room.W, room.Bottom - film.Bottom - g);
        if (count == 1)
        {
            Tells(SlotRow("came 0", CameSlot, new PhoneRect(rest.X, rest.Y, M.Button, M.Button), null, Board.Result[0].Name, rest.Right - g, aside: g), Board.Result[0].Slot);
            return;
        }
        for (int i = 0; i < count; i++)
        {
            var p = Kit.SlotAt("came " + i.ToString(CultureInfo.InvariantCulture), CameSlot + i, new PhoneRect(rest.X + i % columns * (cell + g), rest.Y + i / columns * (cell + g), cell, cell), null, "came " + i / columns);
            Tells(p, Board.Result[i].Slot);
            item.Parts.Add(p);
        }
        if (count > 0) return;
        said.Clear();
        if (Board.Until.Length > 0) said.Lines.AddRange(PhoneMarkup.Plain(Board.Until, PhoneKit.Gold, PhoneLineKind.Main));
        if (Board.Explains.Length > 0) said.Lines.AddRange(PhoneMarkup.Plain(Board.Explains, PhoneKit.White, PhoneLineKind.Main));
        SheetLines(item, said, rest);
    }

    void Tells(PhonePart p, string slot)
    {
        (p.Binding, p.Tap, p.Hold, p.Chosen) = (slot, () => Tell(slot), () => ShowDetails(slot), told == slot);
    }

    void Tell(string slot)
    {
        told = slot;
        MarkAll();
    }

    protected override void BuildItems()
    {
        var room = Whole(items);
        string heading = PhoneMarkup.Text(Board.Heading);
        if (heading.Length > 0)
        {
            // a sentence in some languages: it breaks rather than ending in dots
            const int most = 2;
            int wide = room.W - 2 * M.Gap;
            var (lines, size) = Kit.Fit(heading, M.Text(44), wide, most * PhoneKit.LinePitch(M.Text(44)), most);
            int pitch = PhoneKit.LinePitch(size), head = Math.Max(M.Text(56), lines.Length * pitch) + M.Gap, top = room.Y + (head - M.Gap - lines.Length * pitch) / 2;
            for (int n = 0; n < lines.Length; n++)
                items.Parts.Add(Kit.Text(n == 0 ? "heading" : "heading " + n, lines[n], size, PhoneKit.Gold, room.X + room.W / 2, top + (int)((n + .5) * pitch), PhoneAlign.Middle, wide));
            room = room with { Y = room.Y + head, H = room.H - head };
        }
        Bag(room, Board.Listed, slot => { if (slot > 0) Tell(Board.Listed[(int)slot - 1]); }, slot => slot > 0 && Board.Listed[(int)slot - 1] == told);
    }

    protected override void BuildMaterials()
    {
        int g = M.Gap, step = M.Button + g;
        var foot = FootOf(materials);
        var room = ContentOf(materials);
        string why = ready ? null : "";
        Kit.ButtonRow(materials.Parts, "open", foot,
        [
            new("one", PhoneMarkup.Text(T(OpenBoxTexts.Open(Board.Kind, false))), () => Open(false), why, Look: PhoneLook.Yellow),
            new("ten", PhoneMarkup.Text(T(OpenBoxTexts.Open(Board.Kind, true))), () => Open(true), why, Look: PhoneLook.Yellow),
        ], M.Big);
        int bottom = foot.Y - g, first = materials.Parts.Count;
        void Tick(string name, string label, bool on, Action tap)
        {
            materials.Parts.Add(Kit.Button(name, new PhoneRect(room.X, bottom - M.Button, room.W, M.Button), PhoneMarkup.Text(T(label)), tap,
                why: Board.Kind == OpenBoxKind.Capsule ? null : why, size: M.S(42), icon: on ? PhoneQuestWindow.BoxOn : PhoneQuestWindow.BoxOff, iconHeight: M.S(56)));
            bottom -= step;
        }
        if (Board.Pays is { } pays) Tick("pays", OpenBoxTexts.Pays, pays, () => SetPays(!pays));
        Tick("skip", OpenBoxTexts.Skip(Board.Kind), Board.Skip, () => SetSkip(!Board.Skip));
        PhoneKit.LineUp(materials.Parts.GetRange(first, materials.Parts.Count - first));
        var links = new List<PhoneKit.Cell>();
        void To(bool there, OpenBoxLink link, string label) { if (there) links.Add(new("to " + link, PhoneMarkup.Text(T(label)), () => Link(link))); }
        To(Board.Coins, OpenBoxLink.Coins, OpenBoxTexts.Coins);
        To(Board.Break, OpenBoxLink.Break, OpenBoxTexts.Break);
        To(Board.Styles, OpenBoxLink.Styles, OpenBoxTexts.Styles);
        To(Board.Guide, OpenBoxLink.Guide, OpenBoxTexts.Guide);
        if (links.Count > 0)
        {
            Kit.ButtonRow(materials.Parts, "links", new PhoneRect(room.X, bottom - M.Button, room.W, M.Button), links, M.S(42));
            bottom -= step;
        }
        BuildTold(room with { H = bottom - room.Y });
    }

    /// <summary>What the item tapped last is.</summary>
    void BuildTold(PhoneRect room)
    {
        materials.List.Clear();
        materials.List.Bar = default;
        if (told == null || TipOf(told) is not { } tip) return;
        values.Clear();
        ItemSheet.Fill(values, tip, "", "");
        (values.Slot, values.Binding) = (MaterialSlot, told);
        int at = materials.Parts.Count;
        SheetHead(materials, values, room with { H = M.Foot });
        Holds(materials.Parts[at], told, tapped: true);
        SheetLines(materials, values, new PhoneRect(room.X, room.Y + M.Foot + M.Gap, room.W, room.H - M.Foot - M.Gap));
    }

    // ---- the pets that came out

    /// <summary>The cards with their places, for the canvas: their pictures are the desktop's.</summary>
    public IReadOnlyList<(OpenBoxCard Card, PhoneRect Box)> Cards => cards;
    /// <summary>A card's picture is this large, and the pet stands in it here.</summary>
    public const double CardWide = 192, CardHigh = 280;

    void BuildCards()
    {
        cards.Clear();
        int g = M.Gap, count = Board.Cards.Count, columns = count > 5 ? (count + 1) / 2 : count, rows = count > 5 ? 2 : 1;
        var inside = PopupPanel(Inside.X, Inside.Y, Inside.W, Inside.H);
        int name = 2 * PhoneKit.LinePitch(M.Text(38)), foot = M.Foot + g, high = (inside.H - foot - (rows - 1) * g) / rows - name - g;
        high = Math.Min(high, M.S(760));
        int wide = (int)(high * CardWide / CardHigh), room = (inside.W - (columns - 1) * g) / columns;
        if (wide > room) (wide, high) = (room, (int)(room * CardHigh / CardWide));
        int share = Math.Min(room, wide + 6 * g), left = inside.X + (inside.W - columns * (share + g) + g) / 2, line = high + g + name;
        int top = inside.Y + (inside.H - foot - rows * (line + g) + g) / 2;
        for (int i = 0; i < count; i++)
        {
            int x = left + i % columns * (share + g), y = top + i / columns * (line + g), middle = x + share / 2;
            var box = new PhoneRect(middle - wide / 2, y, wide, high);
            cards.Add((Board.Cards[i], box));
            Popup.Parts.Add(new PhonePart { Name = "card " + i, Kind = PhoneKind.Picture, Look = PhoneLook.None, Box = box });
            var (lines, size) = Kit.Fit(PhoneMarkup.Text(Board.Cards[i].Name), M.Text(38), share, name, 2);
            for (int n = 0; n < lines.Length; n++)
                Popup.Parts.Add(Kit.Text($"card {i} name {n}", lines[n], size, PhoneKit.White, middle, box.Bottom + g + (int)((n + .5) * PhoneKit.LinePitch(size)), PhoneAlign.Middle, share));
        }
        int button = M.S(600);
        Popup.Parts.Add(Kit.Button("cards away", new PhoneRect(inside.X + (inside.W - button) / 2, inside.Bottom - M.Foot, button, M.Foot), PhoneMarkup.Text(T(OpenBoxTexts.CardsAway)), ClosePopup, PhoneLook.Yellow, size: M.Big));
    }
}

/// <summary>That window on the stage of the dialogs.</summary>
public sealed class PhoneOpenBoxHost : PhoneWindowHost
{
    public readonly PhoneOpenBoxWindow Window;
    readonly IOpenBox box;

    public PhoneOpenBoxHost(UiController controller, IOpenBox box, PhoneOpenBoxWindow window)
        : base(controller.Movie, window, StoreWindowHost.StageWidth, StoreWindowHost.StageHeight)
    {
        (this.box, Window) = (box, window);
        window.Translate = Localize;
        window.Tip = binding => controller.GetSlotTooltip(binding) as IReadOnlyDictionary<string, object>;
        window.CloseAsked = controller.Close;
        (window.Open, window.SetSkip, window.SetPays, window.Link, window.CardsAway) = (box.Open, box.SetSkip, box.SetPays, box.Link, box.CloseCards);
        window.Opening = host =>
        {
            var e = Build(host);
            window.MarkAll();
            return e;
        };
        box.Native = window;
    }

    public string Movie => box.Movie;
    public bool Members(string binding, List<(string Name, object Value)> members) => RewardWindowHost.Members(Host, binding, members);

    public override void Release()
    {
        if (box.Native == Window) box.Native = null;
        Window.Closed();
    }
}

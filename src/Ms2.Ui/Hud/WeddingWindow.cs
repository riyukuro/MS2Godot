using Ms2.Ui.Items;
namespace Ms2.Ui.Hud;

public enum WeddingSpot
{
    None, Body, Bar, Close, Up, Down, Thumb, Track,
    Tab, History, Picture, Divorce, Note, Write, Drop, Save, Gift, Exp, Take, Skill, Receive,
}

/// <summary>
/// The couple's window for a mouse, in the places of the original's: the picture and the intimacy at the top, the tabs under them, and
/// the notes, the missions or the skills. What it shows and reports is <see cref="WeddingView"/>'s.
/// </summary>
public sealed class WeddingWindow : PlacedWindow
{
    public const double W = 817, H = 756;
    public const double TabX = 37, TabY = 487, TabWidth = 80, TabHeight = 37;
    public const double PageX = 48, PageY = 531, TheirTitleX = 27, MyTitleX = 376, TitleY = 28;
    public const double InfoX = 310, InfoY = 302, InfoSize = 22;
    public const double GaugeX = 306.85, GaugeY = 383.65, GaugeWidth = 414.9, GaugeHigh = 18.1;
    public const double DivorceX = 631, DivorceY = 432, WideButton = 100, ButtonHigh = 30;
    public const double PictureX = 126.85, PictureY = 428, PictureWidth = 98;
    /// <summary>The notes, from the page's corner.</summary>
    public const double TheirsX = 25, MineX = 374, NoteY = 59, NoteWidth = 319, NoteHigh = 126.4;
    public const double WriteX = 661, WriteY = 21, WriteWidth = 28, WriteHigh = 29;
    public const double DropX = 375.35, SaveX = 622.35, WordsY = 24.85, SmallButton = 70;
    /// <summary>The missions, and the parts of a row from its corner. The frames of the gifts stand out over a row, so the list begins above the first.</summary>
    public const double RowsY = 6, RowTop = 5, RowWidth = 706, RowHigh = 62, RowsShown = 3;
    public const double FirstX = 523, SecondX = 464, GiftY = -1, GiftSize = 50, GiftShade = 8, ExpX = 583, ExpY = 0, ExpSize = 48;
    public const double TakeX = 643, TakeY = 11, TakeWidth = 62, TakeHigh = 29;
    /// <summary>The skills, and the parts of one from its corner.</summary>
    public const double SkillsX = 30, SkillsY = 43, SkillStep = 135, SkillsHigh = 197, IconX = 16, IconSize = 68, PictureSize = 60, ReceiveY = 120;
    public const int SkillsWide = 5;
    /// <summary>The slim bars beside them, which have no arrows.</summary>
    public const double BarX = 714, SkillBarX = 715, BarY = 4.4, BarWide = 10, BarHigh = 188.19, ThumbHigh = 30;

    static readonly PressSounds sounds = PressSounds.Of(
        (WeddingSpot.None, "nothing"), (WeddingSpot.Body, "the panel"), (WeddingSpot.Bar, "the title bar"), (WeddingSpot.Track, "the bar's groove"),
        (WeddingSpot.Note, "the caret"), (WeddingSpot.Gift, "an item's tooltip"), (WeddingSpot.Exp, "a picture with a tooltip"), (WeddingSpot.Skill, "a picture with a tooltip"));

    public WeddingView View { get; }

    public WeddingWindow(WeddingView view) : base(2)
    {
        View = view;
        view.CentredSize = (817.05, 768);     // the movie counts the sign over its edge
        view.Moved = Moved;
        view.Back = Back;
        MissionList.Place(PageX, PageY + RowsY, RowWidth, RowHigh * RowsShown);
        SkillList.Place(PageX, PageY, RowWidth, SkillsHigh);
        Slim(MissionList, BarX);
        Slim(SkillList, SkillBarX);
    }

    static void Slim(RowList list, double x)
    {
        list.Bar.Place(PageX + x, PageY + BarY, BarWide, 0, BarHigh);
        list.Bar.MinThumb = list.Bar.MaxThumb = ThumbHigh;
    }

    public RowList MissionList => Lists[0];
    public RowList SkillList => Lists[1];
    public override double Width => W;
    public override double Height => H;
    public override PressSounds Sounds => sounds;
    public static PressSounds PartSounds => sounds;

    /// <summary>The field of the own note follows what is written.</summary>
    public Action FieldDue = static () => { };

    int turn;
    void Moved(WeddingChange what)
    {
        if (turn != View.Turn)
        {
            (turn, page) = (View.Turn, new());
            MissionList.Bar.MoveTo(0);
            SkillList.Bar.MoveTo(0);
        }
        if ((what & (WeddingChange.Missions | WeddingChange.Tabs)) != 0)
        {
            if (View.Tab == WeddingPage.Mission) MissionList.SetRows(View.Missions.Count, RowHigh);
            else MissionList.Hide();
        }
        if ((what & (WeddingChange.Skills | WeddingChange.Tabs)) != 0)
        {
            if (View.Tab == WeddingPage.Skill) SkillList.SetRows((View.Skills.Count + SkillsWide - 1) / SkillsWide, SkillsHigh);
            else SkillList.Hide();
        }
        FieldDue();
        Relay(what == WeddingChange.Waits ? PlacedMarks.States : PlacedMarks.All & ~PlacedMarks.Own);
    }

    void Put(PlaceList into, WeddingSpot part, int index, double x, double y, double w, double h, long thing = 0, bool off = false, bool pad = true, bool finger = true) =>
        into.Add((int)part, index, x, y, w, h, thing, off, finger ? Touch.FingerHit.Target : Touch.FingerHit.None, pad);

    protected override void Lay(PlaceList into)
    {
        into.Begin();
        for (int i = 0; i < View.Tabs.Count; i++) Put(into, WeddingSpot.Tab, i, TabX + i * TabWidth, TabY, TabWidth, TabHeight, i);
        Put(into, WeddingSpot.Picture, 0, PictureX, PictureY, PictureWidth, ButtonHigh);
        if (View.Head.Divorce) Put(into, WeddingSpot.Divorce, 0, DivorceX, DivorceY, WideButton, ButtonHigh, 0, !View.CanDivorce);
        switch (View.Tab)
        {
            case WeddingPage.Message:
                if (View.Writing)
                {
                    Put(into, WeddingSpot.Note, 0, PageX + MineX, PageY + NoteY, NoteWidth, NoteHigh, pad: false);
                    Put(into, WeddingSpot.Drop, 0, PageX + DropX, PageY + WordsY, SmallButton, ButtonHigh);
                    Put(into, WeddingSpot.Save, 0, PageX + SaveX, PageY + WordsY, SmallButton, ButtonHigh);
                }
                else Put(into, WeddingSpot.Write, 0, PageX + WriteX, PageY + WriteY, WriteWidth, WriteHigh, 0, !View.CanWrite);
                break;
            case WeddingPage.Mission:
                into.Begin(0);
                for (int row = MissionList.First; row < MissionList.End; row++) LayMission(into, row);
                break;
            case WeddingPage.Skill:
                into.Begin(1);
                for (int row = SkillList.First; row < SkillList.End; row++)
                {
                    into.In(row);
                    for (int i = row * SkillsWide; i < Math.Min(View.Skills.Count, (row + 1) * SkillsWide); i++) LaySkill(into, i, SkillList.YOf(row));
                }
                break;
        }
        into.Begin();
        Put(into, WeddingSpot.History, 0, InfoX, InfoY, InfoSize, InfoSize);
        Put(into, WeddingSpot.Close, 0, 777, 16.1, 26, 27);
    }

    void LayMission(PlaceList into, int row)
    {
        into.In(row);
        var m = View.Missions[row];
        double y = MissionList.YOf(row) + RowTop;
        // what was taken lies under its tick: no light and no tooltip
        if (m.Second != null && !m.Taken) Put(into, WeddingSpot.Gift, row * 2 + 1, PageX + SecondX, y + GiftY, GiftSize, GiftSize, m.Id);
        if (m.First != null && !m.Taken) Put(into, WeddingSpot.Gift, row * 2, PageX + FirstX, y + GiftY, GiftSize, GiftSize, m.Id);
        if (!m.Taken) Put(into, WeddingSpot.Exp, row, PageX + ExpX, y + ExpY, ExpSize, ExpSize, m.Id, pad: false);
        Put(into, WeddingSpot.Take, row, PageX + TakeX, y + TakeY, TakeWidth, TakeHigh, m.Id, !View.CanTake(row));
    }

    void LaySkill(PlaceList into, int i, double y)
    {
        var s = View.Skills[i];
        double x = PageX + SkillX(i);
        Put(into, WeddingSpot.Skill, i, x + IconX, y + SkillsY, IconSize, IconSize, s.Id);
        if (s.Item) Put(into, WeddingSpot.Receive, i, x, y + SkillsY + ReceiveY, WideButton, ButtonHigh, s.Id, !View.CanReceive(i));
    }

    public static double SkillX(int i) => SkillsX + i % SkillsWide * SkillStep;
    /// <summary>A gift's slot: the first of a mission stands right of its second.</summary>
    public ItemInfoSlot GiftOf(int index) => (uint)(index / 2) < (uint)View.Missions.Count ? index % 2 == 0 ? View.Missions[index / 2].First : View.Missions[index / 2].Second : null;

    protected override void Click(PlaceHit hit, bool shift)
    {
        switch ((WeddingSpot)hit.Part)
        {
            case WeddingSpot.Tab: View.Pick(hit.Index); break;
            case WeddingSpot.History: View.HistoryAsked(); break;
            case WeddingSpot.Picture: View.PictureAsked(); break;
            case WeddingSpot.Divorce: View.Divorce(); break;
            case WeddingSpot.Write: View.Write(); break;
            case WeddingSpot.Drop: View.Drop(); break;
            case WeddingSpot.Save: View.Save(); break;
            case WeddingSpot.Take: View.Take(hit.Index); break;
            case WeddingSpot.Receive: View.Receive(hit.Index); break;
        }
    }

    /// <summary>Escape ends the writing before it shuts the window.</summary>
    public override bool Back()
    {
        if (!View.Writing || View.Tab != WeddingPage.Message) return false;
        View.Drop();
        return true;
    }

    // ---- the pad

    public override string PadWord(PlaceHit hit) => (WeddingSpot)hit.Part switch
    {
        WeddingSpot.Gift or WeddingSpot.Skill => null,
        WeddingSpot.Take => "$s_achieve_reward_accept",
        WeddingSpot.Receive => "$s_wedding_dialog_skill_receive",
        WeddingSpot.Save => "$s_wedding_dialog_message_save",
        WeddingSpot.Drop => "$s_wedding_dialog_message_cancel",
        _ => "ok",
    };
    public override (int Part, int Index) PadFirst => View.Tab switch
    {
        WeddingPage.Message => ((int)WeddingSpot.Write, 0),
        WeddingPage.Mission => ((int)WeddingSpot.Take, MissionList.First),
        _ => ((int)WeddingSpot.Skill, 0),
    };
    object page = new();
    public override object PadPage => page;
    public override bool HasTabs => true;
    public override bool StepTab(int by)
    {
        View.Pick(((int)View.Tab + by + 3) % 3);
        return true;
    }
}

/// <summary>The couple's window drawn by the engine, on the stage of the dialogs. What the window reports reaches
/// <see cref="WeddingDialogController"/> as the movie's callbacks do.</summary>
public sealed class WeddingWindowHost : PlacedWindowHost
{
    public readonly WeddingWindow Window;
    public readonly WeddingNoteField Note;

    public WeddingWindowHost(WeddingDialogController controller) : this(controller, new WeddingWindow(new WeddingView())) { }

    WeddingWindowHost(WeddingDialogController controller, WeddingWindow window) : base(controller.Movie, window)
    {
        Window = window;
        Note = new WeddingNoteField(window.View) { Box = (WeddingWindow.PageX + WeddingWindow.MineX, WeddingWindow.PageY + WeddingWindow.NoteY, WeddingWindow.NoteWidth, WeddingWindow.NoteHigh) };
        window.FieldDue = Note.Follow;
        Join(window.View, () => { if (controller.Native == window.View) controller.Native = null; });
        controller.Native = window.View;
    }

    protected override bool Fits => true;

    protected override void Built(Ms2.Avm2.Flash.AsMovieClip e)
    {
        base.Built(e);
        Note.Make(name => TextInput(e, name, WeddingNoteField.TextSize, 0), Player, Listen);
    }

    protected override uint CursorAt(double x, double y) =>
        Window.View.Writing && (WeddingSpot)Window.HitTest(x, y).Part == WeddingSpot.Note ? CursorDelegate.Text : base.CursorAt(x, y);

    protected override void ShowTooltip(in Place at)
    {
        if ((WeddingSpot)at.Part == WeddingSpot.History)
        {
            TextTooltip(Localize("$s_wedding_dialog_info_tooltip"), at.X, at.Y, at.Width, at.Height, 5);
            return;
        }
        var tip = (WeddingSpot)at.Part switch
        {
            WeddingSpot.Gift => Window.View.TipOf(Window.GiftOf(at.Index)),
            WeddingSpot.Exp => Window.View.ExpTip(Window.View.Missions[at.Index].Id),
            WeddingSpot.Skill => Window.View.SkillTip(Window.View.Skills[at.Index].Id),
            _ => null,
        };
        if (tip == null) return;
        double rim = (WeddingSpot)at.Part == WeddingSpot.Skill ? (WeddingWindow.IconSize - WeddingWindow.PictureSize) / 2 : 0;   // the picture is what the tooltip stands at
        double shade = (WeddingSpot)at.Part == WeddingSpot.Gift ? WeddingWindow.GiftShade : 0;
        Tooltip(Host.ToAs(tip), at.X + rim, at.Y + rim, at.Width - 2 * rim + shade, at.Height - 2 * rim + shade);
    }
}

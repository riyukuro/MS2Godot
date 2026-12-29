using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>Draws the field rewards window for a mouse from its movie's pictures and texts.</summary>
public sealed partial class FieldRewardsCanvas : PlacedCanvas
{
    public const string Movie = RewardDashboardDialogController.MovieName;

    /// <summary>Whether the data has the window's movie: only an extended server's has.</summary>
    public static bool In(UiAssets assets) => assets.Packs.Exists("Resource/Gfx", Movie + ".gfx");
    const string Dialog = "UIRewardDashboardDialog", Preview = "UIRewardDashboardPreview", Tab = "UIRewardDashboardTab", Row = "export_renderer_category";
    const string Bar = "UIRewardDashboardScrollBar", Thumb = "UIRewardDashboardScrollThumb", Info = "export_btn_info";
    /// <summary>The own widths of a tab and a list line, which are stretched to their places.</summary>
    const double TabOwn = 72, RowOwn = 137;
    static readonly StringName NodeName = "FieldRewardsCanvas";
    static readonly string[] tabs = ["$s_reward_dashboard_tab_field", "$s_reward_dashboard_tab_boss", "$s_reward_dashboard_tab_other"];
    static readonly string[] amounts = [.. Enumerable.Range(0, FieldRewardsWindow.Slots).Select(static i => "m_amount" + i)];
    static readonly Rect2 tabRoom = Box(1, 8, FieldRewardsWindow.TabWidth - 2, 20.8), rowRoom = Box(2, 0, FieldRewardsWindow.RowWidth - 4, 30);
    static readonly Vector2 slotOrigin = At(FieldRewardsWindow.SlotX, FieldRewardsWindow.SlotY);
    /// <summary>A field stands under its level band, set in by as much as in the movie.</summary>
    const string Inset = "   ";

    readonly FieldRewardsWindow win;
    readonly FieldRewardsWindowHost host;
    readonly Func<string, string> text;
    /// <summary>Whether the movie has the refills' texts and mark.</summary>
    readonly bool refills;
    Part thumb;
    (string State, double Y, double High) drawn;

    public FieldRewardsWindow Window => win;

    public FieldRewardsCanvas(FieldRewardsWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (this.host, win, text) = (host, host.Window, assets.Str);
        Name = NodeName;
        if (pics.PlaceOf(Dialog, "m_refillInfo") is { } at) { refills = true; win.PlaceInfo(at.X, at.Y); }
    }

    public static void Ask(NativePictures p)
    {
        AskCommon(p, null, 0);
        Frame(p, Dialog);
        p.Get(Dialog); p.Get(Preview);
        AskStretched(p, Tab, FieldRewardsWindow.TabWidth / TabOwn);
        AskStretched(p, Row, FieldRewardsWindow.RowWidth / RowOwn);
        p.Fitted(Bar, "track", 0, At(FieldRewardsWindow.BarWidth, FieldRewardsWindow.BarTrack));
        Rests(p, Thumb);
        Rests(p, Info);
        AskSlots(p);
    }

    protected override bool Members(string binding, List<(string Name, object Value)> members) => host.Members(binding, members);
    protected override int? LitSlots => OnWindow;
    /// <summary>The movie's bar has no arrows, so it is drawn here.</summary>
    protected override string BarOf(int list) => null;

    protected override void Make()
    {
        base.Make();
        thumb = NewPart(Thumb, 0, DrawThumb);
    }

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var m = win.Model;
        DrawPicture(back, Frame(pics, Dialog), Vector2.Zero);
        DrawText(back, Named(pics.Get("export_label_title"), TextField), text("$s_reward_dashboard_title"), pics.PlaceOf(Dialog, "m_titleLabel") ?? At(78, 19));
        Say(back, "m_fieldName", m.Shown ? m.Name : "");
        Say(back, "m_fieldLevel", m.LevelText(text));
        Say(back, "m_timer", m.TimeText(text));
        if (refills)
        {
            Say(back, "m_refillTimer", m.RefillText(text));
            Say(back, "m_refillGuide", m.GuideText(text));
        }
        Say(back, "m_possible", text("$s_reward_dashboard_possible"));
        Say(back, "m_footer", m.DropsText(text));
        Say(back, "m_hint", text("$s_reward_dashboard_hint"));
        for (int i = 0; i < FieldRewardsWindow.Slots; i++)
        {
            var box = FieldRewardsWindow.SlotBox(i);
            NamedSlot(null, At(box.X, box.Y), i < win.SlotCount ? m.Slots[i] : null, new((int)FieldRewardsPart.Slot, i));
            if (i < win.SlotCount) One(front, Preview, amounts[i], m.AmountOf(i), slotOrigin);
        }
        if (win.List.Bar.Last > 0)
            DrawPicture(back, pics.Fitted(Bar, "track", 0, At(FieldRewardsWindow.BarWidth, FieldRewardsWindow.BarTrack)), At(FieldRewardsWindow.BarX, FieldRewardsWindow.BarY));
    }

    void Say(DrawLayer l, string field, string s) => One(l, Dialog, field, s, Vector2.Zero);

    protected override Face? FaceOf(in Place p) => (FieldRewardsPart)p.Part switch
    {
        FieldRewardsPart.Close => new(Exit),
        FieldRewardsPart.Info => new(Info),
        FieldRewardsPart.Tab => new(Tab, tabs[p.Index]) { Wide = TabOwn, Selected = p.Index == 0, Room = tabRoom },
        FieldRewardsPart.Field when win.Model.Rows[p.Index] is var r =>
            new(Row, r.Head ? FieldRewardsModel.LabelOf(r, text) : Inset + r.Label) { Wide = RowOwn, Selected = win.Chosen(p.Hit), Room = rowRoom, Middle = true },
        _ => null,
    };

    protected override void FillMore(PlacedMarks marks)
    {
        var bar = win.List.Bar;
        if (bar.Last <= 0) { Hide(thumb); drawn = default; return; }
        var now = (BarState(WindowPart.Thumb, 0), bar.ThumbY, bar.ThumbHeight);
        ShowAgain(thumb, now.Item1, now != drawn);
        drawn = now;
    }

    void DrawThumb(Part p)
    {
        var bar = win.List.Bar;
        DrawPicture(p.Layer, pics.Get(p.Symbol, p.Frame, Scaled(1, bar.ThumbHeight / FieldRewardsWindow.ThumbMost)), At(FieldRewardsWindow.BarX, bar.ThumbY));
    }
}

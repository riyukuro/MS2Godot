using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The named sets of skills drawn natively: the picture of <see cref="SkillSetWindow"/>.</summary>
public sealed partial class SkillSetCanvas : PlacedCanvas
{
    public const string Movie = "uiskillcompactcontrol";
    const string Dialog = "skill_compact_control_dialog_body", Bar = "export_scroll_dark", Tab = "skill_compact_control_tabButton", Plus = "skill_compact_control_addbutton", Key = "skill_compact_control_hotkey_button",
        Slot = "skill_compact_control_renderer_skillslot", Tick = "export_checkbox", Small = "export_btn_type_d_a";
    /// <summary>Where the light ground of the help ends: its field goes on below the window's edge.</summary>
    const float HelpEnd = 430;
    const double KeyWide = 204.02, TabWide = 72, SmallWide = 70;
    const float GroundFaint = 0.3f, IconFaint = 0.2f;
    static readonly StringName NodeName = "SkillSetCanvas";
    static readonly Vector2 tickAt = At(45, 4);
    static readonly Func<string, string, bool> bare = static (n, _) => string.IsNullOrEmpty(n);

    readonly SkillSetWindow win;
    readonly SkillSetView view;

    public SkillSetCanvas(SkillSetWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    static NativePicture Ground(NativePictures p) => p.Part(Slot, "ground", bare, 0, Transform2D.Identity);
    static double MenuHigh(int rows) => 2 * SkillSetWindow.RowIn + rows * SkillSetWindow.RowStep;

    protected override bool HasLight => false;

    public static void Ask(NativePictures p)
    {
        AskPlain(p, Bar, EmoteWindow.BarWide, SkillSetWindow.BarHigh - 2 * EmoteWindow.Arrow);
        Frame(p, Dialog);
        Ground(p);
        Rests(p, Tick);
        Rests(p, Plus);
        AskStretched(p, Small, SkillSetWindow.ButtonWide / SmallWide);
        AskStretched(p, Tab, SkillSetWindow.TabWide / TabWide);
        AskStretched(p, Key, SkillSetWindow.KeyWide / KeyWide);
        AskStretched(p, ListRow, SkillSetWindow.RowWide / ListRowWide);
        for (int rows = 1; rows <= 2; rows++) p.Get(ListGround, 0, Scaled(SkillSetWindow.MenuWide / ListGroundSize, MenuHigh(rows) / ListGroundSize));
    }

    protected override string BarOf(int list) => Bar;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        // the title, the caption of the key and the help below, as they follow in the movie
        int n = 0;
        foreach (var t in frame.Texts)
        {
            string label = n++ switch { 0 => SkillSetView.TitleLabel, 1 => SkillSetView.KeyLabel, _ => SkillSetView.HelpLabel };
            if (label == SkillSetView.HelpLabel) DrawWhole(back, t with { Rect = t.Rect with { End = new Vector2(t.Rect.End.X, Math.Min(t.Rect.End.Y, HelpEnd)) } }, assets.Str(label), Vector2.Zero);
            else if (label == SkillSetView.KeyLabel) DrawTextWithin(back, t, assets.Str(label), Vector2.Zero, (float)SkillSetWindow.KeyX - t.Rect.Position.X - 4);
            else DrawText(back, t, assets.Str(label), Vector2.Zero);
        }
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        for (int c = 0, i = row * SkillSetWindow.Columns; c < SkillSetWindow.Columns && i < view.Skills.Count; c++, i++)
        {
            var s = view.Skills[i];
            var at = At(c * SkillSetWindow.Step, 0);
            Ground(pics).Draw(v.Under.Id, at, new Color(1, 1, 1, s.Learnt ? 1 : GroundFaint), false);
            RowIcon(v, new Rect2(at + At(6, 7), new Vector2(60, 60)), s.Icon, s.Learnt ? null : new Color(1, 1, 1, IconFaint));
        }
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front)
    {
        if (win.Menu >= 0) DrawChoices(back, SkillSetWindow.XOfTab(win.Menu), SkillSetWindow.MenuY, SkillSetWindow.MenuWide, MenuHigh(SkillSetWindow.MenuRows(win.Menu)));
    }

    protected override Face? FaceOf(in Place p) => (SkillSetSpot)p.Part switch
    {
        SkillSetSpot.Close => new(Exit),
        SkillSetSpot.Tab => new(Tab, view.Tabs[p.Index]) { Wide = TabWide, Selected = p.Index == view.CurrentIndex },
        SkillSetSpot.Add => new(Plus),
        SkillSetSpot.Key => new(Key, view.KeyName) { Wide = KeyWide, Selected = view.Asking, Middle = view.KeyMiddle },
        SkillSetSpot.All => new(Small, SkillSetView.AllLabel) { Wide = SmallWide },
        SkillSetSpot.Reset => new(Small, SkillSetView.ResetLabel) { Wide = SmallWide },
        SkillSetSpot.Skill when p.Index < view.Skills.Count && view.Skills[p.Index].Learnt => new(Tick) { Selected = view.Skills[p.Index].On, Off = tickAt },
        SkillSetSpot.Rename => Choice(p, SkillSetView.RenameLabel),
        SkillSetSpot.Remove => Choice(p, SkillSetView.RemoveLabel),
        _ => null,
    };
}

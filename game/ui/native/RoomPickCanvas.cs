using System;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>
/// Draws the pickers of dungeon rooms with the pictures of their movie: uidungeonsearchsettingdialog, or
/// uidungeonsearchselectdialog, which has a "recommended" button where the other has its groups.
/// </summary>
public sealed partial class RoomPickCanvas : PlacedCanvas
{
    /// <summary>One of the two movies.</summary>
    public sealed record Movie(string Name, string Dialog, bool Groups)
    {
        public void Ask(NativePictures p) => RoomPickCanvas.Ask(p, this);
    }
    public static readonly Movie Setting = new(DungeonSearchSettingController.MovieName, "UIDungeonSearchSettingDialog", true),
        Select = new(DungeonSearchSelectController.MovieName, "UIDungeonSearchSelectDialog", false);

    const string Scroller = "export_scroll", Radio = "export_radio_white";
    const float BoxLift = 4;                                                                 // the check box reaches 4 over its own zero
    const float TextIn = 2;                                                                  // the movie's own line starts this much further in
    static readonly Color blocked = new(1, 0, 0);
    static readonly StringName NodeName = "RoomPickCanvas";
    static readonly double choicesHigh = 3 * RoomPickWindow.ChoiceHeight + 2;

    readonly RoomPickWindow win;
    readonly Func<string, string> words;
    readonly Movie movie;
    Rect2? rowRoom;
    public RoomPickWindow Window => win;

    public RoomPickCanvas(Movie movie, RoomPickWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(movie.Name, host, host.Window, assets, art, image, missing)
    {
        (win, words, this.movie) = (host.Window, assets.Str, movie);
        Name = NodeName;
    }

    static void Ask(NativePictures p, Movie of)
    {
        Frame(p, of.Dialog); p.Get(of.Dialog);
        AskBar(p, Scroller, RoomPickWindow.ScrollWidth, RoomPickWindow.ScrollTrack);
        Rests(p, CheckBox); Rests(p, ButtonA);
        if (!of.Groups) { Rests(p, Radio); return; }
        AskStretched(p, DropDown, RoomPickWindow.GroupBox.W / DropDownWide);
        AskStretched(p, ListRow, (RoomPickWindow.GroupBox.W - 2) / ListRowWide);
        p.Get(ListGround, 0, Scaled(RoomPickWindow.GroupBox.W / ListGroundSize, choicesHigh / ListGroundSize));
    }

    protected override bool HasLight => false;
    protected override string BarOf(int list) => Scroller;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        DrawPicture(back, Frame(pics, movie.Dialog), Vector2.Zero);
        One(back, movie.Dialog, "m_title", words(win.Model.Title), Vector2.Zero);
        if (movie.Groups) Lines(back, Field(movie.Dialog, "m_groupDesc"), words(win.Model.Note), Vector2.Zero, middle: true);
    }

    protected override void DrawBox(DrawLayer back, DrawLayer front) =>
        DrawChoices(back, RoomPickWindow.GroupBox.X, RoomPickWindow.ChoicesY, RoomPickWindow.GroupBox.W, choicesHigh);

    protected override Face? FaceOf(in Place p) => (RoomPickPart)p.Part switch
    {
        RoomPickPart.Row => RowFace(p.Index),
        RoomPickPart.Group => new(DropDown, win.Model.Groups[win.Model.Group]) { Wide = DropDownWide, Selected = win.GroupsOpen },
        RoomPickPart.GroupRow => new(ListRow, win.Model.Groups[p.Index]) { Wide = ListRowWide, Selected = win.Chosen(p.Hit) },
        RoomPickPart.All => new(Radio, "$s_dungeonSearchSelect_radio_recommend") { Selected = win.Model.All, Room = Box(25, 1, 367, 22) },
        RoomPickPart.Ok => new(ButtonA, "$s_common_confirm"),
        RoomPickPart.Close => new(ButtonA, "$s_common_cancel"),
        _ => null,
    };

    Face RowFace(int row)
    {
        var r = win.Model.Rows[row];
        // The line is as long as its row, whatever the box's own field is.
        rowRoom ??= Field(CheckBox, TextField).Rect is var own ? new Rect2(own.Position + new Vector2(TextIn, 0), new Vector2((float)RoomPickWindow.Rows.W - own.Position.X - TextIn, own.Size.Y)) : default;
        return new(CheckBox, r.Text) { Selected = win.Model.IsTicked(row), Room = rowRoom, Off = new Vector2(0, BoxLift), Color = r.Open ? null : blocked };
    }
}

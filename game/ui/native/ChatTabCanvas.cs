using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The settings of a chat tab drawn natively: the picture of <see cref="ChatTabWindow"/>.</summary>
public sealed partial class ChatTabCanvas : PlacedCanvas
{
    public const string Movie = "uitalkpanelsettingdialog";
    const string Dialog = "talkPanelSetting_Dialog", Menu = "m_settingMenu", Bar = "export_scroll", Check = "export_checkboxt_black", Radio = "export_radio", Gauge = "export_slider_gauge", Thumb = "export_btn_spread",
        Line = "export_line_dialog", ApplyButton = "export_btn_type_a_apply", Field = "export_input_text",
        NameText = "m_nameTab", LookText = "m_nameDefault", AlphaText = "m_nameTransparent", FontText = "m_nameFontsize", DamageText = "m_nameDamage";
    static readonly StringName NodeName = "ChatTabCanvas";
    /// <summary>The line between the groups, drawn 30 wide.</summary>
    static readonly Transform2D LineSize = Scaled(ChatTabWindow.ListWide / 30, 1);
    static readonly Vector2 AlphaTrack = At(ChatTabWindow.AlphaTrack, 8.6), FontTrack = At(ChatTabWindow.FontTrack, 8.6);

    readonly ChatTabWindow win;
    readonly ChatTabView view;

    public ChatTabCanvas(ChatTabWindowHost host, UiAssets assets, NativeWindowArt art, Func<string, Texture2D> image, Action<string> missing)
        : base(Movie, host, host.Window, assets, art, image, missing)
    {
        (win, view) = (host.Window, host.Window.View);
        Name = NodeName;
    }

    static NativePicture Labels(NativePictures p) =>
        p.Part(Dialog, "labels", static (n, _) => n is NameText or LookText or AlphaText or FontText or DamageText, 0, Transform2D.Identity, within: Menu);

    public static void Ask(NativePictures p)
    {
        AskCommon(p, Bar, EmoteWindow.BarWide, ChatTabWindow.BarHigh - 2 * EmoteWindow.Arrow);
        Frame(p, Dialog);
        Labels(p);
        p.Get(Line, 0, LineSize);
        foreach (string s in new[] { Check, Radio, Thumb, ApplyButton, ButtonA }) Rests(p, s);
        AskStretched(p, Field, ChatTabWindow.FieldWide / EntryWide);
        p.Fitted(Gauge, "track", 0, AlphaTrack);
        p.Fitted(Gauge, "track", 0, FontTrack);
        p.Fitted(Gauge, "m_statusBar", 0, At(6.8, 6));
        SliderBubble.Ask(p);
    }

    protected override string BarOf(int list) => Bar;
    protected override bool BarStays(int list) => true;
    protected override string EntrySymbol => Field;

    protected override void DrawGround(DrawLayer back, DrawLayer front)
    {
        var frame = Frame(pics, Dialog);
        DrawPicture(back, frame, Vector2.Zero);
        foreach (var t in frame.Texts) if (string.IsNullOrEmpty(t.Name)) DrawText(back, t, assets.Str(ChatTabView.TitleLabel), Vector2.Zero);
        string name = assets.Str(ChatTabView.NameLabel);
        var label = Named(Labels(pics), NameText);
        DrawText(back, label, name, Vector2.Zero);
        win.SetLabelWidth(DrawnWidth(label, name));
        DrawPicture(back, pics.Get(Line, 0, LineSize), At(ChatTabWindow.Left, ChatTabWindow.MenuY + 39));
    }

    protected override void DrawRow(int list, int row, RowView v)
    {
        var (kind, s) = win.RowAt(row);
        switch (kind)
        {
            case ChatTabRow.Look: Label(LookText, ChatTabView.LookLabel); break;
            case ChatTabRow.Damage: Label(DamageText, ChatTabView.DamageLabel); break;
            case ChatTabRow.Alpha: Label(AlphaText, ChatTabView.AlphaLabel); Slider(view.AlphaShare, AlphaTrack); break;
            case ChatTabRow.Font: Label(FontText, ChatTabView.FontLabel); Slider(view.FontShare, FontTrack); break;
            case ChatTabRow.Switch when ChatTabView.LineOf(s).Depth == 0: DrawPicture(v.Under, pics.Get(Line, 0, LineSize), Vector2.Zero); break;
        }

        void Label(string field, string key)
        {
            var t = Named(Labels(pics), field);
            // the fields are placed in the whole window
            DrawText(v.Under, t, assets.Str(key), At(-ChatTabWindow.Left, -ChatTabWindow.ListY - win.List.Top(row)));
        }
        void Slider(double share, Vector2 track)
        {
            var at = At(ChatTabWindow.SliderX, 29);
            DrawPicture(v.Under, pics.Fitted(Gauge, "track", 0, track), at + At(ChatTabWindow.TrackIn, 5.7));
            DrawPicture(v.Under, pics.Fitted(Gauge, "m_statusBar", 0, At(ChatTabWindow.LitTo(share, track.X), 6)), at + At(3, 7));
        }
    }

    // ---- the words over a held slider

    SliderBubble bubble;
    protected override void Make() { base.Make(); bubble = new(this, pics, Fps); }
    protected override bool Moves => bubble.Moves || base.Moves;
    protected override void Move(double delta) { base.Move(delta); bubble.Move(delta); }
    protected override void FillMore(PlacedMarks m)
    {
        if (win.Held is not { } held) { bubble.Hide(); return; }
        bubble.Show(held.Slider, held.Value, held.Middle, held.Top);
        if (bubble.Moves) Wake();
    }

    /// <summary>A held slider looks held wherever the mouse goes.</summary>
    string HeldState(ChatTabSpot slider) => win.Pressed.Part == (int)slider ? "down" : null;

    static readonly Rect2 checkRoom = Box(27, 1, 293, 26), radioRoom = Box(25, 1, 293, 26);

    protected override Face? FaceOf(in Place p)
    {
        switch ((ChatTabSpot)p.Part)
        {
            case ChatTabSpot.Close: return new(Exit);
            case ChatTabSpot.Alpha: return new(Thumb) { Off = At(ChatTabWindow.ThumbAt(view.AlphaShare, ChatTabWindow.AlphaTrack), 0), State = HeldState(ChatTabSpot.Alpha) };
            case ChatTabSpot.Font: return new(Thumb) { Off = At(ChatTabWindow.ThumbAt(view.FontShare, ChatTabWindow.FontTrack), 0), State = HeldState(ChatTabSpot.Font) };
            case ChatTabSpot.ShowDamage: return new(Radio, ChatTabView.ShowLabel) { Selected = view.ShowsDamage, Room = radioRoom };
            case ChatTabSpot.HideDamage: return new(Radio, ChatTabView.HideLabel) { Selected = !view.ShowsDamage, Room = radioRoom };
            case ChatTabSpot.Entire: return new(Check, ChatTabView.EntireLabel) { Selected = view.Entire, Room = checkRoom, Off = At(0, ChatTabWindow.CheckUp) };
            case ChatTabSpot.Switch:
                var line = ChatTabView.LineOf((ChatSwitch)p.Index);
                return new(Check, line.Label) { Selected = view.On((ChatSwitch)p.Index), Room = checkRoom, Off = At(0, ChatTabWindow.CheckUp) };
            case ChatTabSpot.Apply: return new(ApplyButton, ChatTabView.ApplyLabel);
            case ChatTabSpot.Accept: return new(ButtonA, ChatTabView.OkLabel);
            default: return null;
        }
    }
}

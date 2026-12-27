using System.Collections.Concurrent;
using System.Globalization;
using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The first page of the pet window.</summary>
public sealed partial class PetSystemCanvas
{
    const string Info = "uipetsystemdialog_petinfo", Basic = "uipetsystemdialog_basic", Preview = "uipetsystemdialog_preview", Values = "uipetsystemdialog_option",
        Skills = "uipetsystemdialog_skill", Row = "uipetsystemdialog_renderer", RowIconGround = "uipetsystemdialog_skillslot", RowButton = "uipetsystemdialog_btn_opt_pet",
        Inventory = "uipetsystemdialog_inventory", NoBag = "uipetsystemdialog_bg", Way = "uipetsystemdialog_gaugebar", Grade = "PetGrade", NameButton = "export_btn_type_d_a", Written = "m_textField", EmptySign = "m_slotBg";
    /// <summary>The page's frames without a pet and with one; the last frame of the exp bar.</summary>
    const int Alone = 0, Along = 10, Full = 59;
    const double NameWide = 74, NameHigh = 29;
    static readonly Func<string, string, bool> petHints = static (n, _) => n is "m_mouseBg" or "m_mouseRClick" or "m_mouseWheel";

    static NativePicture PageOf(NativePictures p, int frame) => p.Part(Info, "ground", words, frame, Transform2D.Identity);
    static NativePicture Part(NativePictures p, string symbol, int frame = 0) => p.Part(symbol, "ground", bare, frame, Transform2D.Identity);
    static NativePicture Back(NativePictures p, int grade) => p.Part(Preview, "ground", words, PreviewFrame(grade), Transform2D.Identity);
    static NativePicture Text(NativePictures p, string symbol, string field, int frame = 0) => p.Part(symbol, field, Fields(field), frame, Transform2D.Identity);
    /// <summary>The own window and the other player's ask for their pictures at the same time, on two threads.</summary>
    static readonly ConcurrentDictionary<string, Func<string, string, bool>> fields = new();
    static Func<string, string, bool> Fields(string field) => fields.GetOrAdd(field, static f => (n, _) => n == f);

    static void AskInfo(NativePictures p)
    {
        PageOf(p, Alone); PageOf(p, Along); Part(p, Dialog);
        foreach (string s in new[] { Basic, Values, Skills, Row, Inventory, NoBag, RowIconGround }) Part(p, s);
        Text(p, Basic, EmptySign); Text(p, Basic, "m_name"); Text(p, Basic, "m_level"); Text(p, Values, Written); Text(p, Row, "m_name"); Text(p, Inventory, "m_slotUseCount"); Text(p, NoBag, TextField); Text(p, Way, Written);
        for (int i = 0; i < 7; i++) Back(p, i);
        p.Part(Preview, "hints", petHints, 0, Transform2D.Identity);
        for (int i = 0; i < 6; i++) p.Get(Grade, p.FrameOf(Grade, "_" + i.ToString(CultureInfo.InvariantCulture)));
        for (int i = 0; i <= Full; i++) Part(p, Way, i);
        Rests(p, RowButton);
        AskStretched(p, NameButton, PetSystemWindow.RenameWidth / NameWide, PetSystemWindow.RenameHeight / NameHigh);
    }

    /// <summary>The frame of the ground behind the pet: that of the grade, without a pet the plain one.</summary>
    static int PreviewFrame(int grade) => grade < 2 ? 0 : 10 * (grade - 1) - 1;

    void Words(DrawLayer l, NativePicture p, Vector2 at)
    {
        foreach (var t in p.Texts) if (t.Name is null or "" or TextField) DrawWrapped(l, t, assets.Str(t.Initial), at, whole: true);
    }

    void Whole(DrawLayer l, NativePicture p, Vector2 at) { DrawPicture(l, p, at); Words(l, p, at); }

    void DrawInfo(DrawLayer back, DrawLayer front)
    {
        var info = view.Info;
        Whole(back, PageOf(pics, info.Has ? Along : Alone), Vector2.Zero);
        DrawPetGround(back);
        var basic = pics.PlaceOf(Info, "m_basic") ?? At(22, 114);
        Whole(back, Part(pics, Basic), basic);
        GroundSlot(At(PetSystemWindow.SlotX, PetSystemWindow.SlotY), PetSystemWindow.SlotSize, view, info.Slot?.Slot);
        var bar = basic + (pics.PlaceOf(Basic, "m_expBar") ?? At(0, 103));
        DrawPicture(back, Part(pics, Way, info.Top ? Full : Math.Clamp((int)Math.Round(info.ExpPart * Full), 0, Full)), bar);
        if (!info.Has) { DrawPicture(front, Text(pics, Basic, EmptySign), basic); return; }
        DrawRich(back, Named(Text(pics, Basic, "m_name"), "m_name"), info.Name, basic, shrinks: true);
        DrawGrade(back, info, basic + (pics.PlaceOf(Basic, "m_rank") ?? At(83, 67)));
        DrawText(back, Named(Text(pics, Way, Written), Written), info.ExpText, bar);
        Whole(back, Part(pics, Values), At(333, 124));
        Whole(back, Part(pics, Skills), At(609, 120));
        if (!info.HasBag)
        {
            Whole(back, Part(pics, NoBag), At(350, 443));
            DrawWrapped(back, Named(Text(pics, NoBag, TextField), TextField), info.NoBag, At(350, 443), whole: true);
            return;
        }
        Whole(back, Part(pics, Inventory), At(311, 419));
        DrawText(back, Named(Text(pics, Inventory, "m_slotUseCount"), "m_slotUseCount"), info.Count, At(311, 419));
    }

    /// <summary>The sign beside the slot: the grade of the pet with the level of a pet that fights.</summary>
    void DrawGrade(DrawLayer l, PetInfoLook info, Vector2 at)
    {
        var p = pics.Get(Grade, pics.FrameOf(Grade, "_" + info.Rank.ToString(CultureInfo.InvariantCulture)));
        DrawPicture(l, p, at);
        if (p.Texts.Count > 0 && info.Level.Length > 0) DrawText(l, p.Texts[0], info.Level, at);
    }

    Face? InfoFace(in Place p) => (PetSpot)p.Part switch
    {
        PetSpot.Rename => new(NameButton, view.Info.RenameLabel) { Wide = NameWide, High = NameHigh },
        PetSpot.Talent => new(RowButton),
        _ => null,
    };

    void InfoRow(int list, int index, RowView v)
    {
        switch (list)
        {
            case 0:
                var t = Named(Text(pics, Values, Written), Written);
                t = t with { Style = t.Style.Wrapped() };
                var block = BlockOf(t, view.Info.Options);
                float high = block.Height + 4;
                var top = -t.Rect.Position;
                // the word for a pet without values stands in the middle of the list, each of its lines too
                if (view.Info.Bare)
                {
                    float room = Math.Max(high, (float)PetSystemWindow.OptionHeight);
                    DrawLaid(v.Over, Taller(t, high - t.Rect.Size.Y), block, top + new Vector2(0, (room - high) / 2), align: HorizontalAlignment.Center);
                    high = room;
                }
                else DrawBlock(v.Over, Taller(t, high - t.Rect.Size.Y), block, top);
                win.SetOptions(high);
                break;
            case 1 when index < view.Info.Talents.Count:
                var talent = view.Info.Talents[index];
                DrawPicture(v.Under, Part(pics, Row), Vector2.Zero);
                var at = pics.PlaceOf(Row, "m_image") ?? At(12, 9);
                const float Wide = (float)PetSystemWindow.TalentStretch;
                at.X *= Wide;
                DrawPicture(v.Under, Part(pics, RowIconGround), at);
                RowIcon(v, new Rect2(at, At(60 * Wide, 60)), talent.Icon, null);
                // the text brings a colour of its own that the movie does not show, but its lines stand as those of a text with markup
                var name = Named(Text(pics, Row, "m_name"), "m_name");
                var stretch = new Vector2(Wide, 1);
                name = name with { Rect = new Rect2(name.Rect.Position * stretch, name.Rect.Size * stretch), Scale = name.Scale * stretch };
                string said = assets.Str(talent.Name), words = Ms2.Ui.Phone.PhoneMarkup.Text(said);
                if (words == said) DrawText(v.Over, name, words, Vector2.Zero); else DrawRich(v.Over, name, Plain(words), Vector2.Zero, shrinks: true);
                break;
            case 2: RowCells(v, view.Info.Bag, index, PetSystemWindow.BagInRow); break;
        }
    }
}

using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The page of the pet window that changes talents.</summary>
public sealed partial class PetSystemCanvas
{
    const string Remake = "uipetsystemdialog_petremakeoption", RemakeCards = "uipetsystemdialog_petremakeoption_card", RemakeFood = "uipetsystemdialog_petremakeoption_ingredient",
        RemakeBoard = "uipetsystemdialog_petremakeoption_board", RemakeStat = "uipetsystemdialog_petremakeoption_curstat", RemakeChoice = "uipetsystemdialog_petremakeoption_resultstat",
        PriceSlot = "uipetsystemdialog_slot_ingredient", LockButton = "uipetsystemdialog_btn_unlock", FoodLine = "m_optionLockIngredientLine";
    /// <summary>The frames of the board: a pet picked, the old and new talents side by side, and the ones that were chosen.</summary>
    const int RemakePicked = 29, RemakeResult = 44, RemakeChosen = 55;
    const string RemakeLight = RemakeBoard + "/m_eff1";
    static readonly Vector2 remakeBoard = new(57, 221);
    static readonly string[] remakeTexts = ["m_itemName", "m_remakeCount"];

    static void AskRemake(NativePictures p)
    {
        AskCommon(p, DarkBar, PetSystemWindow.DarkWide, PetSystemWindow.PetsBarHeight - 2 * PetSystemWindow.DarkArrow, PetSystemWindow.LocksBarHeight - 2 * PetSystemWindow.DarkArrow);
        foreach (string s in new[] { Remake, RemakeCards, RemakeFood, RemakeBoard, RemakeStat, PriceSlot }) Part(p, s);
        Part(p, RemakeBoard, RemakeResult); Text(p, Remake, FoodLine);
        foreach (string s in remakeTexts) { Text(p, RemakeBoard, s, RemakePicked); Text(p, RemakeBoard, s, RemakeChosen); }
        if (p.PlaceAt(RemakeBoard, "m_remakeFee", RemakePicked) != null) Text(p, RemakeBoard, "m_remakeFee", RemakePicked);   // the global version has no fee
        Text(p, RemakeBoard, "m_saleDesc", RemakePicked);
        Text(p, RemakeStat, "m_stat"); Text(p, RemakeStat, "m_title");
        Text(p, PriceSlot, "m_count"); Text(p, RemakeChoice, "textField");
        AskOver(p, RemakeChoice, ChoiceRing);
        Rests(p, LockButton);
    }

    void DrawRemake(DrawLayer back)
    {
        var r = view.Remake;
        Whole(back, Part(pics, Remake), Vector2.Zero);
        Whole(back, Part(pics, RemakeCards), At(566, 128));
        if (r.HasFood)
        {
            DrawPicture(back, Text(pics, Remake, FoodLine), Vector2.Zero);
            Whole(back, Part(pics, RemakeFood), At(566, 445.8));
        }
        var (x, y) = win.RemakeTargetAt;
        Hold(back, x, y);
        GroundSlot(At(x, y), PetSystemWindow.SlotSize, view, r.Target?.Slot);
        if (r.Phase == PetRemakeLook.Nothing) { Whole(back, Part(pics, RemakeBoard), remakeBoard); return; }
        Line(back, "m_itemName", r.Name);
        Line(back, "m_remakeCount", r.Count);
        if (r.Phase == PetRemakeLook.Choosing) { Whole(back, Part(pics, RemakeBoard, RemakeResult), remakeBoard); return; }
        if (r.Phase == PetRemakeLook.Picked)
        {
            for (int i = 0; i < r.Price.Count; i++)
            {
                var at = At(PetSystemWindow.PriceX + i * PetSystemWindow.PriceStep, PetSystemWindow.PriceY);
                var slot = at - (pics.PlaceOf(PriceSlot, "m_iconLayer") ?? Vector2.Zero);
                DrawPicture(back, Part(pics, PriceSlot), slot);
                if (r.Price[i].Item.Slot is { } item) GroundSlot(at, PetSystemWindow.SlotSize, view, item, bare: true);
                DrawRich(back, Named(Text(pics, PriceSlot, "m_count"), "m_count"), r.Price[i].Count, slot, shrinks: true);
            }
            Line(back, "m_remakeFee", r.Fee);
            Line(back, "m_saleDesc", r.Sale);
        }
        var stat = remakeBoard + (pics.PlaceAt(RemakeBoard, "m_currentOption", BoardFrame)?.At.Origin ?? Vector2.Zero);
        DrawPicture(back, Part(pics, RemakeStat), stat);
        DrawText(back, Named(Text(pics, RemakeStat, "m_title"), "m_title"), assets.Str(r.Phase == PetRemakeLook.Chosen ? "$s_petsystem_remakeoption_final_randomoption" : "$s_petsystem_remakeoption_cur_randomoption"), stat);
        var values = Named(Text(pics, RemakeStat, "m_stat"), "m_stat");
        var (first, step) = DrawLines(back, values, r.Options, Math.Max(1, r.OptionCount), stat);
        win.TalentsDrawn(stat.Y + values.Rect.Position.Y + first, LargeText ? step : 0);
    }

    int BoardFrame => view.Remake.Phase == PetRemakeLook.Chosen ? RemakeChosen : RemakePicked;

    void Line(DrawLayer l, string part, string text)
    {
        if (text.Length == 0) return;
        foreach (var t in Text(pics, RemakeBoard, part, BoardFrame).Texts) DrawRich(l, t.Inside, text, remakeBoard, shrinks: true);
    }

    /// <summary>The talents to choose between, over the two buttons.</summary>
    DrawLayer choices;
    void DrawChoices()
    {
        choices.Clear();
        var r = view.Remake;
        if (win.Page != PetRemakeOptionPage.Frame || r.Phase != PetRemakeLook.Choosing) return;
        var t = Named(Text(pics, RemakeChoice, "textField"), "textField");
        DrawRich(choices, t, r.Options, At(PetSystemWindow.ChoiceX, PetSystemWindow.OldY), shrinks: true);
        DrawRich(choices, t, r.NewOptions, At(PetSystemWindow.ChoiceX, PetSystemWindow.NewY), shrinks: true);
    }

    void RemakeRow(int list, int row, RowView v)
    {
        var r = view.Remake;
        bool cards = list == PetSystemWindow.CardList;
        RowCells(v, cards ? r.Cards : r.Food, row, PetSystemWindow.CardsInRow, bare: true);
        MarkCell(v, cards ? r.Mark : r.FoodMark, row);
    }

    /// <summary>The ring and the dot of a choice, over the light of the whole button.</summary>
    const int ChoiceRing = 6;

    Face? RemakeFace(in Place p) => (PetSpot)p.Part switch
    {
        PetSpot.Submit => new(Submit, view.Remake.Button),
        PetSpot.Lock => new(LockButton) { Selected = view.Locks.Contains(p.Index) },
        PetSpot.Choice => new(RemakeChoice) { Selected = view.Choice == p.Index, Over = ChoiceRing },
        _ => null,
    };
}

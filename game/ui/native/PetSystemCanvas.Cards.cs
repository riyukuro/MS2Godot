using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui.Native;

/// <summary>The pages of the pet window that use up pets and items: fusion and evolution.</summary>
public sealed partial class PetSystemCanvas
{
    const string Compose = "uipetsystemdialog_petcompose", ComposeCards = "uipetsystemdialog_petcard", ComposeFood = "uipetsystemdialog_petingredient", ComposeBoard = "uipetsystemdialog_petenchant",
        Evolve = "uipetsystemdialog_petevolution", EvolveCards = "uipetsystemdialog_petevolution_card", EvolveFood = "uipetsystemdialog_petevolution_ingredient", EvolveBoard = "uipetsystemdialog_petevolution_enchant",
        Level = "uipetsystemdiaog_level_gaugebar", Chosen = "uipetsystemdialog_slot/m_selected", Holder = "uipetsystemdialog_selectslot", Submit = "export_btn_type_b_168_54", DarkBar = "export_scroll_dark";
    /// <summary>The frames of a board: no pet picked, one picked, and the evolved pet alone.</summary>
    const int BoardAlone = 0, ComposeChosen = 100, EvolveChosen = 136, EvolveDone = 137;
    static readonly Vector2 board = new(18, 100);
    static readonly Func<string, string, bool> gauge = static (n, _) => n is not ("m_textField" or "m_eff"), spark = static (n, _) => n == "m_eff";
    static readonly string[] composeTexts = ["m_itemName", "m_bonus", "m_sale", "m_cost"], evolveTexts = ["m_itemName", "m_itemName2", "m_resultMsg", "m_evolutionMsg", "m_cost"];

    static NativePicture Filling(NativePictures p, int frame) => p.Part(Level, "bar", gauge, frame, Transform2D.Identity);

    /// <summary>The light where the filled part ends. It glitters in the movie without end; it stands here, so an open window draws nothing.</summary>
    static NativePicture Spark(NativePictures p) => p.Part(Level, "spark", spark, 0, Transform2D.Identity);
    /// <summary>How much further the bar is filled with each of its frames.</summary>
    const float FillStep = 6.255f;

    static void AskCards(NativePictures p)
    {
        AskCommon(p, DarkBar, PetSystemWindow.DarkWide, PetSystemWindow.WorkBarHeight - 2 * PetSystemWindow.DarkArrow);
        foreach (string s in new[] { Compose, ComposeCards, ComposeFood, Evolve, EvolveCards, EvolveFood, Holder }) Part(p, s);
        Part(p, ComposeBoard); Part(p, ComposeBoard, ComposeChosen);
        Part(p, EvolveBoard); Part(p, EvolveBoard, EvolveChosen); Part(p, EvolveBoard, EvolveDone);
        foreach (string s in composeTexts) Text(p, ComposeBoard, s, ComposeChosen);
        Text(p, ComposeBoard, "m_successMsg", ComposeSaying);
        foreach (string s in evolveTexts) Text(p, EvolveBoard, s, EvolveChosen);
        Text(p, EvolveBoard, "m_slotBg", EvolveChosen);
        Text(p, Level, Written);
        for (int i = 0; i <= Full; i++) Filling(p, i);
        Spark(p);
        p.Get(Chosen, ChosenStill); Glow(p);
        Rests(p, Submit);
        p.Sweep(Success, added: true);
    }

    // ---- the ground

    void DrawCards(DrawLayer back)
    {
        var w = view.Work;
        bool evolving = win.Page == PetEvolutionPage.Frame;
        Whole(back, Part(pics, evolving ? Evolve : Compose), Vector2.Zero);
        Whole(back, Part(pics, evolving ? EvolveCards : ComposeCards), At(566, 128));
        Whole(back, Part(pics, evolving ? EvolveFood : ComposeFood), At(566, 391));
        if (w.Target == null)
        {
            Whole(back, Part(pics, evolving ? EvolveBoard : ComposeBoard), board);
            Hold(back, PetSystemWindow.AloneX, PetSystemWindow.AloneY);
            GroundSlot(At(PetSystemWindow.AloneX, PetSystemWindow.AloneY), PetSystemWindow.SlotSize, view, null);
            return;
        }
        var (x, y) = win.TargetAt;
        Hold(back, x, y);
        GroundSlot(At(x, y), PetSystemWindow.SlotSize, view, w.Target.Slot);
        if (evolving) DrawEvolution(back, w); else DrawFusion(back, w);
        if (w.Done) return;
        var (px, py) = PetSystemWindow.PutAt(win.Page);
        for (int i = 0; i < w.Put.Count; i++)
            if (w.Put[i].Slot != null) GroundSlot(At(px + i % PetSystemWindow.PutInRow * PetSystemWindow.CellStep, py + i / PetSystemWindow.PutInRow * PetSystemWindow.CellStep), PetSystemWindow.SlotSize, view, w.Put[i].Slot);
    }

    /// <summary>The golden holder around a slot of the window.</summary>
    void Hold(DrawLayer l, double x, double y)
    {
        var at = At(x, y) - (pics.PlaceOf(Holder, "m_slot") ?? Vector2.Zero);
        DrawPicture(l, Part(pics, Holder), at);
        DrawPicture(l, Glow(pics), at);
    }
    /// <summary>The glow of the holder comes and goes in the movie without end; it stands here, so an open window draws nothing.</summary>
    static NativePicture Glow(NativePictures p) => p.Part(Holder, "glow", static (n, _) => n == "eff2", GlowStill, Transform2D.Identity);
    const int GlowStill = 20;

    void DrawFusion(DrawLayer back, PetWorkLook w)
    {
        DrawPicture(back, Part(pics, ComposeBoard, ComposeChosen), board);
        Say(back, ComposeBoard, "m_itemName", ComposeChosen, w.Name);
        Say(back, ComposeBoard, "m_bonus", ComposeChosen, w.Note);
        Say(back, ComposeBoard, "m_sale", ComposeChosen, w.Sale);
        Say(back, ComposeBoard, "m_cost", ComposeChosen, w.Cost);
        DrawLevel(back, w, board + (pics.PlaceAt(ComposeBoard, "m_expBar", ComposeChosen)?.At.Origin ?? Vector2.Zero));
    }

    void DrawEvolution(DrawLayer back, PetWorkLook w)
    {
        int frame = w.Done ? EvolveDone : EvolveChosen;
        if (!w.Done)
        {
            DrawPicture(back, Part(pics, EvolveBoard, EvolveChosen), board);
            DrawPicture(back, Text(pics, EvolveBoard, "m_slotBg", EvolveChosen), board);
            DrawPicture(back, Text(pics, EvolveBoard, "m_cost", EvolveChosen), board);
            Hold(back, PetSystemWindow.AfterX, PetSystemWindow.TurnY);
            if (w.Result?.Slot != null) GroundSlot(At(PetSystemWindow.AfterX, PetSystemWindow.TurnY), PetSystemWindow.SlotSize, view, w.Result.Slot);
            Say(back, EvolveBoard, "m_itemName", EvolveChosen, w.Name);
            Say(back, EvolveBoard, "m_itemName2", EvolveChosen, w.ResultName);
            Say(back, EvolveBoard, "m_resultMsg", EvolveChosen, w.Note);
            Say(back, EvolveBoard, "m_cost", EvolveChosen, w.Cost);
        }
        Say(back, EvolveBoard, "m_evolutionMsg", EvolveChosen, w.Message);
        DrawLevel(back, w, board + (pics.PlaceAt(EvolveBoard, "m_pointBar", frame)?.At.Origin ?? Vector2.Zero));
    }

    /// <summary>The texts of a named part of a board: its field shows <paramref name="text"/>, the word beside it itself. A price
    /// makes room for a word that is longer than the movie's place for it.</summary>
    void Say(DrawLayer l, string symbol, string part, int frame, string text)
    {
        const float Between = 4;
        bool price = part == "m_cost";
        float wordEnd = float.MinValue;
        var texts = Text(pics, symbol, part, frame).Texts;
        foreach (var t in texts)
            if (t.Name is null or "")
            {
                string word = assets.Str(t.Initial);
                DrawText(l, t.Inside, word, board);
                wordEnd = Math.Max(wordEnd, t.Inside.Rect.Position.X + Math.Min(TextWidth(t.Inside, word), t.Inside.Rect.Size.X));
            }
        foreach (var t in texts)
            if (t.Name is not (null or ""))
            {
                // a price ends at the right edge of its field
                float right = price ? Math.Max(0, wordEnd + Between - (t.Inside.Rect.End.X - 2 - BlockOf(t.Inside, text).Width)) : 0;
                DrawRich(l, t.Inside, text, board + new Vector2(right, 0), shrinks: !price);
            }
    }

    void DrawLevel(DrawLayer l, PetWorkLook w, Vector2 at)
    {
        int filled = w.Full ? Full : Math.Clamp((int)Math.Round(w.Part * Full), 0, Full);
        DrawPicture(l, Filling(pics, filled), at);
        if (!w.Full) DrawPicture(l, Spark(pics), at + new Vector2(filled * FillStep, 0));
        DrawText(l, Named(Text(pics, Level, Written), Written), w.Full ? "MAX" : w.BarText, at);
    }

    // ---- the lists

    void CardRow(int list, int row, RowView v)
    {
        var w = view.Work;
        bool cards = list == PetSystemWindow.CardList;
        RowCells(v, cards ? w.Cards : w.Food, row, PetSystemWindow.CardsInRow, bare: true);
        if (cards) MarkCell(v, w.Mark, row);
    }

    /// <summary>The frame of the clip where it stands around the slot.</summary>
    const int ChosenStill = 13;
    /// <summary>The frame around the picked one of a list.</summary>
    void MarkCell(RowView v, int mark, int row)
    {
        if (mark < 0 || mark / PetSystemWindow.CardsInRow != row) return;
        var at = At(mark % PetSystemWindow.CardsInRow * PetSystemWindow.CellStep, 0) + (pics.PlaceOf("uipetsystemdialog_slot", "m_selected") ?? Vector2.Zero);
        DrawPicture(v.Over, pics.Get(Chosen, ChosenStill), at);
    }

    Face? CardFace(in Place p) => (PetSpot)p.Part == PetSpot.Submit
        ? new(Submit, win.Page == PetEvolutionPage.Frame ? "$s_petsystem_evolution_button" : "$s_petsystem_compose_button") : null;

    // ---- what came of a request: the light over the pet and the words, which go again

    const string Success = ComposeBoard + "/m_eff1";
    DrawLayer light, words2;
    int lightFrame = -1, saidDrawn;

    protected override void Make()
    {
        base.Make();
        choices = NewLayer();
        light = NewLayer(true);
        words2 = NewLayer();
    }

    protected override void FillOwn(PlacedMarks own)
    {
        if ((own & PlacedMarks.Own) != 0) ShowSaying();
    }

    void ShowSaying()
    {
        double at = win.Saying;
        if (at < 0)
        {
            if (lightFrame < 0 && saidDrawn == 0) return;
            light.Clear(); words2.Clear();
            (lightFrame, saidDrawn) = (-1, 0);
            return;
        }
        if (saidDrawn != view.SaidNo)
        {
            saidDrawn = view.SaidNo;
            words2.Clear();
            if (win.Page == PetEvolutionPage.Frame) Say(words2, EvolveBoard, "m_evolutionMsg", EvolveChosen, view.Said);
            else if (win.Page == PetComposePage.Frame) Say(words2, ComposeBoard, "m_successMsg", ComposeSaying, view.Said);
        }
        float shown = (float)Math.Clamp((PetSystemWindow.SayingFor - at) / PetSystemWindow.SayingFade, 0, 1);
        RenderingServer.CanvasItemSetModulate(words2.Id, new Color(1, 1, 1, shown));
        bool talents = win.Page == PetRemakeOptionPage.Frame;
        var clip = pics.Sweep(talents ? RemakeLight : Success, added: true);
        int frame = (int)(at * clip.Fps);
        if (frame == lightFrame) return;
        lightFrame = frame;
        light.Clear();
        if (talents)
        {
            if (frame < clip.Frames) clip.DrawFrame(light, frame, remakeBoard + (pics.PlaceAt(RemakeBoard, "m_eff1", RemakeResult)?.At.Origin ?? Vector2.Zero));
            return;
        }
        var (x, y) = win.TargetAt;
        // the light belongs to the place of the picked pet over the slots
        var move = At(x - PetSystemWindow.ChosenX, y - PetSystemWindow.ChosenY);
        if (frame < clip.Frames) clip.DrawFrame(light, frame, board + move + (pics.PlaceAt(ComposeBoard, "m_eff1", ComposeLight)?.At.Origin ?? Vector2.Zero));
    }
    const int ComposeLight = 13, ComposeSaying = 50;
}

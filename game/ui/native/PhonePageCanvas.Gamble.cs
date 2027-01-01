using Godot;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui.Native;

/// <summary>The film of a talk's gamble on a phone's page (<see cref="PhoneGambleWindow"/>): the desktop window's own, larger.</summary>
sealed partial class PhonePageCanvas
{
    /// <summary>The least height of the letters of what came out, at the reference height, and how much larger than the film they may get.</summary>
    const double GambleLetters = 38;

    GambleArt gamble;
    internal GambleArt Gamble => gamble;
    /// <summary>The film's frame that is on the screen (checks).</summary>
    internal int GambleRan => gambleRan;
    DrawLayer gambleRoot;
    GambleView gambleView;
    IReadOnlyList<GambleResult> gambleShown;
    (double X, double Y, double Scale) gamblePlace;
    int gambleRan = -1;

    void DrawGamble(PhoneGambleWindow page, PhoneArea area, DrawLayer layer)
    {
        if (area != page.Box || gambleRoot != null) return;
        gambleView = page.View;
        gambleRoot = NewLayer(false, layer);
        gamble = new GambleArt(this, Clips, gambleView);
        PlaceGamble(page);
        gamble.Make(gambleRoot, Vector2.Zero);
        gambleShown = gambleView.Results;
        for (int i = 0; i < GambleArt.Slots; i++) DrawSlot(i);
    }

    void PlaceGamble(PhoneGambleWindow page)
    {
        var at = page.Place;
        if (at == gamblePlace) return;
        gamblePlace = at;
        float scale = (float)at.Scale;
        RenderingServer.CanvasItemSetTransform(gambleRoot.Id, new Transform2D(0, new Vector2(scale, scale), 0, new Vector2((float)at.X, (float)at.Y)));
        gamble.Enlarge(scale, page.M.S(GambleLetters));
    }

    void FillGamble(PhoneGambleWindow page)
    {
        if (gambleRoot == null) return;
        var was = gamblePlace;
        PlaceGamble(page);
        bool other = gambleShown != gambleView.Results;
        if (other || was != gamblePlace)
        {
            gambleShown = gambleView.Results;
            for (int i = 0; i < GambleArt.Slots; i++) DrawSlot(i);
            gamble.DrawResult();
        }
        else if (gambleRan == gambleView.Film.Ran) return;
        gambleRan = gambleView.Film.Ran;
        gamble.Step();
    }

    // the film runs on while nothing of the page changes
    protected override bool Moves => base.Moves || gamble != null && gambleRan != gambleView.Film.Ran;
    protected override void Move(double delta)
    {
        base.Move(delta);
        if (gamble == null || gambleRan == gambleView.Film.Ran) return;
        gambleRan = gambleView.Film.Ran;
        gamble.Step();
    }

    // the film's own slots; the page's go by their parts
    protected override BagSlotLook ShownLook(int shown)
    {
        if (gamble == null) return base.ShownLook(shown);
        members.Clear();
        look.Read(shown < gambleView.Results.Count && gambleView.Results[shown].Slot is { } slot && gambleView.Members(slot, members) ? members : null);
        return look;
    }

    protected override void DrawSlot(int shown)
    {
        if (gamble == null) base.DrawSlot(shown);
        else if (gamble.Slot(shown) is { } slot) DrawSlotLook(slot, shown, ShownLook(shown), false);
    }
}

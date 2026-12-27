using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>The bars of special fights drawn by the engine in place of their movies (a duel's, a target's shield, the field game's gauge),
/// and when a movie is shown instead: with the option "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    readonly DrawnLook scoreGaugeLook = new(Native.ScoreGaugeCanvas.Movie, Native.ScoreGaugeCanvas.Ask), duelBarLook = new(Native.DuelBarCanvas.Movie, Native.DuelBarCanvas.Ask),
        shieldBarLook = new(Native.ShieldBarCanvas.Movie, Native.ShieldBarCanvas.Ask);

    DrawnLook[] BarLooks => barLooks ??= [scoreGaugeLook, duelBarLook, shieldBarLook];
    DrawnLook[] barLooks;

    Action<string> BarBroken(DrawnLook look) => what =>
    {
        RefuseBoardArt(look, what);
        if (IsInsideTree()) ShowFightBars();
    };

    MovieDialog NewScoreGaugeView(ShadowExpeditionBossBarController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (BoardArt(scoreGaugeLook) is not { } art) return new MovieDialog(assets, c, menuModel, window);
        var m = new MovieDialog(assets, c, menuModel, window, native: NativeScoreGauge.NewHost(c));
        if (c.Native is { } part) m.View.AddNative(part.Root, () => new Native.ScoreGaugeCanvas(part, assets, art, m.View.ResolveImage, BarBroken(scoreGaugeLook)));
        return m;
    }

    /// <summary>The duel bar's pictures, null when the movie is shown. The npc's effects are drawn with the own buffs' pictures, so without
    /// those the bar is the movie's too.</summary>
    Native.NativeWindowArt DuelBarArt() => BuffArt() == null ? null : BoardArt(duelBarLook);

    MovieDialog NewDuelBarView(NpcDuelHpBarController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (DuelBarArt() is not { } art) return new MovieDialog(assets, c, hudModel, window);
        c.IconFont = Native.BuffStripCanvas.FontOf(buffArt.Pictures);
        var m = new MovieDialog(assets, c, hudModel, window, native: NativeDuelBar.NewHost(c));
        if (c.Native is not { } part) return m;
        m.View.AddNative(part.Root, () => new Native.DuelBarCanvas(part, assets, art, m.View.ResolveImage, BarBroken(duelBarLook)));
        m.View.AddNative(part.Strip.Root, () => new Native.BuffStripCanvas(part.Strip, assets, buffArt, m.View.ResolveImage, what =>
        {
            RefuseBuffArt(what);
            if (IsInsideTree()) ShowNativeParts();
        }));
        return m;
    }

    MovieDialog NewShieldBarView(LapenshardShieldBarController c)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        if (BoardArt(shieldBarLook) is not { } art) return new MovieDialog(assets, c, hudModel, window);
        var m = new MovieDialog(assets, c, hudModel, window, native: NativeShieldBar.NewHost(c));
        if (c.Native is { } part) m.View.AddNative(part.Root, () => new Native.ShieldBarCanvas(part, assets, art, m.View.ResolveImage, BarBroken(shieldBarLook)));
        return m;
    }

    /// <summary>The room of the gauge and the shield bar on a phone, empty without one, and its lowest pixel.</summary>
    Rect2 fightBarsBox;
    float fightBarsFoot => fightBarsBox.End.Y;

    /// <summary>On a phone the gauge and the shield bar hang under the boss's bar, which the table of places has; elsewhere they stand
    /// where the client has them. The movies' too: they would lie under the boss's bar.</summary>
    void PlaceFightBars()
    {
        var had = fightBarsBox;
        fightBarsBox = default;
        if (bossBarMovie == null && lapenshardBarMovie == null) return;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            bossBarMovie?.FitTo(null);
            lapenshardBarMovie?.FitTo(null);
            return;
        }
        if (PhoneWindows.Covers) { fightBarsBox = had; return; }      // hidden under the page: they come back where they were
        var screen = PhoneUi.ScreenOf(GetWindow());
        float left = screen.Left, right = screen.Width - screen.Right, over = 0;
        if (touchPlaced)
        {
            BesideMiddle(screen.Width * .5f, ref left, ref right);
            if (TouchPlaceBox(TouchHudPart.BossBar) is { Size.X: > 0f } boss) over = boss.End.Y;
        }
        Hang(bossBarMovie, NativeScoreGauge.Width, NativeScoreGauge.Height, NativeScoreGauge.Letters);
        Hang(lapenshardBarMovie, NativeShieldBar.Width, NativeShieldBar.Height, NativeShieldBar.Letters);
        // another bar or another size: what comes in a fight finds its place again
        if (had.Size.X > 0f && had != fightBarsBox) touchPlaceShown = 0;

        void Hang(MovieDialog m, double wide, double high, double letters)
        {
            if (m is not { Released: false } || m.Host?.Entity is not AsDisplayObject at) return;
            var place = FightBarPlace.Of(screen, Settings.TextSize / 100.0, m.PcPlace.Scale, over, left, right, wide, high, letters);
            double rest = at.y - ((m.Host.Controller?.PartHost as NativePartHost)?.Drop ?? 0);        // it opens and closes about its place
            m.FitTo(new FitPlace(place.Scale, place.X - (float)at.x * place.Scale, place.Y - (float)rest * place.Scale));
            var room = new Rect2(place.X, place.Y, (float)wide * place.Scale, place.Foot - place.Y);
            fightBarsBox = fightBarsBox.Size.X > 0f ? fightBarsBox.Merge(room) : room;
            over = place.Foot;
        }
    }

    /// <summary>Gives the bars that show to their canvases or back to their movies, by the option; a duel, a shield and the points go on.</summary>
    void ShowFightBars()
    {
        if (BossBarOpen && IsInstanceValid(bossBarMovie) && BoardArt(scoreGaugeLook) != null != (bossBar.PartHost != null))
            bossBarMovie = bossBarMovie.ReplacedBy(() => NewScoreGaugeView(bossBar));
        if (IsInstanceValid(duelBarMovie) && DuelBarArt() != null != (duelBar.PartHost != null))
            duelBarMovie = duelBarMovie.ReplacedBy(() => NewDuelBarView(duelBar));
        if (IsInstanceValid(lapenshardBarMovie) && BoardArt(shieldBarLook) != null != (lapenshardBar.PartHost != null))
            lapenshardBarMovie = lapenshardBarMovie.ReplacedBy(() => NewShieldBarView(lapenshardBar));
    }
}

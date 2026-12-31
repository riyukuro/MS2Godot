using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;
using Kind = Ms2.Ui.Hud.NativeSidePopup.Kind;
using Spot = Ms2.Ui.Hud.NativeSidePopup.Spot;

namespace Ms2Godot.Tests;

/// <summary>The npc talk at the side: on a phone clear of all the player holds and large enough for a finger, on a PC where the window's
/// size puts it, and in the other form at once when the option is switched. How it looks beside the movie is notice_look's.</summary>
public partial class FieldTalkDriver
{
    SidePopupTalkController SideTalk => (SidePopupTalkController)Get("sidePopup");
    MovieDialog SideDialog => (MovieDialog)Get("sidePopupMovie");

    SidePopupTalkParam SideParam(Kind kind, string text, int lasts = 60000, string type = "1") => new((int)kind, "", kind is Kind.Bottom or Kind.CutIn ? SideIcon(kind) : SidePopupTalkController.FieldWarIcon, lasts, "", "", text)
    {
        MapName = "Tria", MapTile = SideTalk.Model.Tables.CommonResource("WORLDMAP_TILE_PATH") + "02000001.png", Expire = "9000000", UserValue = "7",
        Extra = [("groom", "Groom"), ("bride", "Bride"), ("hall", "A hall"), ("date", "12/26"), ("npc", "Ruana"), ("weddingType", type)],
    };

    string SideIcon(Kind kind)
    {
        string folder = kind == Kind.CutIn ? "quest/cutin/" : "quest/portrait/";
        return ((UiAssets)Get("assets")).Packs.List("Resource/Image").Where(e => e.Contains(folder, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).Select(e => e[(e.LastIndexOf('/') + 1)..^4]).FirstOrDefault() ?? "";
    }

    /// <summary>A new dialog without a popup.</summary>
    void SideAnew() => typeof(HudScene).GetField("sidePopupMovie", Private)!.SetValue(hud,
        SideDialog.ReplacedBy(typeof(HudScene).GetMethod("NewSidePopup", Private, Type.EmptyTypes)!.CreateDelegate<Func<MovieDialog>>(hud)));

    static Rect2 SideBox(MovieDialog m, NativeSidePopup part, Spot spot) => part.Box(spot) is var b ? SideRoom(m, b.X, b.Y, b.W, b.H) : default;
    static Rect2 SideRoom(MovieDialog m, double x, double y, double w, double h)
    {
        var (x0, y0) = ((AsDisplayObject)m.Host.Entity).LocalToGlobal(x, y);
        return OnScreen(m, x0, y0, w, h);
    }

    /// <summary>The first-use help is not read yet while a talk stands in <paramref name="talk"/>: it shows, and takes a place the talk does not hold.</summary>
    async Task HelpBeside(string name, Rect2 talk)
    {
        Settings.TouchHelpRead = false;
        for (int i = 0; i < 12 && ((Rect2)Get("touchHelpBox")).Size.X <= 0; i++) await Seconds(.25);
        var help = (Rect2)Get("touchHelpBox");
        Settings.TouchHelpRead = true;
        Check(help.Size.X > 0, $"{name}: the first-use help does not show while the talk stands");
        Check(!help.Intersects(talk), $"{name}: the first-use help {help} lies over the talk {talk}");
    }

    async Task Side()
    {
        var c = SideTalk;
        c.ServerTime = () => 1000;
        int entered = 0, listed = 0;
        c.EnterFieldWar = () => entered++;
        c.ToggleWeddingHallList = () => listed++;
        Mode(false);
        if (SideDialog == null) hud.GetType().GetMethod("LoadSidePopup", Private, Type.EmptyTypes)!.Invoke(hud, null);
        await Seconds(.5);
        const string Line = "This is a longer line that a quest may well send, with so many words in it that a row cannot hold them all.";
        foreach (var kind in Enum.GetValues<Kind>())
        {
            if (kind == Kind.Movie) continue;       // side_popup_video
            c.ShowPopup(SideParam(kind, kind == Kind.FieldWar ? "The skill is not ready yet." : Line));
            await Seconds(1.6);
            if (c.Native is not { } part || part.Shown(kind) == null) { Fail($"side {kind}: it does not show"); continue; }
            using (var all = await Shot()) Save(all, $"side-{kind}");
            if (kind == Kind.FieldWar)
                Check(CanvasOf<SidePopupCanvas>(SideDialog)?.WarSize(part.Shown(kind).Text) >= TextGrown * .99f, "side FieldWar: its line does not follow the text size");
            using (var alone = await Drawn(SideDialog))
            {
                var ink = Ink(alone);
                if (ink.Size.X == 0) Fail($"side {kind}: nothing is drawn");
                else Save(alone.GetRegion(ink), $"side-{kind}-alone");
                if (Phone && kind == Kind.CutIn)
                {
                    // the picture ends at its left and its lower side; standing free it fades out there
                    float hard = 0;
                    for (int y = ink.Position.Y; y < ink.End.Y; y++) hard = Math.Max(hard, Far(alone.GetPixel(ink.Position.X + 1, y)));
                    for (int x = ink.Position.X; x < ink.End.X; x++) hard = Math.Max(hard, Far(alone.GetPixel(x, ink.End.Y - 2)));
                    Check(hard < .5f, $"side CutIn: a cut edge shows ({hard:0.00})");
                    static float Far(Color c) => Math.Abs(c.R - Back.R) + Math.Abs(c.G - Back.G) + Math.Abs(c.B - Back.B);
                }
                if (Phone) Measure(kind, part, ink);
                Check(new Rect2(Vector2.Zero, GetViewport().GetVisibleRect().Size).Grow(1).Encloses(ink), $"side {kind}: {ink} leaves the screen");
                if (Phone && kind == Kind.Talk) await HelpBeside("side Talk", TalkBox(kind, part));
            }
            if (kind is Kind.FieldWar or Kind.Wedding) await Press(kind, part);
            else { SideAnew(); await Seconds(.3); }
        }
        Check(entered == 1, $"side: the field war was entered {entered} times");
        await Switched(c);
        SideAnew();

        // where the talk stands, in the window's pixels
        Rect2 TalkBox(Kind kind, NativeSidePopup part)
        {
            var own = part.PhoneBox(kind);
            var (x, y, scale) = part.Seat(kind);
            return SideRoom(SideDialog, x + own.X * scale, y + own.Y * scale, own.W * scale, own.H * scale);
        }

        void Measure(Kind kind, NativeSidePopup part, Rect2I ink)
        {
            Check(part.Phone, $"side {kind}: it has not the form for fingers");
            float mm = Layout.PxPerMm;
            var box = TalkBox(kind, part);
            double unit = box.Size.X / part.PhoneBox(kind).W;
            Say($"side {kind} on a phone: {box}, drawn {ink}, letters {NativeSidePopup.LetterOf(kind) * unit / mm:0.0} mm");
            Clear($"side {kind}", box, Settings.TextSize >= 150 && Layout.Height < 800 ? [TouchHudPart.QuestStrip] : []);
            if (ink.Size.X > 0 && !box.Grow(3).Encloses(ink)) Fail($"side {kind}: {ink} is drawn over its room {box}");
        }

        async Task Press(Kind kind, NativeSidePopup part)
        {
            var (enter, fold, open) = kind == Kind.FieldWar ? (Spot.WarEnter, Spot.WarFold, Spot.WarOpen) : (Spot.WeddingEnter, Spot.WeddingFold, Spot.WeddingOpen);
            if (Phone)
                foreach (var spot in new[] { enter, fold })
                    Check(SideBox(SideDialog, part, spot).Size is var s && Mathf.Min(s.X, s.Y) >= 6.9f * Layout.PxPerMm, $"side {kind}: {spot} is only {SideBox(SideDialog, part, spot).Size / Layout.PxPerMm} mm");
            // twice at once: it is sent once; a machine too slow for that presses twice
            ulong first = Time.GetTicksMsec();
            await Tap(SideBox(SideDialog, part, enter).GetCenter());
            if (kind == Kind.FieldWar)
            {
                await Tap(SideBox(SideDialog, part, enter).GetCenter());
                if (Time.GetTicksMsec() - first >= NativeSidePopup.EntryPause) { Say($"side {kind}: the two presses were {Time.GetTicksMsec() - first} ms apart"); entered = Math.Min(entered, 1); }
            }
            await Tap(SideBox(SideDialog, part, fold).GetCenter());
            await Seconds(1.6);
            Check(part.Shown(kind) == null && part.FoldOf(kind) != null, $"side {kind}: it does not fold (shown {part.Shown(kind) != null}, button {part.FoldOf(kind) != null})");
            var button = SideBox(SideDialog, part, open);
            using (var all = await Shot()) Save(all, $"side-{kind}-folded");
            Say($"side {kind} folded: {button}");
            if (Phone)
            {
                Clear($"side {kind} folded", button.Intersection(GetViewport().GetVisibleRect()));
                Check(Mathf.Min(button.Size.X, button.Size.Y) >= 6.9f * Layout.PxPerMm, $"side {kind}: the button it folds into is only {button.Size / Layout.PxPerMm} mm");
                Check(button.Position.X >= Layout.InsetLeft - 2f, $"side {kind}: the button it folds into begins at {button.Position.X}, the camera's side ends at {Layout.InsetLeft}");
            }
            await Tap(button.GetCenter());
            await Seconds(1.2);
            Check(part.Shown(kind) != null, $"side {kind}: its button does not open it");
            SideAnew();
            await Seconds(.5);
        }
    }

    /// <summary>The option changed while a popup shows: it goes on in the other form, without being heard again.</summary>
    async Task Switched(SidePopupTalkController c)
    {
        int heard = 0;
        c.PlayVoice = _ => ++heard;
        c.ShowPopup(SideParam(Kind.Talk, "Some words.") with { Sound = "a" });
        await Seconds(1);
        Mode(true);
        await Seconds(1.5);
        Check(c.Native == null && SideDialog.Host.Entity is AsContainer { Children.Count: > 0 }, "side: the movie does not go on with the popup");
        Mode(false);
        await Seconds(1.5);
        Check(c.Native?.Shown(Kind.Talk) != null, "side: our popup does not go on");
        Check(heard == 1, $"side: its sound was heard {heard} times");
    }
}

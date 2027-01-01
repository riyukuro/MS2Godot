using Godot;
using Ms2.Avm2;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The badges of limited offers: ours beside the movie's, and on a phone.</summary>
public partial class FieldTalkDriver
{
    async Task Badges()
    {
        var model = (UiModel)Get("hudModel");
        foreach (bool classic in Phone ? new[] { false } : new[] { true, false })
        {
            Mode(classic);
            string form = classic ? "movie-" : "native-";
            var c = (AdPushDialogController)Call(hud, "EnsureAdPush");
            await Seconds(1);
            var movie = (MovieDialog)Get("adPushMovie");
            for (int i = 0; i < 3; i++) c.AddBundle(LimitedOffers.Of(model.Tables, 9001 + i), minimized: true);
            c.Refresh(AdPushDialogController.AllReadyFlags);
            await Seconds(1);
            await MenuOpen();
            Stand("three", movie, c);
            if (!classic) BesideTheWidgets(movie, c.Native);
            using (var shot = await Drawn(movie))
            {
                Save(shot, form + "badges-3");
                Check(Ink(shot).HasArea(), $"badges: they are drawn, ink {Ink(shot)}");
            }
            await MenuOpen();
            using (var shot = await Shot()) Save(shot, form + "badges-hud");
            foreach (var (name, x, y) in new[] { ("slot", 47, 62), ("button", 76, 13), ("title", 30, 13), ("time", 40, 104) })
            {
                await MenuOpen();
                var at = BadgeAt(movie, x, y);
                Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                await Seconds(.6);
                using (var shot = await Drawn(movie)) Save(shot, form + "badges-over-" + name);
                await MenuOpen();
                Finger(at, true);
                await Seconds(.2);
                using (var shot = await Drawn(movie)) Save(shot, form + "badges-down-" + name);
                if (name == "title")
                {
                    var to = at + new Vector2(-200, 90);
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = to, GlobalPosition = to, ButtonMask = MouseButtonMask.Left });
                    await Seconds(.2);
                    at = to;
                }
                // let go beside it: nothing is pressed
                else at = Vector2.Zero;
                Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                await Frames(3);
                Finger(at, false);
                await Seconds(.3);
                Stand("after " + name, movie, c);
            }
            foreach (var b in c.Entities.Values.ToArray())
            {
                b.SetMinimized(false);
                await Seconds(.5);
                await MenuOpen();
                Stand($"offer {b.Id} open", movie, c);
                b.SetMinimized(true);
                await Seconds(.5);
            }
            c.RemoveBundle(c.Entities.Values.First());
            await Seconds(.5);
            Stand("one gone", movie, c);
            using (var shot = await Drawn(movie)) Save(shot, form + "badges-2");
            await MenuOpen();
            Check(!movie.Folded, "badges: they stand beside the open menu");
            await Tap(BadgeAt(movie, 76, 13));
            await Seconds(.5);
            Stand("pressed", movie, c);
            Check(c.Entities.Values.Any(b => !b.Minimized), "badges: a press on one opens its offer");
            using (var shot = await Shot()) Save(shot, form + "badges-pressed");
            foreach (var b in c.Entities.Values.ToArray()) c.RemoveBundle(b);
            await Seconds(.5);
            Stand("none", movie, c);
            Call(hud, "DropAdPush");
            await Frames(3);
        }
    }

    /// <summary>The badges and the events' widgets stand in one row, next to each other.</summary>
    void BesideTheWidgets(MovieDialog movie, NativeAdPushBadges own)
    {
        var (x, y) = own.Root.LocalToGlobal(-own.Row, 0);
        var row = OnScreen(movie, x, y, own.Row * own.Root.scaleX, NativeAdPushBadges.Height * own.Root.scaleY);
        int beside = 0;
        foreach (var m in (List<MovieDialog>)Get("eventWidgets"))
        {
            if (m.Host.Controller is not EventWidgetController { Native: { } part } || m.Host.Entity is not Ms2.Avm2.Flash.AsDisplayObject e) continue;
            var (wx, wy) = e.LocalToGlobal(0, 0);
            var widget = OnScreen(m, wx, wy, NativeEventWidget.Width * e.scaleX, part.High * e.scaleY);
            beside++;
            Check(!row.Grow(-1f).Intersects(widget), $"badges: they stand beside {m.Host.Controller.TypeName}, {row} and {widget}");
        }
        Check(beside > 0, $"badges: {beside} event widgets stand in the row with them");
    }

    /// <summary>On a phone the badges are shown with the menu only, and the menu closes when a picture of one window alone was taken.</summary>
    async Task MenuOpen()
    {
        if (!Phone) return;
        // the windows that come back after such a picture close it a frame later
        await Frames(5);
        Call(hud, "SetTouchOpen", Enum.Parse(typeof(HudScene).GetMethod("SetTouchOpen", Private)!.GetParameters()[0].ParameterType, "Menu"));
        await Seconds(1);
    }

    static Vector2 BadgeAt(MovieDialog movie, double x, double y)
    {
        // of the row's first card: the cards lie to the left of the stack's own place
        var bundle = Stack(movie);
        double row = movie.Host.Controller is AdPushDialogController { Native: { } part } ? part.Row : -Rt.ToNumber(movie.Host.Get(movie.Host.Child("m_container", bundle), "x"));
        var (gx, gy) = bundle.LocalToGlobal(x - row, y);
        return OnScreen(movie, gx, gy, 0, 0).Position;
    }

    static Ms2.Avm2.Flash.AsDisplayObject Stack(MovieDialog movie) =>
        movie.Host.Controller is AdPushDialogController { Native: { } part } ? part.Root : (Ms2.Avm2.Flash.AsDisplayObject)movie.Host.Child("m_limitedBundle");

    static void Stand(string when, MovieDialog movie, AdPushDialogController c)
    {
        var h = movie.Host;
        if (c.Native is { } own)
        {
            Say($"{when}: native @{own.Root.x},{own.Root.y} size {own.Root.scaleX}, row {own.Row}, cards {string.Join(" ", own.Shown.Select(b => b.Id))}, slot over {own.SlotOver}");
            return;
        }
        object bundle = h.Child("m_limitedBundle"), box = bundle == null ? null : h.Child("m_container", bundle);
        if (box == null) { Say($"{when}: no container"); return; }
        string Of(object o) => $"{h.Get(o, "x")},{h.Get(o, "y")} {h.Get(o, "width")}x{h.Get(o, "height")} visible {h.Get(o, "visible")}";
        var root = (Ms2.Avm2.Flash.AsDisplayObject)h.Entity;
        Say($"{when}: root {root.x},{root.y}, bundle {Of(bundle)}, container {Of(box)}, minimized {string.Join(" ", c.Entities.Values.Select(e => $"{e.Id}:{e.Minimized}"))}");
        int n = (int)Rt.ToNumber(h.Get(box, "numChildren"));
        for (int i = 0; i < n; i++) Say($"   {i}: {Of(h.Invoke(box, "getChildAt", i))}");
    }
}

using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;
using Spot = Ms2.Ui.Hud.NativeEventWidget.Spot;

namespace Ms2Godot.Tests;

/// <summary>The events' small widgets: ours beside the movie's, and on a phone with the menu open.</summary>
public partial class FieldTalkDriver
{
    class Event : EventWidgetController
    {
        readonly int item;
        public int Current;
        public Event(UiModel model, int item)
        {
            this.item = item;
            Binder = new ItemSlotBinder(model, GetType().Name);
        }
        // the names the data's row of widgets has
        public override string TypeName => "LevelUpPackageWidget";
        public override bool ShouldOpen() => true;
        protected override bool BuildData(Dictionary<string, object> data)
        {
            base.BuildData(data);
            (data["title"], data["binding"], data["max"], data["current"], data["text"]) = ("$s_levelup_package_widget", Binder.BindNewItem(item, 4, 3), 10, Current, $"{Current + 40}/50");
            return true;
        }
    }
    sealed class OtherEvent(UiModel model, int item) : Event(model, item)
    {
        public override string TypeName => "BurningEventWidget";
    }

    /// <summary>What the light round the slot and its sparks reach, in the widget's units, up to the button.</summary>
    static readonly RectD LightRoom = new(-12, 25, 92, 68);

    async Task Widget()
    {
        var model = (UiModel)Get("hudModel");
        int[] items = [.. new[] { 20000027, 12200297, 20300001, 30000001, 11000001 }.Where(i => model.Tables.Items.Get(i) != null)];
        var list = (List<MovieDialog>)Get("eventWidgets");
        if (list == null || Get("eventWidgetRoot") == null) { Fail("widget: the HUD has no room for it"); return; }
        Mode(false);
        await Seconds(.5);
        foreach (var m in list.ToArray()) m.Host.Controller.Close();
        var said = new List<string>();
        var first = Open(new Event(model, items[0]) { Current = 3 });
        MovieDialog Dialog(EventWidgetController c) => list.Find(m => m.Host.Controller == c);
        Rect2 Box(EventWidgetController c, Spot spot) => Place(c, c.Native.PlaceOf(spot));
        Rect2 Place(EventWidgetController c, RectD b)
        {
            var e = (Ms2.Avm2.Flash.AsDisplayObject)Dialog(c).Host.Entity;
            var (x0, y0) = e.LocalToGlobal(b.X, b.Y);
            var (x1, y1) = e.LocalToGlobal(b.X + b.W, b.Y + b.H);
            return OnScreen(Dialog(c), x0, y0, x1 - x0, y1 - y0);
        }
        Event Open(Event c)
        {
            c.OpenUi += () => said.Add("open");
            c.ClickReward += () => said.Add("reward");
            Call(hud, "AddEventWidget", c);
            return c;
        }

        if (!Phone)
        {
            foreach (int current in new[] { 3, 0, 10 })
            {
                first.Current = current;
                Image movie = null;
                foreach (bool classic in new[] { true, false })
                {
                    Mode(classic);
                    Check(first.PartHost == null == classic, "widget: the form did not change");
                    first.UpdateData();
                    await Seconds(1);
                    var shot = await Drawn(Dialog(first));
                    // the light round the slot is at another of its pictures each time, and its sparks reach over the edge: not compared
                    if (current == 10 && Place(first, LightRoom) is var light)
                        shot.FillRect(new Rect2I((Vector2I)light.Position.Round(), (Vector2I)light.Size.Round()), Colors.Black);
                    if (classic) { movie = shot; continue; }
                    Judge($"widget-{current}", movie, shot);
                    movie.Dispose();
                    shot.Dispose();
                }
            }
        }
        else
        {
            var second = Open(new OtherEvent(model, items[^1]) { Current = 10 });
            await Seconds(1);
            Check(Dialog(first).Folded, "widget: it stands beside the closed menu");
            using (var closed = await Shot()) Save(closed, "widget-away");
            Call(hud, "SetTouchOpen", Enum.Parse(typeof(HudScene).GetMethod("SetTouchOpen", Private)!.GetParameters()[0].ParameterType, "Menu"));
            await Seconds(1.5);
            foreach (int current in new[] { 3, 10 })
            {
                first.Current = current;
                first.UpdateData();
                await Seconds(.5);
                using (var all = await Shot()) Save(all, $"widget-{current}");
            }
            foreach (var c in new[] { first, second })
            {
                Check(c.Native.Phone, "widget: a PC's form");
                var box = Box(c, Spot.Ground);
                // the data's row begins a pixel over the screen's edge
                Clear($"widget {c.TypeName}", box.Intersection(GetViewport().GetVisibleRect()));
                Check(GetViewport().GetVisibleRect().Grow(2).Encloses(box), $"widget {c.TypeName}: {box} leaves the screen");
                foreach (var spot in new[] { Spot.Slot, Spot.Reward })
                {
                    var size = Box(c, spot).Size / Layout.PxPerMm;
                    Say($"widget {c.TypeName}: {spot} at {Box(c, spot)}, {size} mm");
                    Check(Math.Min(size.X, size.Y) >= 6.9f, $"widget {c.TypeName}: {spot} is too small for a finger");
                }
            }
            Check(!Box(first, Spot.Ground).Intersects(Box(second, Spot.Ground)), $"widget: one lies on the other, {Box(first, Spot.Ground)} and {Box(second, Spot.Ground)}");
        }

        said.Clear();
        await Tap(Box(first, Spot.Slot).GetCenter());
        for (int i = 0; i < 3; i++) await Tap(Box(first, Spot.Reward).GetCenter());
        Check(said is ["open", "reward"], $"widget: the presses said {string.Join(" ", said)}");
        foreach (var m in list.ToArray()) if (m.Host.Controller is Event c) c.Close();
        await Seconds(.5);
        Check(!list.Exists(m => m.Host.Controller is Event), "widget: it does not go");
    }
}

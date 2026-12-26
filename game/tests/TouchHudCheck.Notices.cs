using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary><c>--part notices</c>: the notice buttons over the health globe under the compact controls. Each is wide enough for a finger,
/// a tap on it asks for its window, and one to six of them stand clear of the round buttons, the stick's rest and every other part, for
/// both hands, with a cast running and the quest's line over them. Without the controls they have their size again.</summary>
public partial class TouchHudDriver
{
    IEnumerator<int> Notices()
    {
        Settings.TouchMode = TouchOptions.Mode.On;
        Settings.SaveTouchHelpRead();
        Buffs(9, 3);
        yield return Settle();
        var menu = (HighlightGameMenuController)Get("highlightMenu");
        var asked = new List<string>();
        (menu.NowMs, menu.MenuAction, menu.ToggleDialog) = (() => 0, d => asked.Add(d.Name), id => asked.Add("window " + id));
        var movie = (MovieDialog)Get("highlightMenuMovie");
        HighlightBar Bar() => (menu.Native as HighlightBarHost)?.Bar;
        Check(Bar() != null, "the notice buttons are the original's");
        if (Bar() == null) yield break;
        Rect2 Button(int kind)
        {
            var b = Bar().ButtonRect(kind);
            var view = movie.View.GetGlobalTransformWithCanvas();
            Vector2 On(double x, double y)
            {
                var (sx, sy) = ((Ms2.Avm2.Flash.AsDisplayObject)movie.Host.Entity).LocalToGlobal(x, y);
                return view * new Vector2((float)sx, (float)sy);
            }
            var from = On(b.X, b.Y);
            return new Rect2(from, On(b.X + b.W, b.Y + b.H) - from);
        }
        float finger = TouchLayout.MinOtherMm * layout.PxPerMm - .5f;
        foreach (bool left in new[] { false, true })
        {
            Settings.TouchLeftHanded = left;
            Cast();
            foreach (int count in new[] { 6, 3, 1 })
            {
                menu.Native.ShowKinds((1 << count) - 1);
                yield return Settle(count == 6 ? 1200 : 300);
                string when = $"{(left ? "left" : "right")}-{count}";
                var all = Button(0).Merge(Button(count - 1));
                for (int i = 0; i < count; i++)
                    Check(Mathf.Min(Button(i).Size.X, Button(i).Size.Y) >= finger, $"{when}: a button is {Button(i).Size / layout.PxPerMm} mm only");
                Clear(when, all);
                foreach (var part in new[] { TouchHudPart.CastBar, TouchHudPart.Chat, TouchHudPart.Quests, TouchHudPart.Party })
                    if (ViewShown(PartMovie(part)) && PlaceBox(part).Intersection(all) is { Size: { X: > 1f, Y: > 1f } } on) Check(false, $"{when}: {on} of {part}");
                Shot("notices-" + when);
                yield return 1;
            }
        }
        Settings.TouchLeftHanded = false;
        yield return Settle();
        menu.Native.ShowKinds(2);
        yield return 5;
        var at = Button(1).GetCenter() + new Vector2(finger * .45f, -finger * .45f);
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventScreenTouch { Index = 0, Position = at, Pressed = down });
            yield return 4;
        }
        Check(asked.Count == 1, "a tap near a button's corner asks once: " + string.Join(", ", asked));
        long idle = Measure(2000);
        Check(idle == 0, $"idle, 2000 ticks allocate {idle} B");
        Settings.TouchMode = TouchOptions.Mode.Off;
        yield return Settle();
        Check(Bar().Scale == 1, "without the controls the buttons keep a finger's size");
    }
}

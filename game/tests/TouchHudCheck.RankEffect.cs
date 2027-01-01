using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary><c>--part rank-effect</c>: what plays over the middle of the screen when the job rank goes up, beside the compact controls. For both
/// hands and each page of skills it is drawn under the round buttons, is gone from behind them when its words stand, and a finger on a skill, one on the
/// middle of the effect and one that turns the page do what they do without it.</summary>
public partial class TouchHudDriver
{
    /// <summary>The frame from which the words stand still: what sweeps out is gone by then.</summary>
    const int Words = 100;

    IEnumerator<int> RankEffect()
    {
        Settings.TouchMode = TouchOptions.Mode.On;
        Settings.SaveTouchHelpRead();
        Buffs(9, 3);
        GiveMembers(4);
        GiveList(mission: false);
        yield return Settle();
        var (windows, device) = (Settings.TouchWindows, TouchDisplay.TestDevice);
        TouchDisplay.TestDevice = true;     // the effect is then as large as its words can be read
        Settings.TouchWindows = TouchOptions.Mode.On;       // as a phone has it: this computer has no touch screen
        foreach (bool left in new[] { false, true })
        {
            Settings.TouchLeftHanded = left;
            Panel?.OpenList(false);
            yield return Settle(6000);      // no news is left on the strip
            Check(layout.Mirrored == left, $"the controls are for the {(layout.Mirrored ? "left" : "right")} hand");
            for (int turn = 0; turn < 2; turn++)
            {
                int page = Reader.Page;
                string when = $"{(left ? "left" : "right")}-page{page + 1}";
                var middle = new Vector2(layout.Width / 2f, layout.Height / 2f);
                var under = OwnerAt(middle);
                // the field moves behind the buttons, which let it through: it is away while pictures are compared
                GetViewport().Disable3D = true;
                yield return 300;       // and the skills have gone faint
                // a cooldown of the turn before runs out first
                Image without = null;
                string still = "";
                for (int i = 0; i < 12; i++)
                {
                    var first = without;
                    without = Grab();
                    still = first == null ? "not seen" : string.Join(", ", Buttons().Where(b => Changed(first, without, Middle(b), layout.Radius(b)) > 0));
                    first?.Dispose();
                    if (still == "") break;
                    yield return 90;
                }
                Check(still == "", $"{when}: {still} changes without the effect");
                Call("AskChangeJobEffect", 301);
                var last = new SortedDictionary<string, int>();     // the frame that was last seen behind a button
                int changed = 0, pictures = 0;
                for (int i = 0; i < 20 && Effect?.Native == null; i++) yield return 1;
                Check(Effect?.Native != null, $"{when}: the effect does not show");
                var (movie, view) = ((Node)Get("changeJobEffectMovie"), (Node)Get("touchView"));
                bool beneath = movie != null && movie.GetParent() == view.GetParent() && movie.GetIndex() < view.GetIndex();
                while (Effect?.Native is { Frame: >= 0 and < 250 } part)
                {
                    using (var with = Grab())
                    {
                        pictures++;
                        changed = Math.Max(changed, Changed(without, with, middle, 20f * layout.PxPerMm));
                        foreach (var b in Buttons())
                            if (Changed(without, with, Middle(b), layout.Radius(b)) > 0)
                            {
                                if (part.Frame >= Words && last.GetValueOrDefault(b.ToString()) < Words) Shot($"rank-effect-{when}-{b}-at{part.Frame}");
                                last[b.ToString()] = part.Frame;
                            }
                    }
                    yield return 2;
                }
                GetViewport().Disable3D = false;
                without.Dispose();
                float size = Size();
                Check(size > 1.01f, $"{when}: the effect is {size:0.###} times its size, too small to read");
                string on = string.Join(", ", last.Select(m => $"{m.Key} (to frame {m.Value})"));
                Say($"{when}: {pictures} pictures, {changed} points of the middle change, behind the buttons {(on == "" ? "none" : on)}");
                Check(changed > 1000, $"{when}: nothing is drawn in the middle of the screen");
                Check(last.Values.All(f => f < Words), $"{when}: the words come while the effect is still behind {on}");
                Check(beneath, $"{when}: the effect is not drawn under the buttons");

                // pressed while it plays
                Again();
                Check(Lesson?.WouldCover() == true, $"{when}: the page of the next lesson may come over the effect");
                for (int i = 0; i < 600 && Effect?.Native is not { Frame: > 100 }; i++) yield return 1;
                Shot("rank-effect-" + when);
                Check(Size() == size, $"{when}: the effect that came while one still played is {Size():0.###} times its size, not {size:0.###}");
                yield return 1;
                Check(OwnerAt(middle) == under, $"{when}: a finger on the middle is the {OwnerAt(middle)}'s, without the effect the {under}'s");
                foreach (var b in Skills())
                {
                    Again();
                    yield return 20;
                    Forget();
                    foreach (int w in Tap(Middle(b))) yield return w;
                    Check(Effect?.Native is { Frame: >= 0 }, $"{when}: the effect was over before {b} was pressed");
                    Check(UsedSlot == layout.SlotOf((int)b, page), $"{when}: a tap on {b} uses slot {UsedSlot + 1}, not {layout.SlotOf((int)b, page) + 1}");
                }
                foreach (int w in TurnPage()) yield return w;
                Check(Reader.Page != page, $"{when}: a flick turns no page while the effect plays");
                Call("DropChangeJobEffect");
                Check(Lesson?.WouldCover() == false, $"{when}: the next lesson still waits when the effect is over");
                yield return Settle(1500);
            }
        }
        (Settings.TouchWindows, TouchDisplay.TestDevice) = (windows, device);

        // how much larger than the client has it
        float Size() => Effect is { } c ? 1f / MovieDialog.UnitsPerPixel(c, 1f) : 0f;

        void Again()
        {
            Call("DropChangeJobEffect");
            Call("AskChangeJobEffect", 301);
        }
    }

    LearningQuestController Lesson => (LearningQuestController)Get("learningQuest");
    ChangeJobEffectController Effect => (ChangeJobEffectController)Get("changeJobEffect");
    IEnumerable<TouchButton> Buttons() => Enumerable.Range((int)TouchButton.Slot1, TouchButton.Cancel - TouchButton.Slot1).Select(b => (TouchButton)b).Where(layout.Shown);
    Image Grab() => GetViewport().GetTexture().GetImage();

    /// <summary>How many points, of every third, are another colour in a circle of two pictures.</summary>
    static int Changed(Image was, Image now, Vector2 at, float radius)
    {
        int n = 0;
        for (float y = -radius; y <= radius; y += 3f)
            for (float x = -radius; x <= radius; x += 3f)
            {
                var p = (Vector2I)(at + new Vector2(x, y));
                if (x * x + y * y > radius * radius || p.X < 0 || p.Y < 0 || p.X >= was.GetWidth() || p.Y >= was.GetHeight()) continue;
                var (a, b) = (was.GetPixelv(p), now.GetPixelv(p));
                if (Mathf.Abs(a.R - b.R) + Mathf.Abs(a.G - b.G) + Mathf.Abs(a.B - b.B) > .06f) n++;
            }
        return n;
    }
}

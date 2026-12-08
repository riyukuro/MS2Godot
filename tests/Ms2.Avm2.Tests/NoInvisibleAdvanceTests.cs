using System.Text.Json.Nodes;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using NUnit.Framework;

namespace Ms2.Avm2.Tests;

/// <summary>
/// Extensions.noInvisibleAdvance (Sprite::SetVisible, Button::SetVisible, Sprite::PropagateNoAdvanceGlobalFlag): with the
/// movie flag on, a hidden clip's timeline holds its frame and resumes from it when shown; enterFrame still reaches it.
/// </summary>
public class NoInvisibleAdvanceTests
{
    static (Runtime rt, Player p) Make(bool flag)
    {
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var p = new Player(rt, layout);
        // the movie sets it the way the shell roots do: Extensions.noInvisibleAdvance = true
        if (flag) rt.Natives["scaleform.gfx.Extensions/noInvisibleAdvance"].Invoke(null, new object[] { Rt.True });
        return (rt, p);
    }

    static AsMovieClip Clip(Runtime rt, Player p, int frames)
    {
        var mc = (AsMovieClip)rt.GetClass("flash.display.MovieClip").Construct();
        mc.TL = Timeline.From(new JsonObject { ["frames"] = frames }, p.Main);
        return mc;
    }

    static void Ticks(Player p, int n) { for (int i = 0; i < n; i++) p.Tick(); }

    [Test]
    public void HiddenClipHoldsItsFrameAndResumesFromItWhenShown()
    {
        var (rt, p) = Make(true);
        var clip = Clip(rt, p, 10);
        p.Stage.addChild(clip);
        Ticks(p, 3);
        Assert.That(clip.currentFrame, Is.EqualTo(4));

        int enterFrames = 0;
        clip.addEventListener("enterFrame", new AsPlainFunction(rt, new NativeMethod("e", (_, _) => { enterFrames++; return Rt.Undef; })));
        clip.visible = false;
        Ticks(p, 5);
        Assert.That(clip.currentFrame, Is.EqualTo(4), "a hidden clip does not advance");
        Assert.That(enterFrames, Is.EqualTo(5), "enterFrame still reaches a hidden clip");

        clip.gotoAndPlay(2);
        Ticks(p, 2);
        Assert.That(clip.currentFrame, Is.EqualTo(2), "gotoAndPlay while hidden moves the frame but does not restart the advance");

        clip.visible = true;
        p.Tick();
        Assert.That(clip.currentFrame, Is.EqualTo(3), "shown again, it goes on from the frame it held");
    }

    [Test]
    public void WithTheFlagOffAHiddenClipKeepsAdvancing()
    {
        var (rt, p) = Make(false);
        var clip = Clip(rt, p, 10);
        p.Stage.addChild(clip);
        clip.visible = false;
        Ticks(p, 3);
        Assert.That(clip.currentFrame, Is.EqualTo(4));
    }

    [Test]
    public void HidingAParentStopsItsChildrenAndShowingItClearsEvenAHiddenChild()
    {
        var (rt, p) = Make(true);
        var holder = (AsSprite)rt.GetClass("flash.display.Sprite").Construct();
        var child = Clip(rt, p, 10);
        var hiddenChild = Clip(rt, p, 10);
        holder.addChild(child);
        holder.addChild(hiddenChild);
        p.Stage.addChild(holder);

        holder.visible = false;
        Ticks(p, 3);
        Assert.That(child.currentFrame, Is.EqualTo(1), "a child of a hidden sprite does not advance");

        // hidden under a hidden parent: the parent's state already covers it, nothing more goes down
        hiddenChild.visible = false;
        holder.visible = true;
        Ticks(p, 2);
        Assert.That(child.currentFrame, Is.EqualTo(3));
        Assert.That(hiddenChild.currentFrame, Is.EqualTo(3), "showing the parent clears the state of a child hidden on its own");

        // a clip added under a hidden parent does not take its state
        holder.visible = false;
        var late = Clip(rt, p, 10);
        holder.addChild(late);
        Ticks(p, 2);
        Assert.That(late.currentFrame, Is.EqualTo(3));
        Assert.That(child.currentFrame, Is.EqualTo(3));
    }

    [Test]
    public void HidingAButtonStopsTheClipsOfItsStates()
    {
        var (rt, p) = Make(true);
        var button = (AsSimpleButton)rt.GetClass("flash.display.SimpleButton").Construct();
        var up = Clip(rt, p, 10);
        button.upState = up;
        p.Stage.addChild(button);
        // A SimpleButton's state clips do not advance in this runtime yet (with or without the flag), so a held frame
        // cannot show it; the test reads the state Button::SetVisible sets on them instead.
        button.visible = false;
        Assert.That(up.NoAdvanceGlobal, Is.True);
        button.visible = true;
        Assert.That(up.NoAdvanceGlobal, Is.False);
    }

    [Test]
    public void TheExtensionPropertyReadsAndSetsThePlayerFlag()
    {
        var (rt, p) = Make(false);
        var acc = rt.Natives["scaleform.gfx.Extensions/noInvisibleAdvance"];
        Assert.That(Rt.ToBoolean(acc.Invoke(null, System.Array.Empty<object>())), Is.False);
        acc.Invoke(null, new object[] { Rt.True });
        Assert.That(Rt.ToBoolean(acc.Invoke(null, System.Array.Empty<object>())), Is.True);
    }
}

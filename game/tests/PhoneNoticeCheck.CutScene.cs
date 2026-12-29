using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Net;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary><c>--part cinematic</c>: a cut scene over the HUD, on a phone and with <c>--form pc</c>. Its words, captions and prompt are
/// inside the safe area and large enough, a press on the prompt asks to skip, the option "Original windows" changes the form while it
/// runs, and nothing of it is left once it is over.</summary>
public partial class PhoneNoticeDriver
{
    async Task CutScene(string[] texts, bool phone)
    {
        bool was = Settings.OriginalInventory;
        if (was) Choose(false);
        // the pictures are read beside the frames
        await Until(() => Call<NativeWindowArt>("CinematicArt") != null);
        int asked = 0;
        var cine = new CutSceneCinematic { Clock = () => (long)Time.GetTicksMsec(), Translate = s => s ?? "", TextFilter = s => s ?? "", SendTrigger = () => asked++, PlayerName = () => "Neirin" };
        cine.Apply(new CinematicPacket.KeyMode(true));
        Call<object>("OpenCinematicPane", cine);
        var pane = Field<CutSceneCinematicController>("cinematicPane");
        MovieDialog Dialog() => Field<MovieDialog>("cinematicMovie");
        Dialog().Visible = true;
        async Task Run(double seconds)
        {
            for (double end = Time.GetTicksMsec() + 1000 * seconds; Time.GetTicksMsec() < end;) { cine.Update(); Call<object>("TickNativeCinematic"); await Frames(1); }
        }
        await Run(.3);
        Check(pane.Native != null, "the engine draws the cut scene");
        if (pane.Native is not { } part) return;
        string words = texts[0] + " " + texts[1], small = texts[1][..Math.Min(40, texts[1].Length)];
        cine.Apply(new CinematicPacket.Start(3, ""));
        cine.Apply(new CinematicPacket.SetSkip(1, ""));
        cine.Apply(new CinematicPacket.Talk(0, "Neirin_normal", words, 60000, 1));
        foreach (var (type, align) in new[] { ("VerticalCaption", "topLeft"), ("NameCaption", "centerRight"), ("HorizonCaption", "topRight") })
            cine.Apply(new CinematicPacket.Caption(type, "Madria", small, align, 60000, 0, 0, 1));
        await Run(1.5);
        await Shot("cutscene");

        var canvas = Find<CutSceneCanvas>(Dialog().View);
        var to = canvas.GetGlobalTransformWithCanvas();
        var window = new Rect2(Vector2.Zero, Wanted);
        var metrics = PhoneUi.MetricsFor(hud.GetWindow(), PhoneHouseWindow.LayoutWidth);
        var safe = phone ? new Rect2((float)metrics.SafeLeft, (float)metrics.SafeTop, (float)(metrics.SafeRight - metrics.SafeLeft), (float)(metrics.SafeBottom - metrics.SafeTop)) : window;
        var prompt = to * canvas.PromptPlate;
        Check(safe.Grow(1.5f).Encloses(prompt), $"the prompt {prompt} is inside {safe}");
        var plates = canvas.Plates().Select(p => (p.Of.Type, Box: to * p.Box)).ToList();
        Check(plates.Count == 3, $"{plates.Count} captions show");
        foreach (var (type, box) in plates) Check(safe.Grow(3).Encloses(box), $"the {type} {box} is inside {safe}");
        var press = to * new Rect2((float)part.PromptBox.X, (float)part.PromptBox.Y, (float)part.PromptBox.W, (float)part.PromptBox.H);
        double letters = NativeCutScene.PromptLetter * part.PhoneSize * to.Y.Length();
        GD.Print($"phone notice cut scene: prompt {prompt}, press {press}, letters {letters:0.0} (least {metrics.Least:0.0}), tap {metrics.Tap:0.0}, captions {string.Join(" ", plates.Select(p => p.Box))}");
        if (phone)
        {
            Check(letters >= metrics.Least - .1, $"the prompt's letters are {letters:0.0} px, at least {metrics.Least:0.0}");
            foreach (var c in part.Captions)
                Check(NativeCutScene.PromptLetter * part.SizeOf(c) * to.Y.Length() >= metrics.Least - .1, $"the {c.Type}'s small letters are {NativeCutScene.PromptLetter * part.SizeOf(c) * to.Y.Length():0.0} px");
            for (int i = 0; i < plates.Count; i++) for (int j = 0; j < i; j++) Check(!plates[i].Box.Grow(-1).Intersects(plates[j].Box), $"the {plates[i].Type} lies over the {plates[j].Type}");
            Check(press.Intersection(window).Size.Y >= metrics.Tap - 1, $"a finger has {press.Intersection(window).Size.Y:0} px of the prompt, at least {metrics.Tap:0}");
        }
        double longLetters = canvas.ScriptSize(words).Size;
        Check(longLetters > .6, $"two long texts are {longLetters:0.00} of their size");

        // the option changes while it runs, to and fro
        Choose(true);
        await Run(.8);
        Check(pane.Native == null && Letters(Dialog()), "the movie goes on with the scene");
        await Shot("cutscene-movie");
        Choose(false);
        await Run(.8);
        Check(pane.Native is { } on && on.Behind != NativeCutScene.Ground.None && on.PromptOn && on.Script.EndsWith(words), $"the engine goes on with the scene: {pane.Native?.Behind}, prompt {pane.Native?.PromptOn}, '{pane.Native?.Script}'");
        await Shot("cutscene-back");

        // a press on the prompt skips: beside its words too, where a finger may land
        var at = phone ? new Vector2(prompt.GetCenter().X, prompt.Position.Y - (metrics.Tap - prompt.Size.Y) / 2 + 2) : prompt.GetCenter();
        foreach (bool down in new[] { true, false })
        {
            hud.GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
            hud.GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = down, Position = at, GlobalPosition = at });
            await Run(.1);
        }
        Check(asked == 1, $"a press at {at} skips the scene ({asked})");

        Call<object>("UnloadCinematicPane");
        await Frames(3);
        Check(Find<CutSceneCanvas>(hud) == null && Field<MovieDialog>("cinematicMovie") == null, "nothing is left of the scene");
        await Shot("cutscene-over");
        Choose(was);
    }
}

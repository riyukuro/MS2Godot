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
        // as in the game: the scene is a sub scene of its own, which hides the field's windows
        var before = Shown();
        cine.Layers = MovieLayerHost.Layers;
        cine.KeyModeChanged += on => { if (!on) Call<object>("CinematicSubScene", false); };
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
        var left = Shown();
        GD.Print($"phone notice cut scene: {before.Count} parts of the HUD showed before; now {string.Join(", ", left)}");
        // the original keeps the system lines over a scene; the bar of a loading field is empty now
        Check(before.Contains("uiminimapdialog") && left.All(n => n == pane.Movie || n is "uisystemtext" or "uiloadingprogress"), $"besides the scene these show: {string.Join(", ", left)}");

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
        double letters = canvas.PromptLetters * to.Y.Length();
        GD.Print($"phone notice cut scene: prompt {prompt}, press {press}, letters {letters:0.0} (least {metrics.Least:0.0}), tap {metrics.Tap:0.0}, captions {string.Join(" ", plates.Select(p => p.Box))}");
        if (phone)
        {
            Check(letters >= metrics.Least - .1, $"the prompt's letters are {letters:0.0} px, at least {metrics.Least:0.0}");
            foreach (var c in part.Captions)
                Check(canvas.CaptionLetters(c).Letters * to.Y.Length() is var high && high >= metrics.Least - .1, $"the {c.Type}'s small letters are {high:0.0} px");
            // every caption a scene may show
            var captions = GameCaptions().Select(c => (Of: c, High: canvas.CaptionLetters(c).Letters * to.Y.Length(), Wide: canvas.CaptionLetters(c).Wide * to.X.Length())).ToList();
            if (captions.Count > 0)
            {
                var (lowest, widest) = (captions.MinBy(c => c.High), captions.MaxBy(c => c.Wide));
                GD.Print($"phone notice cut scene: {captions.Count} captions, the smallest letters {lowest.High:0.0} px ({lowest.Of.Type}: {lowest.Of.Text1} / {lowest.Of.Text2}), the widest {widest.Wide:0} px of {safe.Size.X:0} ({widest.Of.Type}: {widest.Of.Text1} / {widest.Of.Text2})");
                foreach (var c in captions.Where(c => c.High < metrics.Least - .1).Take(8)) fails.Add($"the {c.Of.Type} '{c.Of.Text1}' / '{c.Of.Text2}' has letters of {c.High:0.0} px");
                Check(widest.Wide <= safe.Size.X + 3, "every caption has room on the screen");
            }
            Check(captions.Count > 0, "the game's scripts have captions");
            for (int i = 0; i < plates.Count; i++) for (int j = 0; j < i; j++) Check(!plates[i].Box.Grow(-1).Intersects(plates[j].Box), $"the {plates[i].Type} lies over the {plates[j].Type}");
            Check(press.Intersection(window).Size.Y >= metrics.Tap - 1, $"a finger has {press.Intersection(window).Size.Y:0} px of the prompt, at least {metrics.Tap:0}");
        }
        double longLetters = canvas.ScriptSize(words).Size;
        Check(longLetters > .6, $"two long texts are {longLetters:0.00} of their size");
        Check(part.KeyShown == !phone, "the prompt names a key where there is one");
        if (phone)
        {
            // every text a scene may say
            int all = 0, small_ = 0, cut = 0;
            float over = float.MaxValue;
            (double Size, string Text) least = (double.MaxValue, "");
            string longest = "";
            var used = SaidBy();
            var stories = new List<string>();
            var marks = new SortedSet<double>();
            foreach (string raw in Field<Ms2.Ui.UiModel>("hudModel").Tables.TriggerStrings.Texts)
            {
                if (raw.Length == 0) continue;
                // a story of its own has the whole screen
                if (used.TryGetValue(raw, out var by) && by.All(a => a == "SetCinematicIntro")) { stories.Add(raw); continue; }
                all++;
                double high = canvas.ScriptLetters(raw) * to.Y.Length();
                foreach (System.Text.RegularExpressions.Match m in SizeMark.Matches(raw)) marks.Add(double.Parse(m.Groups[1].Value));
                if (high < metrics.Least - .1) small_++;
                var (lost, free) = canvas.RowsLost(raw);
                over = Math.Min(over, free);
                if (lost > 0 && cut++ < 4) fails.Add($"{lost} rows of a text of {raw.Length} chars are not on the screen");
                if (high < least.Size) least = (high, raw);
                if (raw.Length > longest.Length) longest = raw;
            }
            GD.Print($"phone notice cut scene: {all} texts, {small_} with letters under {metrics.Least:0.0} px, the smallest {least.Size:0.0}: {least.Text.Length} chars, {least.Text.Count(c => c == '\n')} breaks; the one shown {canvas.ScriptLetters(part.Script) * to.Y.Length():0.0}");
            GD.Print($"phone notice cut scene: sizes named inside talk texts: {string.Join(" ", marks)}; inside stories: {string.Join(" ", stories.SelectMany(t => SizeMark.Matches(t)).Select(m => m.Groups[1].Value).Distinct())}");
            // those of the lower line, which stands in another place
            part.SetCinematic(3, words);
            await Run(.6);
            var lower = used.Where(u => u.Value.Contains("SetCinematicUI") || u.Value.Contains(KoreanCinematicUi)).Select(u => u.Key).ToList();
            foreach (string raw in lower)
            {
                if (canvas.ScriptLetters(raw, true) * to.Y.Length() is var high && high < metrics.Least - .1) fails.Add($"a lower line of {raw.Length} chars has letters of {high:0.0} px");
                var (lost, free) = canvas.RowsLost(raw, true);
                over = Math.Min(over, free);
                if (lost > 0 && cut++ < 4) fails.Add($"{lost} rows of a lower line of {raw.Length} chars are not on the screen");
            }
            Check(lower.Count > 0, "the game's scripts have lower lines");
            part.SetCinematic(3, "");
            GD.Print($"phone notice cut scene: {lower.Count} lower lines; {cut} texts with rows under the screen's edge, the lowest row ends {over * to.Y.Length():0.0} px over it");
            Check(all > 0 && small_ == 0, $"{small_} of {all} texts have too small letters");
            part.SetScript("Neirin", longest, "", 1);
            await Run(.4);
            await Shot("cutscene-longest");
            part.SetScript("Neirin", words, "", 1);
            await Run(.4);
            part.SetIntro(stories.MaxBy(t => t.Length));
            await Run(2);
            foreach (string told in stories)
                if (canvas.StoryLetters(told) * to.Y.Length() is var high && high < metrics.Least - .1) fails.Add($"a story of {told.Length} chars has letters of {high:0.0} px");
            GD.Print($"phone notice cut scene: {stories.Count} stories, the longest has letters of {canvas.StoryLetters(stories.MaxBy(t => t.Length)) * to.Y.Length():0.0} px");
            await Shot("cutscene-story");
            part.SetCinematic(3, "");
            part.SetScript("Neirin", words, "", 1);
            await Run(.6);
        }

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

        cine.Apply(new CinematicPacket.KeyMode(false));
        await Frames(3);
        Check(new[] { "uiminimapdialog", "uimainplayerinfo", "uimessengerdialog" }.All(n => Shown().Contains(n) == before.Contains(n)), $"the HUD is back: {string.Join(", ", Shown())}");
        Check(Field<MovieDialog>("cinematicMovie") == null && !Shown().Contains("uicutscenecinematic"), "the scene's window is closed");
        // a closed window's nodes go a share of each frame at a time
        await Frames(Ms2Godot.Ui.SpreadFree.MaxFrames + 2);
        Check(Find<CutSceneCanvas>(hud) == null, "nothing is left of the scene");
        await Shot("cutscene-over");
        Choose(was);
    }

    /// <summary>The trigger texts, and the actions of the fields' scripts that say them.</summary>
    Dictionary<string, SortedSet<string>> SaidBy()
    {
        var tables = Field<Ms2.Ui.UiModel>("hudModel").Tables;
        var packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
        var all = new Dictionary<string, SortedSet<string>>();
        foreach (string file in packs.List("Xml").Where(n => n.StartsWith("trigger/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml")))
            foreach (System.Text.RegularExpressions.Match m in SaidAction.Matches(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", file))))
                foreach (System.Text.RegularExpressions.Match key in SaidKey.Matches(m.Value))
                {
                    if (tables.TriggerStrings.GetString(key.Value) is not { Length: > 0 } text) continue;
                    if (!all.TryGetValue(text, out var by)) all[text] = by = new();
                    by.Add(m.Groups[1].Value);
                }
        return all;
    }

    /// <summary>The captions of the game's own scripts, each once.</summary>
    List<NativeCutScene.Caption> GameCaptions()
    {
        var tables = Field<Ms2.Ui.UiModel>("hudModel").Tables;
        var packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
        var all = new Dictionary<string, NativeCutScene.Caption>();
        foreach (string file in packs.List("Xml").Where(n => n.StartsWith("trigger/", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".xml")))
            foreach (System.Text.RegularExpressions.Match m in SaidAction.Matches(System.Text.Encoding.UTF8.GetString(packs.Read("Xml", file))))
            {
                string Of(string name) => System.Text.RegularExpressions.Regex.Match(m.Value, $@"\b{name}=""([^""]*)""").Groups[1].Value;
                string Said(string s) => tables.TriggerStrings.GetString(s) is { Length: > 0 } text ? text : s;
                if (!Of("type").EndsWith("Caption", StringComparison.Ordinal)) continue;
                double scale = double.TryParse(Of("scale"), System.Globalization.CultureInfo.InvariantCulture, out double n) && n > 0 ? n : 1;
                all.TryAdd(m.Value, new() { Type = Of("type"), Text1 = Said(Of("title")), Text2 = Said(Of("desc")), Align = Of("align"), Scale = scale });
            }
        return all.Values.ToList();
    }

    /// <summary>The name SetCinematicUI has in the Korean scripts.</summary>
    const string KoreanCinematicUi = "\uC5F0\uCD9CUI\uB97C\uC124\uC815\uD55C\uB2E4";
    static readonly System.Text.RegularExpressions.Regex SaidAction = new(@"<action\s+name=""([^""]+)""[^>]*>"), SaidKey = new(@"\$[^$""]+\$"), SizeMark = new(@"size\s*=\s*['""]?(\d+)");

    /// <summary>What shows of the interface: each window or part that is on, by its name.</summary>
    List<string> Shown()
    {
        var all = new List<string>();
        void Walk(Node n)
        {
            if (n is CanvasLayer { Visible: false } or CanvasItem { Visible: false } || n is CanvasItem { Modulate.A: 0 } or CanvasItem { SelfModulate.A: 0 }) return;
            // a layer that is off hides the windows' views, not the windows
            if (n is MovieDialog { View: not { Visible: true } }) return;
            if (n is MovieDialog or NativeWindowCanvas or TouchView) { all.Add(n is MovieDialog d ? d.Host.Controller.Movie : n.Name); return; }
            foreach (var c in n.GetChildren()) Walk(c);
        }
        Walk(hud);
        return all;
    }
}

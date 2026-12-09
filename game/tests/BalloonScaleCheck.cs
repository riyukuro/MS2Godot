using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/balloon_scale.tscn, needs the game data): an npc's chat balloon builds its text once. The
/// balloon clip's timeline scales it in and out over a few frames (the field's accumulated scale goes about 0.42, 0.6,
/// 0.7 and back), and each new scale built the field's text node again (its font, label, line nodes and filters). Scaleform
/// lays the text out once and draws each frame from the glyph cache at that frame's ramp size; the node now takes the new
/// scale's raster in place (TextNode.Rescale). Fails when a text node is built while the balloon scales, when no field
/// took a new scale, or when the label a field holds at the end differs from one built at that scale.
/// Quits with 0 when it holds, else 1.
/// </summary>
public partial class BalloonScaleCheck : Node
{
    int failures;

    void Is(bool ok, string what)
    {
        if (!ok) failures++;
        GD.Print($"balloon scale: {(ok ? "ok" : "FAIL")} {what}");
    }

    async System.Threading.Tasks.Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    static IEnumerable<FieldText> Fields(Node n)
    {
        foreach (var c in n.GetChildren())
        {
            if (c is FieldText f) yield return f;
            foreach (var d in Fields(c)) yield return d;
        }
    }

    public override async void _Ready()
    {
        try
        {
            var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
            var model = new UiModel(GameTables.Shared(assets.Packs, assets.Language));
            var balloons = new ChatBalloonController { ProgressiveLoading = false, Duration = 60_000 };
            var movie = new MovieDialog(assets, balloons, model, new Vector2(1280, 720));
            AddChild(movie);
            await Frames(10);
            var actor = new ChatBalloonController.Actor { ObjectId = 1, IsNpc = true, ActorAdded = true };
            var e = balloons.NpcBalloon(actor) ?? throw new InvalidOperationException("no balloon entity");
            ChatBalloonController.SetText(e, "All hail the empress, keeper of the light of this world.");
            balloons.Start(e);
            (float, float)? At(ChatBalloonController.Actor _) => (500f, 400f);

            // the open: the clip and its text field are made and the text set; the scale in follows over the next frames
            balloons.Process(At);
            await Frames(2);
            var fields = Fields(movie).Where(f => f.Node?.Text?.Contains("empress") == true).ToList();
            Is(fields.Count == 1, $"the balloon shows its text in one field ({fields.Count})");
            if (fields.Count != 1) { GetTree().Quit(1); return; }
            var field = fields[0];
            int made0 = TextNode.Made, rescaled0 = FieldText.Rescaled;
            var scales = new List<float>();
            for (int i = 0; i < 60; i++)
            {
                balloons.Process(At);
                await Frames(1);
                float s = field.GetGlobalTransform().Scale.Y;
                if (scales.Count == 0 || MathF.Abs(scales[^1] - s) > 1e-4f) scales.Add(s);
            }
            int madeIn = TextNode.Made - made0, rescaledIn = FieldText.Rescaled - rescaled0;
            GD.Print($"balloon scale: in, scales {string.Join(" ", scales.Select(s => s.ToString("0.###")))}, text nodes built {madeIn}, rescaled {rescaledIn}");
            Is(scales.Count >= 2, $"the balloon's timeline scales the field ({scales.Count} scales)");
            Is(madeIn == 0, $"no text node is built while the balloon scales in ({madeIn})");
            Is(rescaledIn >= 1, $"the field took the new scale's raster in place ({rescaledIn})");

            // the label the field holds at its final scale is the one a new build at that scale makes
            var node = field.Node;
            var gs = field.GetGlobalTransform().Scale;
            const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var scope = (UiScope)typeof(TextNode).GetField("imageScope", Private)!.GetValue(node);
            var fresh = new TextNode(scope, node.Def, node.Bounds, null, MathF.Abs(gs.X), MathF.Abs(gs.Y)) { PlacedInField = true };
            AddChild(fresh);
            fresh.Text = node.Text;
            if (typeof(FieldText).GetMethod("Filters", Private)!.Invoke(field, null) is JsonNode filters) fresh.ApplyFilters(filters, MathF.Abs(gs.Y));
            await Frames(1);
            var a = node.Label; var b = fresh.Label;
            static bool Near(Vector2 x, Vector2 y) => (x - y).Length() < 1e-3f;
            Is(a.LabelSettings.FontSize == b.LabelSettings.FontSize, $"the raster size is the new build's ({a.LabelSettings.FontSize} / {b.LabelSettings.FontSize})");
            Is(Near(a.Scale, b.Scale) && Near(a.Size, b.Size) && Near(a.Position, b.Position), $"the label's scale, size and place are the new build's ({a.Scale} {a.Size} {a.Position} / {b.Scale} {b.Size} {b.Position})");
            Is(MathF.Abs(a.LabelSettings.LineSpacing - b.LabelSettings.LineSpacing) < 1e-3f && MathF.Abs(node.BaselineShift - fresh.BaselineShift) < 1e-3f, $"the line spacing and baseline are the new build's");
            Is(node.NumLines == fresh.NumLines, $"the text breaks into the same lines ({node.NumLines} / {fresh.NumLines})");
            object Kept(GlyphShadow g, string f) => g == null ? null : typeof(GlyphShadow).GetField(f, Private)!.GetValue(g);
            Is(node.Shadow != null && fresh.Shadow != null && MathF.Abs((float)Kept(node.Shadow, "blur") - (float)Kept(fresh.Shadow, "blur")) < 1e-3f && Near((Vector2)Kept(node.Shadow, "offset"), (Vector2)Kept(fresh.Shadow, "offset")),
                $"the shadow's blur and offset are the new build's ({Kept(node.Shadow, "blur")} {Kept(node.Shadow, "offset")} / {Kept(fresh.Shadow, "blur")} {Kept(fresh.Shadow, "offset")})");
            fresh.QueueFree();

            // the close: the timeline scales it out again
            made0 = TextNode.Made; rescaled0 = FieldText.Rescaled;
            balloons.Stop(e);
            scales.Clear();
            for (int i = 0; i < 60; i++)
            {
                await Frames(1);
                if (!IsInstanceValid(field) || !field.IsInsideTree()) break;
                float s = field.GetGlobalTransform().Scale.Y;
                if (scales.Count == 0 || MathF.Abs(scales[^1] - s) > 1e-4f) scales.Add(s);
            }
            int madeOut = TextNode.Made - made0;
            GD.Print($"balloon scale: out, scales {string.Join(" ", scales.Select(s => s.ToString("0.###")))}, text nodes built {madeOut}, rescaled {FieldText.Rescaled - rescaled0}");
            Is(madeOut == 0, $"no text node is built while the balloon scales out ({madeOut})");

            GD.Print($"balloon scale: {(failures == 0 ? "ok" : $"FAIL {failures}")}");
            GetTree().Quit(failures == 0 ? 0 : 1);
        }
        catch (Exception ex) { GD.PrintErr($"balloon scale: {ex}"); GetTree().Quit(1); }
    }
}

using System;
using System.Text.Json.Nodes;
using Godot;
using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/field_text_filters.tscn, needs the game data for the text's fonts): a script text field
/// with filters (a drop shadow and a glow the script set) and one with the placement's filters, each synced 200 times
/// unchanged after a warm-up. The filters part of the look is not made again for an unchanged sync (it was a new layout
/// array and its string every sync): each sync stays under <see cref="Bound"/> bytes and builds nothing. Filters are kept
/// by value as in Flash: a filter or the read list changed after the set builds nothing until it is set again; a changed
/// filter set again, a filter added and set back and filters taken off build the text again, and a placement list
/// replaced by another does too. A script filter's alpha is kept: a changed alpha set again builds the text again, and an
/// unblurred shadow is drawn with it. Quits with 0 when all hold, else 1.
/// </summary>
public partial class FieldTextFiltersCheck : Node
{
    const long Bound = 64;

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { GD.PrintErr($"field text filters: {e}"); GetTree().Quit(1); }
    }

    async System.Threading.Tasks.Task Run()
    {
        var fails = new System.Collections.Generic.List<string>();
        void Is(bool ok, string what) { if (!ok) fails.Add(what); }
        var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
        var rt = new Runtime();
        var layout = new JsonObject { ["movie"] = "t", ["stage"] = new JsonObject { ["width"] = 800, ["height"] = 600 }, ["symbols"] = new JsonObject(), ["root"] = new JsonObject() };
        var scope = new UiScope(layout, assets);
        new Ms2.Avm2.Flash.Player(rt, layout).Start();

        AsTextField Field(string text)
        {
            var tf = (AsTextField)rt.GetClass("flash.text.TextField").Construct();
            tf.Symbol = new JsonObject
            {
                ["bounds"] = new JsonObject { ["x"] = 0.0, ["y"] = 0.0, ["w"] = 120.0, ["h"] = 20.0 },
                ["text"] = new JsonObject { ["size"] = 12.0, ["initial"] = "" },
            };
            tf.text = text;
            return tf;
        }

        var script = Field("script");
        var shadow = (AsDropShadowFilter)rt.GetClass("flash.filters.DropShadowFilter").Construct();
        var glow = (AsGlowFilter)rt.GetClass("flash.filters.GlowFilter").Construct();
        script.filters = new AsArray(rt, new object[] { shadow, glow });
        var placed = Field("placed");
        placed.PlaceFilters = new JsonArray(new JsonObject { ["type"] = "glow", ["color"] = "#000000", ["blurX"] = 2.0, ["blurY"] = 2.0, ["strength"] = 4.0 });
        var a = new FieldText(script, scope);
        var b = new FieldText(placed, scope);
        AddChild(a); AddChild(b);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Is(a.Built && b.Built, "the fields were not built");

        long PerSync(FieldText t, out bool built)
        {
            built = false;
            for (int i = 0; i < 20; i++) built |= t.Sync();
            long b0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++) built |= t.Sync();
            return (GC.GetAllocatedBytesForCurrentThread() - b0) / 200;
        }
        long sa = PerSync(a, out bool ba), sb = PerSync(b, out bool bb);
        GD.Print($"field text filters: script {sa} B/sync, placement {sb} B/sync");
        Is(sa < Bound, $"an unchanged sync of a field with script filters allocates {sa} B");
        Is(sb < Bound, $"an unchanged sync of a field with placement filters allocates {sb} B");
        Is(!ba && !bb, "an unchanged sync built the text again");

        // filters are kept by value (Flash): a filter or the read list changed in place changes nothing until it is set again
        var before = a.Node;
        shadow.blurX = 8;
        Is(!a.Sync() && a.Node == before, "a filter changed after it was set built the text again");
        script.filters = new AsArray(rt, new object[] { shadow, glow });
        Is(a.Sync() && a.Node != before, "a changed filter set again did not build the text again");
        Is(!a.Sync(), "the sync after a change built again");

        // a filter's alpha is its colour's alpha (DropShadowFilter::alphaSet / GlowFilter::alphaSet, sfr_as3_10.cpp:1218-1229):
        // a changed alpha set again builds the text again, and the shadow is drawn with it; alpha 1 writes the colour as before
        before = a.Node;
        shadow.alpha = 0.5;
        Is(!a.Sync() && a.Node == before, "a filter alpha changed after the set built the text again");
        script.filters = new AsArray(rt, new object[] { shadow, glow });
        Is(a.Sync() && a.Node != before, "a filter alpha changed and set again did not build the text again");
        Is(FieldText.FilterColor(0x123456, 1) == "#123456", "an opaque filter colour is not written as #rrggbb");
        Is(FieldText.FilterColor(0xff123456, 0.5) == "#1234567f", $"alpha 0.5 wrote {FieldText.FilterColor(0xff123456, 0.5)}, not #1234567f");
        var hard = Field("hard");
        var hardShadow = (AsDropShadowFilter)rt.GetClass("flash.filters.DropShadowFilter").Construct();
        hardShadow.blurX = hardShadow.blurY = 0;     // an unblurred shadow is the label's own: its colour can be read back
        hardShadow.alpha = 0.25;
        hard.filters = new AsArray(rt, new object[] { hardShadow });
        var h = new FieldText(hard, scope);
        AddChild(h);
        for (int i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        float ha = h.Node?.Label?.LabelSettings?.ShadowColor.A ?? -1;
        Is(Mathf.Abs(ha - 63 / 255f) < 1e-3f, $"a shadow with alpha 0.25 is drawn with alpha {ha}, not 63/255");

        before = a.Node;
        ((AsArray)script.filters).Items.Add(rt.GetClass("flash.filters.GlowFilter").Construct());
        Is(!a.Sync() && a.Node == before, "a filter added to the read list (not set back) built the text again");
        var list = (AsArray)script.filters;
        list.Items.Add(rt.GetClass("flash.filters.GlowFilter").Construct());
        script.filters = list;
        Is(a.Sync() && a.Node != before, "a filter added to the list and set back did not build the text again");
        before = a.Node;
        script.filters = new AsArray(rt, new object[] { glow });
        Is(a.Sync() && a.Node != before, "filters taken off did not build the text again");
        before = a.Node;
        script.filters = null;
        Is(a.Sync() && a.Node != before, "filters set to none did not build the text again");
        Is(!a.Sync(), "a field without filters built again");

        before = b.Node;
        placed.PlaceFilters = new JsonArray(new JsonObject { ["type"] = "glow", ["color"] = "#ffffff", ["blurX"] = 2.0, ["blurY"] = 2.0, ["strength"] = 4.0 });
        Is(b.Sync() && b.Node != before, "another placement list did not build the text again");
        before = b.Node;
        placed.PlaceFilters = (JsonArray)placed.PlaceFilters.DeepClone();
        Is(!b.Sync() && b.Node == before, "an equal placement list built the text again");

        GD.Print($"field text filters: {(fails.Count == 0 ? "ok" : "FAIL " + string.Join("; ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }
}

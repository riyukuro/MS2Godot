using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Pack;
using Ms2.Ui;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Check (res://tests/item_icons.tscn, on a display: it reads textures back) of the readers of the item icons
/// (<see cref="UiAssets.ImageReady"/>):
/// <list type="bullet">
/// <item>icons that are not in memory are asked for and arrive with the pixels <see cref="UiAssets.ImageFile"/> gives, the main
/// thread reading and decoding none; the same question again starts no second read;</item>
/// <item>one that is in memory or known to be absent is ready at once;</item>
/// <item>one asked for a row beside the page becomes no texture before a slot asks, and is ready then; while many wait such
/// questions are refused, and decoded ones nobody takes are let go;</item>
/// <item>an icon loaded on the main thread while its read waits is not made twice.</item>
/// </list>
/// Needs MS2_DATA (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class ItemIconsCheck : Node
{
    readonly List<string> fails = new();
    void Is(bool ok, string what) { if (!ok) fails.Add(what); }

    async Task Frame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    async Task<bool> Until(Func<bool> done)
    {
        for (ulong end = Time.GetTicksMsec() + 20000; Time.GetTicksMsec() < end;) { if (done()) return true; await Frame(); }
        return done();
    }

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        foreach (string f in fails) GD.Print("item icons FAIL: " + f);
        GD.Print("item icons: " + (fails.Count == 0 ? "ok" : $"FAIL {fails.Count}"));
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static byte[] Pixels(Texture2D t) { using var i = t.GetImage(); return i.GetData(); }

    async Task Run()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var items = GameTables.Shared(packs, GameOptions.StringLanguage).Items;
        var entries = items.Ids().Select(items.Get).Where(d => d != null).Select(d => As3View.PackImage(d.IconPath)).Where(e => e != null)
            .Distinct(StringComparer.OrdinalIgnoreCase).Where((_, i) => i % 7 == 0).Where(e => packs.Exists("Resource/Image", e)).Take(400).ToList();
        Is(entries.Count == 400, $"400 icons of items ({entries.Count})");
        var assets = new UiAssets(packs);

        // a page
        var page = entries.Take(48).ToList();
        ulong t0 = Time.GetTicksUsec();
        Is(page.All(e => !assets.ImageReady(e)), "an icon that was never read is not ready");
        ulong asked = Time.GetTicksUsec() - t0;
        foreach (string e in page) assets.ImageReady(e);
        Is(await Until(() => page.All(e => assets.ImageReady(e))), "the page's icons arrive");
        Is(assets.ImagesRead == page.Count, $"each is read once ({assets.ImagesRead} reads of {page.Count})");
        Is(assets.IconsPending == 0, $"nothing is left to take ({assets.IconsPending})");
        var made = page.Select(e => assets.ImageFile(e)).ToList();
        Is(assets.ImageDecodes == 0 && assets.ImageArchiveReads == 0, $"the main thread read none ({assets.ImageDecodes})");
        var plain = new UiAssets(packs);
        for (int i = 0; i < page.Count; i++)
        {
            var want = plain.ImageFile(page[i]);
            Is(want != null && made[i] != null && want.GetSize() == made[i].GetSize() && Pixels(want).AsSpan().SequenceEqual(Pixels(made[i])), $"{page[i]} has the file's pixels");
        }
        GD.Print($"item icons: asking for {page.Count} took {asked} us on the main thread");

        // absent
        const string None = "item/icon/there_is_no_such_icon.png";
        assets.ImageReady(None);
        Is(await Until(() => assets.ImageReady(None)) && assets.ImageFile(None) == null && assets.ImageReady(None), "an absent icon is known to be absent");
        Is(assets.ImageReady(null) && assets.ImageReady(""), "no icon is ready");

        // beside the page
        var near = entries.Skip(48).Take(12).ToList();
        int live = assets.LiveImageCount, before = assets.ImagesRead;
        foreach (string e in near) { assets.ImageNear(e); assets.ImageNear(e); }
        Is(await Until(() => assets.ImagesRead == before + near.Count), $"the rows beside the page are read once ({assets.ImagesRead - before})");
        for (int i = 0; i < 5; i++) await Frame();
        Is(assets.LiveImageCount == live && assets.IconsPending == near.Count, $"no texture before a slot asks ({assets.LiveImageCount - live}, {assets.IconsPending})");
        Is(near.All(e => assets.ImageReady(e)), "a slot that shows one has it at once");
        Is(near.All(e => assets.ImageFile(e) != null) && assets.ImageDecodes == 0, $"and the main thread read none ({assets.ImageDecodes})");

        // more than the readers take: the ones beside the page are refused, what nobody takes is let go
        var many = entries.Skip(60).ToList();
        before = assets.ImagesRead;
        foreach (string e in many) assets.ImageNear(e);
        int kept = assets.IconsPending;
        Is(kept < many.Count && kept >= UiAssets.IconsWaiting, $"only so many wait ({kept} of {many.Count})");
        Is(await Until(() => assets.ImagesRead == before + kept), "they are read");
        assets.ImageReady(many[^1]);
        Is(assets.IconsPending <= UiAssets.IconsKept + 2, $"decoded ones nobody took are let go ({assets.IconsPending})");
        Is(await Until(() => assets.ImageReady(many[^1])) && await Until(() => assets.ImageReady(many[0])), "one that was refused or let go comes when it is asked for");

        // the same for ones that are absent
        var gone = Enumerable.Range(0, UiAssets.IconsWaiting).Select(i => $"item/icon/there_is_no_icon_{i}.png").ToList();
        before = assets.ImagesRead;
        int held = assets.IconsPending;
        foreach (string e in gone) assets.ImageNear(e);
        int asks = assets.IconsPending;
        Is(asks > held + UiAssets.IconsKept / 2, $"absent ones are asked for ({asks - held})");
        Is(await Until(() => assets.ImagesRead >= before + gone.Count), $"they are looked for ({assets.ImagesRead - before})");
        assets.ImageNear(gone[0] + "x");
        Is(assets.IconsPending <= UiAssets.IconsKept + 2, $"absent ones nobody took are let go ({assets.IconsPending})");

        // the main thread needs one itself while its read waits
        var both = new UiAssets(packs);
        foreach (string e in page) both.ImageReady(e);
        var now = page.Select(e => both.ImageFile(e)).ToList();
        for (int i = 0; i < 30; i++) await Frame();
        Is(page.All(e => both.ImageReady(e)) && both.IconsPending == 0, $"a read the main thread overtook leaves nothing ({both.IconsPending})");
        Is(page.Select(e => both.ImageFile(e)).SequenceEqual(now), "and makes no second texture");
        Is(both.LiveImageCount == page.Count, $"one texture each ({both.LiveImageCount})");
    }
}

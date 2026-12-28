using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The npc talk at the screen's side, in both forms.</summary>
public partial class NoticeLookDriver
{
    async Task SideTalk(string how, bool all)
    {
        if (Get(hud, "sidePopup") is not SidePopupTalkController c) { Fail("no side talk"); return; }
        c.Ticks = () => (long)tick;
        c.ServerTime = () => 1000 + (long)((tick - 1_000_000) / 1000);
        var slot = hud.GetType().GetField("sidePopupMovie", Private);
        var show = hud.GetType().GetMethod("LoadSidePopup", Private, Type.EmptyTypes);
        if (slot.GetValue(hud) == null) show.Invoke(hud, null);
        var make = hud.GetType().GetMethod("NewSidePopup", Private, Type.EmptyTypes).CreateDelegate<Func<MovieDialog>>(hud);
        var part = new Part("side talk", "sidePopupMovie", "ShowSidePopup", () => c.PartHost != null, () => c.Native?.Step(),
            () => slot.SetValue(hud, ((MovieDialog)slot.GetValue(hud)).ReplacedBy(make)));
        SidePopupTalkParam Popup(int kind, string icon, string text) => new(kind, "", icon, 3000, "", "", text)
        {
            MapName = "Tria", MapTile = c.Model.Tables.CommonResource("WORLDMAP_TILE_PATH") + "02000001.png", Expire = "9000000", UserValue = "7",
            Extra = [("groom", "Groom"), ("bride", "Bride"), ("hall", "A hall"), ("date", "12/26"), ("npc", "Ruana"), ("weddingType", kind == 6 ? "2" : "1")],
        };
        Action<int> Said(int kind, string icon, string text) => Once(() => c.ShowPopup(Popup(kind, icon, text) with { Kind = Math.Min(kind, 5) }));
        // the data names no picture for these two: the first of the player's own packs
        var packs = ((UiAssets)Get(hud, "assets")).Packs;
        string First(string folder) => packs.List("Resource/Image").Where(e => e.Contains(folder, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).Select(e => e[(e.LastIndexOf('/') + 1)..^4]).FirstOrDefault() ?? "";
        string cut = First("quest/cutin/"), low = First("quest/portrait/");
        const string Speaker = SidePopupTalkController.FieldWarIcon;
        await Case(part, "side-talk" + how, Said(0, Speaker, Marked), all ? [2, 8, 14, 20, 30, 40, 60, 184, 190, 196] : [60]);
        await Case(part, "side-war" + how, Said(4, Speaker, Short), all ? [2, 10, 20, 35, 60, 184, 200, 260] : [60, 260]);
        await Case(part, "side-wedding" + how, Said(5, "", ""), all ? [2, 10, 20, 35, 60, 184, 200, 260] : [60, 260]);
        await Case(part, "side-bottom" + how, Said(3, low, Marked), all ? [2, 8, 14, 60, 184, 190] : [60]);
        await Case(part, "side-talk-long" + how, Said(0, Speaker, Long), 60);
        if (!all) return;
        await Case(part, "side-weddings", Said(6, "", ""), 60);
        await Case(part, "side-cut", Said(2, cut, ""), 2, 6, 12, 18, 22, 60, 184, 190);
        await Case(part, "side-bottom-long", Said(3, low, Long), 60);
        Say($"pictures: cut-in '{cut}', bottom '{low}'");
    }

    /// <summary>The page of a story chapter: its name, and the book with its rewards, in both forms.</summary>
    async Task ChapterPage(string how, bool all)
    {
        var show = hud.GetType().GetMethod("ShowChapterBook", Private, null, [typeof(int), typeof(bool), typeof(ChapterBookController)], null);
        var slot = hud.GetType().GetField("chapterBookMovie", Private);
        ChapterBookController page = null;
        var part = new Part("chapter page", "chapterBookMovie", "ShowChapterBookForm", () => page?.PartHost != null, () =>
        {
            page?.Native?.Step();
            // the button's own light runs by the canvas's time, which is the check's here
            if (page?.Native == null || slot.GetValue(hud) is not MovieDialog { View: { } view }) return;
            foreach (var c in view.FindChildren("*", "", true, false)) if (c is ChapterBookCanvas canvas) { canvas.SetProcess(false); canvas._Process(Frame / 1000); }
        }, () =>
        {
            if (slot.GetValue(hud) is MovieDialog up && IsInstanceValid(up)) { up.Host.Unload(); up.Free(); }
            slot.SetValue(hud, null);
            page = null;
        }, Late: true);
        Action<int> Opened(int id, bool epilogue) => Once(() =>
        {
            show.Invoke(hud, [id, epilogue, page = new ChapterBookController { Ticks = () => (long)tick }]);
            Own(part);
        });
        var tables = ((SidePopupTalkController)Get(hud, "sidePopup")).Model.Tables;
        var books = tables.ChapterBooks.Books.ToList();
        int two = books.First(b => b.Prologue != 0 && b.Rewards.Count > 1).Id, full = books.OrderByDescending(b => tables.ChapterBookDesc(b.Id)?.Length ?? 0).First().Id;
        await Case(part, "book-name" + how, Opened(two, false), all ? [10, 60, 130, 250, 330, 380, 410] : [250]);
        await Case(part, "book" + how, Opened(two, true), all ? [10, 60, 112, 130, 150, 180, 330] : [180]);
        await Case(part, "book-long" + how, Opened(full, true), 180);
        var item = books.FirstOrDefault(b => b.Rewards.Any(r => r.Type == 1));
        if (all && item != null) await Case(part, "book-item", Opened(item.Id, true), 180);
        await Case(part, "book-goes" + how, n =>
        {
            Opened(two, true)(n);
            if (n != 200) return;
            var p = page.Host.Player;
            if (page.Native is { } native) { var at = native.PlaceOf(NativeChapterBook.Spot.Ok); p.Click(at.X + at.W / 2, at.Y + at.H / 2); }
            else p.Click(p.StageW / 2 - 598 + 761.9 + 84, p.StageH / 2 - 501 + 853.5 + 27);
        }, 190, 205, 215, 230);   // seen before the press: the button's light only runs on a page that was drawn
    }
}

using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The quest postbox beside its movie, with few rows and with more than it shows at once; on a phone clear of what the player
/// holds, its rows large enough for a finger, and one quest for one tap.</summary>
public partial class FieldTalkDriver
{
    MovieDialog PostDialog => (MovieDialog)Get("questPostBoxMovie");

    async Task<QuestPostBoxDialogController> OpenPost(int quests, bool classicNames = true)
    {
        if (PostDialog != null) { ((QuestPostBoxDialogController)Get("questPostBox")).Close(); await Seconds(.6); }
        Call(hud, "ToggleQuestPostBox");
        await Seconds(1.2);
        var c = (QuestPostBoxDialogController)Get("questPostBox");
        c.PostboxQuests = () => [.. Enumerable.Range(1, quests)];
        c.QuestType = static q => (q % 3) switch { 0 => 0, 1 => 2, _ => 11 };
        c.QuestTitle = q => q % 4 == 3 ? classicNames ? "A quest with a rather long name" : "A quest with a name that is so long that its row has no room for all of it" : $"The quest with the number {q}";
        c.QuestLevel = static q => q * 7;
        c.RefreshQuestList();
        await Seconds(.4);
        return c;
    }

    static Vector2 PostAt(MovieDialog m, in ChatRect at)
    {
        var (x, y) = ((AsDisplayObject)m.Host.Entity).LocalToGlobal(at.X, at.Y);
        return OnScreen(m, x, y, at.W, at.H).GetCenter();
    }

    void Mouse(Vector2 at) => Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });

    async Task Post()
    {
        if (Phone) { await PostPhone(); return; }
        var rows = new QuestPostWindow();
        rows.SetRows([.. Enumerable.Range(1, 20).Select(static q => new QuestPostRow(q, "", "", ""))]);
        var seen = new List<(string Name, Image Picture)>();
        foreach (bool classic in new[] { true, false })
        {
            Mode(classic);
            var c = await OpenPost(0);
            Check(c.Native == null == classic, $"post: the form is not the chosen one (original {classic})");
            seen.Add(("post-empty", await Drawn(PostDialog)));
            if (!classic) PostTitles();
            await OpenPost(4);
            seen.Add(("post-few", await Drawn(PostDialog)));
            await OpenPost(20);
            seen.Add(("post-many", await Drawn(PostDialog)));
            foreach (var (name, at) in new[] { ("row", rows.RowBox(2)), ("close", rows.Close), ("up", new ChatRect(rows.Scroll.X, rows.Scroll.Y, 24, 25)), ("down", new ChatRect(rows.Scroll.X, rows.Scroll.Y + 25 + rows.Scroll.Track, 24, 25)) })
            {
                Mouse(PostAt(PostDialog, at));
                await Seconds(.5);
                seen.Add(("post-over-" + name, await Drawn(PostDialog)));
            }
            Mouse(Vector2.Zero);
            await Tap(PostAt(PostDialog, rows.RowBox(3)));
            await Seconds(.5);
            seen.Add(("post-chosen", await Drawn(PostDialog)));
            Mouse(Vector2.Zero);
            await Seconds(.3);
            for (int i = 0; i < 3; i++) await Tap(PostAt(PostDialog, new ChatRect(rows.Scroll.X, rows.Scroll.Y + 25 + rows.Scroll.Track, 24, 25)));
            Mouse(Vector2.Zero);
            await Seconds(.5);
            seen.Add(("post-down", await Drawn(PostDialog)));
        }
        for (int i = 0; i < seen.Count / 2; i++) Judge(seen[i].Name, seen[i].Picture, seen[i + seen.Count / 2].Picture);
        foreach (var (_, p) in seen) p.Dispose();
        using (var all = await Shot()) Save(all, "post-screen");

        // the option is switched while it is open
        var open = await OpenPost(20);
        Mode(true);
        await Seconds(1);
        Check(open.Native == null && PostDialog != null && !open.IsClosed && open.Listed.Count == 20, "post: the movie does not go on with the list");
        Mode(false);
        await Seconds(1);
        Check(open.Native != null && PostDialog != null && !open.IsClosed && open.Listed.Count == 20, "post: our window does not go on with the list");
        await Tap(PostAt(PostDialog, rows.Close));
        await Seconds(1);
        Check(PostDialog == null, "post: its cross does not close it");
    }

    void PostTitles()
    {
        float size = CanvasOf<QuestPostCanvas>(PostDialog)?.TitleSize ?? 0;
        Say($"post: its title and the line under the list are drawn {size:0.00} times as large");
        Check(size >= Math.Min(TextGrown, 1.2f), "post: its title or the line under the list does not follow the text size");
    }

    async Task PostPhone()
    {
        Mode(false);
        await Seconds(1.5);
        var c = await OpenPost(20, false);
        if (PostDialog?.QuestPost is not { } host) { Fail("post: the original window opened"); return; }
        var w = host.Window;
        Check(w.Fingers, "post: it has not the form for fingers");
        var (x, y, wide, high) = host.RestBox;
        var box = OnScreen(PostDialog, x, y, wide, high);
        float unit = box.Size.X / (float)wide, mm = Layout.PxPerMm;
        Say($"post on a phone: {box}, a row {w.Step * unit / mm:0.0} mm, its letters {16 * unit / mm:0.0} mm, its cross {w.Close.W * unit / mm:0.0}x{w.Close.H * unit / mm:0.0} mm");
        Check(PhoneWindows.HasScreen && GetViewport().GetVisibleRect().Encloses(box), $"post: {box} has not the screen for itself");
        Check(w.Step * unit >= 6.9f * mm && Math.Min(w.Close.W, w.Close.H) * unit >= 6.9f * mm, "post: a row or the cross is too small for a finger");
        using (var all = await Shot()) Save(all, "post-phone");
        float least = Enumerable.Range(0, Math.Min(w.ShownRows, w.Rows.Count)).Min(i => CanvasOf<QuestPostCanvas>(PostDialog)?.NameSize(i) ?? 0);
        Check(least >= .8f, $"post: a long name is drawn at {least:0.00} of its size");
        PostTitles();
        int picked = 0;
        c.PostSelected += _ => picked++;
        await Tap(PostAt(PostDialog, w.RowBox(1)));
        await Seconds(.4);
        Check(picked == 1, $"post: one tap on a quest picks {picked}");
        await Tap(PostAt(PostDialog, w.Close));
        await Seconds(1);
        Check(PostDialog == null, "post: its cross does not close it");
    }
}

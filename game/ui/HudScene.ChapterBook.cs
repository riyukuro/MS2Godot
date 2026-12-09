using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The chapter book page (UIChapterBook 0x4f37, <see cref="ChapterBookController"/>): a story quest that opens or closes a
/// chapter shows it (<see cref="QuestNotices.OpenChapterBook"/>), after the reward notify's toasts are blocked.
/// </summary>
public partial class HudScene
{
    MovieDialog chapterBookMovie;
    ChapterBookController chapterBook;

    /// <summary>
    /// CStoryQuest's open (stringtable.cpp:178-184, :226-231): RewardNotify.BlockToasts, then the page loads (again) with the
    /// chapter book id as its prologue or epilogue; its onHide hides it and lets the toasts through.
    /// </summary>
    void ShowChapterBook(int bookId, bool epilogue) => ShowChapterBook(bookId, epilogue, new ChapterBookController());

    /// <summary>The same with the page's controller given: the scene check passes one whose entity is not found, a page whose movie fails to load.</summary>
    void ShowChapterBook(int bookId, bool epilogue, ChapterBookController page)
    {
        EnsureRewardNotify().Block = true;
        var old = chapterBook;   // the page this one replaces: when this one does not load, it is gone and gives its hold back
        if (chapterBookMovie != null && GodotObject.IsInstanceValid(chapterBookMovie)) { chapterBookMovie.Host.Unload(); chapterBookMovie.QueueFree(); }
        chapterBookMovie = null;
        var c = chapterBook = page;
        c.Prologue = epilogue ? 0 : bookId;
        c.Epilogue = epilogue ? bookId : 0;
        c.RewardNotify = () => rewardNotify;
        c.Line = (text, kind) => ChatLog.AddSystemLine(text, kind);
        MovieDialog dlg = null;
        // the movie's own onHide call is still running: the unload waits for the frame's end
        c.Hidden += () => Callable.From(() =>
        {
            if (dlg == null || !GodotObject.IsInstanceValid(dlg)) return;
            dlg.Host.Unload(); dlg.QueueFree();
            if (chapterBookMovie == dlg) chapterBookMovie = null;
            GD.Print("chapter book: hidden");
        }).CallDeferred();
        chapterBookMovie = dlg = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        // a page whose movie did not load never runs OnLoadComplete, so no onHide would come to give the keys back: the client takes
        // them only for a page that is up (vfunc_2), and a failed load leaves the pc free and the toasts through
        if (!dlg.Loaded)
        {
            GD.PushWarning($"chapter book: the page's movie did not load, book {bookId} not shown");
            chapterBookMovie = null;
            chapterBook = null;
            old?.Hide();
            dlg.Free();
            EnsureRewardNotify().Block = false;
            return;
        }
        // FUN_140e0a850 / FUN_140e0a890 show the page (vfunc_2, uichapterbook.cpp:195): the move and attack channels of the key
        // layers are taken with it, so the own pc stands still while the book is up. The page's onHide gives them back (vfunc_3);
        // a page that leaves the tree any other way (the HUD's teardown, the movie unloaded) gives them back there. A book that
        // replaces another one keeps the layer (a set member), so only the page this scene still holds gives it back.
        c.Show();
        dlg.TreeExiting += () => { if (chapterBook == c) c.Hide(); };
        // the page loads into CommonDepth 0x23 (m_2c, uichapterbook.cpp:56), the guide event's layer, after the guide event
        // (loaded at init): its own canvas layer, at the end of the guide's run, so the guide's tip and arrows stay under it
        ((Node)guideEventLayer ?? uiRoot).AddChild(dlg);
        GD.Print($"chapter book: {(epilogue ? "epilogue" : "prologue")} {bookId}");
    }

    /// <summary>Whether the chapter book's movie is up.</summary>
    public bool ChapterBookUp => chapterBookMovie != null && GodotObject.IsInstanceValid(chapterBookMovie);
}

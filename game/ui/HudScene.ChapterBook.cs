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
    void ShowChapterBook(int bookId, bool epilogue)
    {
        EnsureRewardNotify().Block = true;
        if (chapterBookMovie != null && GodotObject.IsInstanceValid(chapterBookMovie)) { chapterBookMovie.Host.Unload(); chapterBookMovie.QueueFree(); }
        chapterBookMovie = null;
        var c = chapterBook = new ChapterBookController
        {
            Prologue = epilogue ? 0 : bookId,
            Epilogue = epilogue ? bookId : 0,
            RewardNotify = () => rewardNotify,
            Line = (text, kind) => ChatLog.AddSystemLine(text, kind),
        };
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
        // the page loads into CommonDepth 0x23 (m_2c, uichapterbook.cpp:56), the guide event's layer, after the guide event
        // (loaded at init): its own canvas layer, at the end of the guide's run, so the guide's tip and arrows stay under it
        ((Node)guideEventLayer ?? uiRoot).AddChild(dlg);
        GD.Print($"chapter book: {(epilogue ? "epilogue" : "prologue")} {bookId}");
    }

    /// <summary>Whether the chapter book's movie is up.</summary>
    public bool ChapterBookUp => chapterBookMovie != null && GodotObject.IsInstanceValid(chapterBookMovie);
}

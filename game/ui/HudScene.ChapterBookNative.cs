using Godot;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;

namespace Ms2Godot.Ui;

/// <summary>The page of a story chapter drawn by the engine in place of its movie, and when the movie is shown instead: with the option
/// "Original windows", or when the player's UI packs lack a part.</summary>
public partial class HudScene
{
    Native.NativeWindowArt chapterBookArt;
    Task<Native.NativeWindowArt> chapterBookArtStarted;
    bool chapterBookArtBroken;

    void PrepareChapterBookArt()
    {
        if (!Settings.OriginalInventory && chapterBookArt == null && chapterBookArtStarted == null && !chapterBookArtBroken)
            chapterBookArtStarted = Native.NativeWindowArt.StartNotice(assets, Native.ChapterBookCanvas.Movie, Native.ChapterBookCanvas.Ask);
    }

    Native.NativeWindowArt ChapterBookArt() =>
        PartArt(ref chapterBookArt, ref chapterBookArtStarted, ref chapterBookArtBroken, Native.ChapterBookCanvas.Movie, Native.ChapterBookCanvas.Ask, "chapter page");

    MovieDialog NewChapterBook(ChapterBookController page)
    {
        var window = ScreenMode.PixelSize(GetWindow());
        page.PartHost?.Release();
        if (ChapterBookArt() == null) return new MovieDialog(assets, page, hudModel, window);
        var dialog = new MovieDialog(assets, page, hudModel, window, native: NativeChapterBook.NewHost(page));
        if (page.Native is not { } part) return dialog;
        dialog.View.AddNative(part.Root, () => new Native.ChapterBookCanvas(part, assets, chapterBookArt, dialog.View.ResolveImage, what =>
        {
            RefusePart(ref chapterBookArt, ref chapterBookArtBroken, "chapter page", what);
            if (IsInsideTree()) ShowChapterBookForm();
        }));
        return dialog;
    }

    /// <summary>The option was switched, or the pictures are missing: the page that is up comes again in the other form.</summary>
    void ShowChapterBookForm()
    {
        if (!ChapterBookUp || chapterBook is null or { Native.Leaving: true }) return;     // a page on its way out goes in its own form
        if (ChapterBookArt() != null == (chapterBook.PartHost != null)) return;
        ShowChapterBook(Math.Max(chapterBook.Prologue, chapterBook.Epilogue), chapterBook.Epilogue != 0);
    }

    /// <summary>Per frame. On a phone the page keeps clear of the cut-out and the rounded corners.</summary>
    void TickNativeChapterBook()
    {
        if (chapterBook?.Native is not { Shown: not null } part) return;
        part.PhoneRoom = PhoneHelps && chapterBookMovie is { View: not null } m ? SafeRoomOf(m) : null;
        part.Step();
    }

    /// <summary>The part of the screen that can be seen and pressed everywhere, in the units of a movie's stage.</summary>
    Ms2.Avm2.Flash.RectD? SafeRoomOf(MovieDialog m)
    {
        if (m.Host.Entity is not AsDisplayObject e) return null;
        var metrics = PhoneUi.MetricsFor(GetWindow(), PhoneHouseWindow.LayoutWidth);
        var stage = m.View.GetGlobalTransformWithCanvas();
        var (x0, y0) = e.LocalToGlobal(0, 0);
        var (x1, _) = e.LocalToGlobal(1, 0);
        var origin = stage * new Vector2((float)x0, (float)y0);
        float unit = (stage * new Vector2((float)x1, (float)y0)).X - origin.X, gap = metrics.Gap;
        if (unit <= 0f) return null;
        return new((metrics.SafeLeft + gap - origin.X) / unit, (metrics.SafeTop + gap - origin.Y) / unit,
            (metrics.SafeRight - metrics.SafeLeft - 2 * gap) / unit, (metrics.SafeBottom - metrics.SafeTop - 2 * gap) / unit);
    }
}

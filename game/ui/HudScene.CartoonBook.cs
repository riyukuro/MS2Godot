using System;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// The story book viewer: UICartoonDialog (0x4e87, movie uicartoondialog) with its C++ side as
/// <see cref="CartoonDialogController"/>, opened by the StoryBook packet (a story book item used). The book and page stay in
/// <see cref="CartoonBook"/> across opens, as the client's one UICartoonDialog keeps them. Page Up and Page Down turn the
/// pages while it is up (its vfunc_13).
/// </summary>
public partial class HudScene
{
    MovieDialog cartoonMovie;
    CartoonDialogController cartoon;
    CartoonBook cartoonBook;
    Action unwatchCartoonBook;

    CartoonBook CartoonBookState => cartoonBook ??= NewCartoonBook();

    CartoonBook NewCartoonBook()
    {
        var b = new CartoonBook(() => hudModel?.Tables.StoryBooks);
        b.LayerChanged += MoveCartoon;
        return b;
    }

    /// <summary>The viewer's host for its layer: a book at layer 0x22 (PopupModal) goes over the modal message box, the
    /// rest load with the HUD's dialogs.</summary>
    Node CartoonHost => (CartoonBookState.OverModal ? cartoonOverModalLayer : null) ?? (Node)uiRoot;

    /// <summary>FUN_1418dfb30's move of an open viewer (RemoveFromLayer / AddToLayer / SwapDepthLayer): the loaded movie goes
    /// to the host its new layer picks, e.g. a book open with the dialogs that the UGC terms guide opens over its box.</summary>
    void MoveCartoon()
    {
        if (cartoonMovie == null) return;
        var host = CartoonHost;
        if (cartoonMovie.GetParent() != host) cartoonMovie.Reparent(host, false);
    }

    bool CartoonOpen => cartoonMovie != null && cartoon?.IsClosed == false;

    /// <summary>The ctor's RegisterHandler(0x88, OnBookPacket): the StoryBook packet goes to the book.</summary>
    void WatchCartoonBook()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        Action<int> onBook = StoryBookPacket;
        live.StoryBookReceived += onBook;
        unwatchCartoonBook = () => live.StoryBookReceived -= onBook;
    }

    /// <summary>OnBookPacket (FUN_1418dfc60): an open viewer redraws from the first page, a closed one opens. A viewer still
    /// loading is open too: the redraw has no movie to draw on yet and its OnLoadComplete draws the new book.</summary>
    void StoryBookPacket(int bookId) => CartoonBookState.OnPacket(bookId, CartoonOpen ? cartoon : null, OpenCartoon);

    /// <summary>CUIService::OpenDialog(0x4e87): a fresh movie over the kept book.</summary>
    void OpenCartoon()
    {
        if (GuideRefusesOpen("CartoonDialog")) return;
        CloseCartoonMovie();
        var c = cartoon = new CartoonDialogController(CartoonBookState);
        c.Unloaded += () => { if (cartoon == c) CloseCartoonMovie(); };
        CartoonHost.AddChild(cartoonMovie = NewCartoonView());
    }

    void CloseCartoonMovie()
    {
        if (cartoonMovie == null) return;
        var m = cartoonMovie;
        cartoonMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }

    /// <summary>
    /// UICartoonDialog::vfunc_13 (@0x1418df7e0) in the key walk: Page Up / Page Down pressed turn the pages and take the key;
    /// their release and Esc's go to the movie and on. Esc pressed is the dialog walk's (<see cref="DialogKeys"/>, the
    /// controller's EscapeKey). The physical key is read through the HUD's one key table (<see cref="IdOfGodotKey"/>), so the
    /// ids the dialog checks are the short keys the cast walk skips.
    /// </summary>
    bool CartoonKeys(InputEvent e)
    {
        if (!CartoonOpen || e is not InputEventKey { Echo: false } k || UiFocus.IsTyping) return false;
        int key = IdOfGodotKey(k.PhysicalKeycode);
        if (key is not (CartoonBook.PrevKey or CartoonBook.NextKey or CartoonBook.EscKey)) return false;
        if (!k.Pressed) { cartoon.KeyUp(key); return false; }
        if (!ViewShown(cartoonMovie)) return false;
        return key != CartoonBook.EscKey && cartoon.KeyDown(key);
    }

    /// <summary>For a live check: the open viewer's book and the pages drawn so far, null when closed.</summary>
    public (int Book, int Page)? StoryBookScripted() => CartoonOpen && cartoon.Host != null ? (CartoonBookState.BookId, CartoonBookState.Page) : null;

    public void StoryBookTurnScripted() { if (CartoonOpen) cartoon.OnCallback(CartoonView.Next, Array.Empty<object>()); }

    public void StoryBookCloseScripted() { if (CartoonOpen) cartoon.Close(); }
}

using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>
/// UICartoonDialog (UI id 0x4e87, movie uicartoondialog; ms2/client/ms2/uicameraeditdialog.cpp:600-850), the story book
/// viewer the StoryBook packet opens (a story book item used): one or two pages of a <see cref="StoryBookTable"/> book, turned
/// by the movie's m_prev / m_next buttons or Page Up / Page Down. The book and page live in <see cref="CartoonBook"/>, which
/// outlasts the movie; this is the open movie's side. The ctor (@0x1418df4e0, :601) turns the tween on and registers the
/// packet handler (the host's).
/// </summary>
public sealed partial class CartoonDialogController : UiController, ICartoonPages
{
    public const int UiId = CartoonBook.UiId;

    readonly CartoonBook book;
    bool keysTaken;

    public CartoonDialogController(CartoonBook book) { this.book = book; }

    /// <summary>The state this movie draws.</summary>
    public CartoonBook Book => book;

    public override string Movie => "uicartoondialog";
    protected override bool TweenEnabled => true;   // UICartoonDialog ctor: SetTweenEnabled(1) (uicameraeditdialog.cpp:605)
    public override string TypeName => "CartoonDialog";           // GetTypeName
    protected override string EntityMethod => "alignment";        // Dialog's

    /// <summary>m_e0 as the book left it (4, or the layer OpenBook asked for).</summary>
    public override int EntityLayer => book.EntityLayer;

    /// <summary>m_2c as the book left it (<see cref="CommonDepth.Dialog"/>, or the layer OpenBook asked for).</summary>
    public override int LoadLayer => book.Layer;

    /// <summary>OnLoadComplete (@0x1418df790, :633): UIDialog's, the short keys Page Down and Page Up taken (so the quick
    /// slots bound to them cast nothing while the book is up), then the draw.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (!keysTaken)     // the other form of an open viewer loads too
        {
            keysTaken = true;
            Model.Keys.AddShortKey(CartoonBook.NextKey);
            Model.Keys.AddShortKey(CartoonBook.PrevKey);
        }
        book.Again(this);
    }

    /// <summary>vfunc_67 (@0x1418df710, :621): UIDialog's close, the book state reset and the short keys given back.</summary>
    public override void Close()
    {
        base.Close();
        book.Reset();
        if (!keysTaken) return;
        keysTaken = false;
        Model.Keys.RemoveShortKey(CartoonBook.NextKey);
        Model.Keys.RemoveShortKey(CartoonBook.PrevKey);
    }

    /// <summary>vfunc_28 (@0x1418dfa90): after UIDialog's calls, "onPrev" and "onNext" (ignoring case) turn the pages.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "onPrev", StringComparison.OrdinalIgnoreCase)) { book.Prev(this); return true; }
        if (string.Equals(name, "onNext", StringComparison.OrdinalIgnoreCase)) { book.Next(this); return true; }
        return false;
    }

    /// <summary>vfunc_13 (@0x1418df7e0, :642), its Esc part: UIDialog's close takes the key first; when it does not, the movie
    /// gets handleEscDown and the key goes on.</summary>
    public override bool EscapeKey()
    {
        if (base.EscapeKey()) return true;
        if (Native == null && Host?.Entity != null) Host.Invoke("handleEscDown");   // the client passes a bool the method does not declare
        return false;
    }

    /// <summary>
    /// vfunc_13, a key pressed: with the movie loaded (m_30) Page Up turns back (FUN_1418e0010) and Page Down on
    /// (FUN_1418dffc0), each telling the movie handleKeyDown(prev) and taking the key. The key codes are Gamebryo's
    /// (<see cref="CartoonBook.PrevKey"/>, <see cref="CartoonBook.NextKey"/>).
    /// </summary>
    public bool KeyDown(int key)
    {
        if (Host?.Entity == null) return false;
        if (key == CartoonBook.PrevKey) { book.Prev(this); HoldKey(true, true); return true; }
        if (key == CartoonBook.NextKey) { book.Next(this); HoldKey(false, true); return true; }
        return false;
    }

    /// <summary>vfunc_13, a key released: Page Up / Page Down give the movie handleKeyUp(prev), Esc handleEscUp; the
    /// key goes on.</summary>
    public void KeyUp(int key)
    {
        if (Host?.Entity == null) return;
        if (key == CartoonBook.PrevKey) HoldKey(true, false);
        else if (key == CartoonBook.NextKey) HoldKey(false, false);
        else if (key == CartoonBook.EscKey && Native == null) Host.Invoke("handleEscUp");
    }

    void HoldKey(bool prev, bool down)
    {
        if (Native is { } n)
        {
            n.Hold(prev, down);
            // as the movie's button: heard while it can still be pressed after the turn, so not at the turn to the last page or the first
            if (down && (prev ? n.PrevOn : n.NextOn)) UiSound.Play(UiSound.ButtonClick);
        }
        else Host.Invoke(down ? "handleKeyDown" : "handleKeyUp", prev);
    }

    bool ICartoonPages.HasDialog => Host?.Entity != null;

    void ICartoonPages.RemoveAll() { if (Native is { } n) n.Clear(); else Host.Invoke("removeAll"); }

    void ICartoonPages.SetType(int type) { if (Native is { } n) NativeType(n, type); else Host.Invoke("setType", (uint)type); }

    void ICartoonPages.SetLeftPage(StoryBookTable.Page page) { if (Native is { } n) n.SetLeft(page); else Host.Invoke("setLeftPage", PageObject(page)); }

    void ICartoonPages.SetRightPage(StoryBookTable.Page page) { if (Native is { } n) n.SetRight(page); else Host.Invoke("setRightPage", PageObject(page)); }

    /// <summary>FUN_1418e0070: the page as { img, str, valign }.</summary>
    object PageObject(StoryBookTable.Page p) => Host.Obj(("img", p.Image), ("str", p.Text), ("valign", p.VAlign));

    void ICartoonPages.SetPrev(bool enabled) { if (Native is { } n) n.SetPrev(enabled); else SetButton("m_prev", enabled); }

    void ICartoonPages.SetNext(bool enabled) { if (Native is { } n) n.SetNext(enabled); else SetButton("m_next", enabled); }

    /// <summary>FUN_1418e0230's button: enabled, alpha 100 on and 30 off (ASDisplayObject::SetAlpha in percent, the AS alpha
    /// 0 to 1). Before the movie is loaded there is no button to set (a packet during the load: OnLoadComplete draws).</summary>
    void SetButton(string name, bool enabled)
    {
        if (Host?.Entity == null || Host.Child(name) is not { } b) return;
        Host.Set(b, "enabled", enabled);
        Host.Set(b, "alpha", enabled ? 1.0 : 0.3);
    }
}

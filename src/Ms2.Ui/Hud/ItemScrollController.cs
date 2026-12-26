using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// What the windows of the scrolls that are used on an item of the bag have in common: what is asked for is sent once and holds the window
/// until its own answer, an item that is gone or no longer fits leaves it, and another look of the window goes on where this one stood.
/// </summary>
public abstract class ItemScrollController : ScrollDialogController
{
    /// <summary>What another look of the window goes on with. Nothing is sent again.</summary>
    /// <param name="Asked">The item the scroll is used on, sent and not answered; 0 for none.</param>
    /// <param name="Done">The box that says it is done, while it is on the screen.</param>
    /// <param name="More">What only this kind of window has.</param>
    /// <param name="Shown">What the window says while the scroll is being used: the server may have taken it already.</param>
    public sealed record Held(long Scroll, long Item = 0, long Asked = 0, MessageBoxData Done = null, object More = null, ScrollBoard Shown = null);

    public Held Unanswered => new(Used, Inside?.Uid ?? 0, asked, done, More, InFlight || Finished ? last : null);
    public Held TakeOver { get; init; }

    long asked;
    MessageBoxData done;
    /// <summary>What was shown while the scroll was there: the server takes it before the answer comes.</summary>
    protected ScrollBoard last;
    /// <summary>The window is on its way out.</summary>
    protected bool closing;
    /// <summary>What was asked for has no answer yet. No time gives the button back: the answer does, or the window's end.</summary>
    public bool InFlight => asked != 0;
    protected long AskedFor => asked;
    /// <summary>It is done and the box says so: the window closes with the box.</summary>
    public bool Finished => done != null;
    /// <summary>Nothing goes in or out, and nothing is asked for.</summary>
    protected bool Holding => InFlight || Finished || closing || IsClosed;

    /// <summary>The scroll.</summary>
    protected abstract long Used { get; }
    /// <summary>The item in the window, null for none.</summary>
    protected abstract Item Inside { get; }
    protected virtual object More => null;
    /// <summary>The bag's item of a number, null when it has none.</summary>
    protected abstract Item InBag(long uid);
    /// <summary>The item in the window and all it says of it, without a question or a word.</summary>
    protected abstract void PutIn(Item item);
    /// <summary>The window without an item.</summary>
    protected abstract void Empty();
    /// <summary>The player gives the window an item: it says why when it refuses.</summary>
    protected abstract void Offer(long uid);

    /// <summary>The bag gives this item to the window instead of using it.</summary>
    public virtual bool Takes(Item item) => item?.Data != null && !closing && !IsClosed && Fits(item);

    /// <summary>The window the bag gives an item to: of the drawn ones that take it, the one in front; null for none. The original's movies
    /// take what is dragged onto them, and a right click beside them wears the item as ever.</summary>
    public static ItemScrollController For(Item item, IEnumerable<ScrollDialogController> open)
    {
        ItemScrollController front = null;
        foreach (var c in open)
            if (c is ItemScrollController { Native: not null } s && s.Takes(item) && (front == null || s.LayerPlace > front.LayerPlace)) front = s;
        return front;
    }

    /// <summary>The bag gives an item: a second click leaves it in.</summary>
    public void Give(long uid) { if (!Has(uid)) Pick(uid); }
    protected virtual bool Has(long uid) => uid == Inside?.Uid;

    /// <summary>What the bag says of a right click on an item for this window, by its key of the common strings; null for nothing.</summary>
    public virtual string GiveHint => null;

    public override void Pick(long uid)
    {
        if (Holding || uid == 0) return;
        if (uid == Inside?.Uid) Empty();
        else Offer(uid);
    }

    public override void TakeOut(string binding) { if (!Holding && ItemAt(binding) is not 0 and var uid && uid == Inside?.Uid) Empty(); }

    /// <summary>After the load: what the look before this one had in it.</summary>
    protected void Resume()
    {
        if (TakeOver is { } held)
        {
            if (held.Item != 0 && InBag(held.Item) is { } item && (held.Asked != 0 || held.Done != null || Fits(item))) PutIn(item);
            (asked, last) = (held.Asked, held.Shown);
            if (held.Done is { } box && BoxShown(box)) (done, box.Callback) = (box, Over);
        }
        Refresh();
    }

    /// <summary>True when nothing is under way: then it is, until <see cref="Answered"/>.</summary>
    protected bool Begins(long uid)
    {
        if (Holding || uid == 0) return false;
        asked = uid;
        if (Native == null) Board();                           // the movie says it itself; the drawn look after it needs it
        Refresh();
        return true;
    }

    /// <summary>The answer is in; false for one this window did not ask for.</summary>
    protected bool Answered(long uid)
    {
        if (!InFlight || uid != asked) return false;
        asked = 0;
        return true;
    }

    /// <summary>The server has refused: its answer names no item, and it is for what is under way.</summary>
    protected void Refused()
    {
        if (!InFlight) return;
        asked = 0;
        BagChanged();
        Refresh();
    }

    /// <summary>The window is for another scroll from here on: what the one before it asked for and said is over.</summary>
    protected void StartOver()
    {
        asked = 0;
        DropBox();
        if (done is not { } box) return;
        done = null;
        box.Callback = static (_, _) => true;
    }

    /// <summary>The box that ends the window: its button closes it.</summary>
    protected void Finish(MessageBoxData box, Action<MessageBoxData> show)
    {
        done = box;
        box.Callback = Over;
        show(box);
        Refresh();
    }

    bool Over(int button, MessageBoxData box)
    {
        done = null;
        if (button == 0) Close();
        else { BagChanged(); Refresh(); }
        return true;
    }

    /// <summary>The bag has changed: without its scroll the window goes, and an item that is gone or can no longer be used leaves it, with
    /// the question about it. While an answer is under way nothing moves.</summary>
    public virtual void BagChanged()
    {
        if (Holding) return;
        if (InBag(Used) == null) { Close(); return; }
        if (AskedAbout != 0 && (InBag(AskedAbout) is not { } about || !Fits(about))) DropBox();
        if (Inside is not { } held) { Refresh(); return; }
        if (InBag(held.Uid) is not { } item || !Fits(item)) { DropBox(); Empty(); }
        else if (item != held) PutIn(item);
        else Refresh();
    }

    protected string Colored(string name, int rank) => $"<FONT color='#{Model.Tables.Items.TextColor(rank):x}'>{name}</FONT>";
}

using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>What the story book viewer (UICartoonDialog) shows: one page or two of a book on the paper its kind has. A press on a turn is told to
/// the controller, which draws the new pages; the two forms of the window share this.</summary>
public sealed class CartoonView : WindowView
{
    public const string Prev = "onPrev", Next = "onNext";

    public Action Moved = static () => { };

    /// <summary><see cref="StoryBookTable.Book"/> and the others.</summary>
    public int Type { get; private set; } = StoryBookTable.Book;
    /// <summary>Whether this kind of book shows a single page.</summary>
    public bool Single => Type is StoryBookTable.Sketchbook or StoryBookTable.AdPaper;
    /// <summary>The pages; the right one is null in a book of single pages and after an odd last page.</summary>
    public StoryBookTable.Page Left { get; private set; }
    public StoryBookTable.Page Right { get; private set; }
    public bool PrevOn { get; private set; }
    public bool NextOn { get; private set; }
    /// <summary>Whether Page Up and Page Down are held: their buttons stay pressed as long.</summary>
    public bool PrevHeld { get; private set; }
    public bool NextHeld { get; private set; }

    public void Clear() { (Left, Right) = (null, null); Moved(); }
    public void SetType(int type) { Type = type is >= StoryBookTable.Book and <= StoryBookTable.AdPaper ? type : StoryBookTable.Book; Moved(); }
    public void SetLeft(StoryBookTable.Page page) { Left = page; Moved(); }
    public void SetRight(StoryBookTable.Page page) { Right = page; Moved(); }
    public void SetPrev(bool on) { (bool was, PrevOn) = (PrevOn, on); KeyTurned?.Invoke(CartoonSpot.Prev, was && on); Moved(); }
    public void SetNext(bool on) { (bool was, NextOn) = (NextOn, on); KeyTurned?.Invoke(CartoonSpot.Next, was && on); Moved(); }
    /// <summary>A turn sets both keys anew; whether this one was on and stays on.</summary>
    public Action<CartoonSpot, bool> KeyTurned;

    public void Hold(bool prev, bool down)
    {
        if (prev) PrevHeld = down; else NextHeld = down;
        Moved();
    }

    /// <summary>One page back or on, nothing at the first and the last.</summary>
    public bool Turn(bool prev)
    {
        if (!(prev ? PrevOn : NextOn)) return false;
        Tell(prev ? Prev : Next);
        return true;
    }
}

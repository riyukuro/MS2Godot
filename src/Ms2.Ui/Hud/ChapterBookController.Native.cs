namespace Ms2.Ui.Hud;

public partial class ChapterBookController
{
    /// <summary>The page drawn without its movie; null while the movie shows it.</summary>
    public NativeChapterBook Native { get; private set; }

    /// <summary>The time in milliseconds the native page runs by.</summary>
    public Func<long> Ticks = () => Environment.TickCount64;

    /// <summary>Not in the client, whose page knows no key: Esc, or a pad's button for it, presses the button of a book.</summary>
    public override bool EscapeKey() => Native?.PressKey() == true;

    public override void OnStreamerModeChanged()
    {
        if (Epilogue != 0) Native?.Tell(StoryOf(Epilogue));
    }

    void ShowNative()
    {
        Native = new NativeChapterBook(Host, PartHost.Entity, () => (uint)Ticks()) { Over = () => OnCallback("onHide", []) };
        var tables = Model.Tables;
        if (Prologue != 0)
        {
            if (tables.ChapterBooks.Get(Prologue) != null)
                Native.Show(new(tables.ChapterBookName(Prologue), (int)Math.Round(PrologueMilliseconds / NoticeClock.FrameMs)));
        }
        else if (Epilogue != 0 && tables.ChapterBooks.Get(Epilogue) is { } book)
        {
            var rewards = new List<NativeChapterBook.Reward>();
            foreach (var r in book.Rewards)
            {
                if (LineOf(r) is not { } line) continue;
                rewards.Add(new(line.Icon, line.Name, line.Count is { } n ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : ""));
            }
            Native.Show(new(tables.ChapterBookName(Epilogue), 0, StoryOf(Epilogue), $"img://icon:./Data/Resource/Image/Quest/Chapter/{book.Id}.png", rewards));
        }
    }
}

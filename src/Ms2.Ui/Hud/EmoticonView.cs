namespace Ms2.Ui.Hud;

/// <summary>A tab of the chat's emoticons: the favorites, or a category of a pack the player has.</summary>
public readonly record struct EmoticonTab(int Id, string Icon, bool IsNew);

/// <summary>An emoticon for the chat. Without <see cref="Enabled"/> its pack has run out.</summary>
public readonly record struct Emoticon(uint Id, string Icon, bool Enabled, bool IsNew);

/// <summary>The emoticons for the chat as their window holds them: the tabs, the emoticons of the open one, and what a press reports.
/// Which there are and what they do is the controller's.</summary>
public sealed class EmoticonView : WindowView
{
    /// <summary>The tabs changed, or else only the emoticons and which tab is open.</summary>
    public Action<bool> Moved = static _ => { };
    /// <summary>When the pack of an emoticon runs out; null for one that stays.</summary>
    public Func<uint, IDictionary<string, object>> Tip = static _ => null;

    public IReadOnlyList<EmoticonTab> Tabs { get; private set; } = [];
    public IReadOnlyList<Emoticon> Emoticons { get; private set; } = [];
    public int Tab { get; private set; }
    public int TabIndex { get { for (int i = 0; i < Tabs.Count; i++) if (Tabs[i].Id == Tab) return i; return -1; } }

    public void SetTabs(IReadOnlyList<EmoticonTab> tabs) { Tabs = tabs; Moved(true); }
    public void SetEmoticons(int tab, IReadOnlyList<Emoticon> emoticons) { (Tab, Emoticons) = (tab, emoticons); Moved(false); }

    public void PickTab(int id) => Tell("onSelectTab", id);
    /// <summary>Hands an emoticon to the chat; one that has run out stays where it is.</summary>
    public void Pick(in Emoticon e) { if (e.Enabled) Tell("onSelectEmoticon", e.Id); }
}

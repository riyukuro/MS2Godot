using Ms2.Formats.World;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>What the pages that use up pets and items share: one request out at a time, and a second look at what would be gone.</summary>
public partial class PetSystemDialogController
{
    /// <summary>The one request of the window that waits for its answer.</summary>
    internal readonly OnceEach asked = new();
    const int Request = 1;

    internal bool Asked => asked.Any;
    /// <summary>Whether a request may go out; it waits for its answer from now on. The movie sends as the original did.</summary>
    internal bool BeginAsk(int id = Request)
    {
        if (Native == null) return true;
        asked.Expire();
        return asked.Begin(id);
    }
    internal void EndAsk(int id = Request) => asked.End(id);

    /// <summary>The server refused something about a pet: the fusion or the evolution that is out will get no other answer.</summary>
    public void Refused()
    {
        if (asked.Out(Request)) { EndAsk(); FillNative(); }
    }

    /// <summary>Each frame: a request without an answer is given up, and the button works again.</summary>
    public void Update()
    {
        if (!asked.Any) return;
        asked.Expire();
        if (asked.Any) return;
        page?.AskExpired();
        FillNative();
    }

    MessageBoxData look;

    /// <summary>Shows what <paramref name="pet"/> would use up; <paramref name="yes"/> runs when that is confirmed, as long as nothing
    /// changed in the window meanwhile (<see cref="DropAsk"/>).</summary>
    internal void AskUse(IEnumerable<(long Uid, int Count)> used, long pet, Action yes)
    {
        var shown = used.ToList();
        if (!StillThere(shown)) { page?.Notify(BagChanged); return; }
        AskFirst(OwnWords.Of("Use {0} now?", UsedNames(shown)), pet, () => { if (StillThere(shown)) yes(); else page?.Notify(BagChanged); });
    }
    /// <summary>The event with which a page lists again what there is: a stack that got smaller tells it by no event of its own.</summary>
    const int BagChanged = 1;

    /// <summary>Whether all of it is still in the bag; a stack can get smaller while the question is open.</summary>
    bool StillThere(List<(long Uid, int Count)> used) => used.GroupBy(u => u.Uid).All(g => FindItem(g.Key) is { } item && item.Count >= g.Sum(u => u.Count));

    /// <summary>The same with a text of the page.</summary>
    internal void AskFirst(string text, long pet, Action yes)
    {
        DropAsk();
        var box = MessageBoxQueue.Create(1, text, null, "");
        box.ItemUid = pet;
        box.Callback = (button, _) =>
        {
            if (look != box) return true;
            look = null;
            if (button == 0 && !IsClosed && !closing) { yes(); FillNative(); }
            return true;
        };
        look = box;
        ShowBox(box);
    }

    /// <summary>What the box shows is not so any more: it goes, and an answer to it does nothing.</summary>
    internal void DropAsk()
    {
        if (look == null) return;
        var box = look;
        look = null;
        MessageBoxQueue.Withdraw(box);
    }

    string Localize(string key) => Host.Player.Translate?.Invoke(key) ?? key;

    /// <summary>The names in the colours of their rarity, equal ones counted together; a pet that has been raised says its level.</summary>
    string UsedNames(IEnumerable<(long Uid, int Count)> used)
    {
        var tip = new ItemTooltip(Model, 0);
        var names = new List<(string Name, int Count)>();
        foreach (var (uid, count) in used)
        {
            if (FindItem(uid) is not { } item) continue;
            string name = $"<FONT color='#{Model.Tables.Items.TextColor(item.Rarity):x}'>{tip.Name(item)}</FONT>";
            if (item.PetLevel is > 1 and var level) name += " " + ClientFormat.Format(Localize("$s_common_level"), (uint)level);
            int at = names.FindIndex(n => n.Name == name);
            if (at < 0) names.Add((name, count)); else names[at] = (name, names[at].Count + count);
        }
        return string.Join(", ", names.Select(n => n.Count > 1 ? n.Name + " ×" + n.Count : n.Name));
    }
}

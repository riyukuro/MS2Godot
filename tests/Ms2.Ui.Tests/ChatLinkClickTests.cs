using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A left click on a link in the chat output goes through the movie's TextEvent.LINK
/// (TooltipManager.showTooltipTextLinkEvent), the one path every text link takes (needs MS2_DATA).</summary>
[NonParallelizable]   // sets UiHost.Tooltips, which every UiHost movie reads
[DataFixture]
public class ChatLinkClickTests
{
    sealed class CountingTooltips : ITooltipMovie
    {
        public readonly List<string> Calls = new();
        public void Call(string method, object[] args) => Calls.Add(method);
    }

    [TearDown]
    public void Drop() => UiHost.Tooltips = null;

    static AsTextField FindText(AsDisplayObject o, string text)
    {
        if (o is AsTextField t && t.Text.Contains(text, StringComparison.Ordinal)) return t;
        if (o is AsContainer c) foreach (var k in c.Children) if (FindText(k, text) is { } r) return r;
        return null;
    }

    /// <summary>One click on an item link in a chat line shows one tooltip: the link event is the only click path, so the
    /// tooltip is not made once from a text click path and again from the link event.</summary>
    [Test]
    [GameData]
    public void OneClickOnAChatItemLinkShowsOneTooltip()
    {
        var (c, h, _, _, _) = HudTests.ChatWindow();
        var tips = new CountingTooltips();
        UiHost.Tooltips = tips;
        c.Browser.OnItemLinks(new ChatItemLinks(new[] { new EquipItem { Id = 15000001, Uid = 101, Rarity = 3, Amount = 1 } }));
        var output = (AsObject)h.Child("m_textOutput");
        h.Invoke(output, "appendHtml", "look <a href='event:itemTooltip,101,3,101,15000001,3'>[Thing]</a> now");
        for (int i = 0; i < 5; i++) h.Player.Tick();
        var field = FindText(h.Player.Root, "[Thing]");
        Assert.That(field, Is.Not.Null, "the chat line is drawn");
        int at = field.Text.IndexOf("[Thing]", StringComparison.Ordinal);
        var box = field.getCharBoundaries(at + 2);
        var (gx, gy) = field.LocalToGlobal(box.x + box.width / 2, box.y + box.height / 2);
        h.Player.Click(gx, gy);
        for (int i = 0; i < 3; i++) h.Player.Tick();
        Assert.That(tips.Calls.Count(m => m == "createTooltip"), Is.EqualTo(1), "one tooltip per click");
        Assert.That(h.RT.Errors, Is.Empty);
    }
}

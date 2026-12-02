using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UIGuildDialog::OnAcceptGuildMemeberPopupMenu (uiguilddialog.cpp:1379): the join request list's right click opens the
/// 0x4e39 menu by name through FUN_141a7f090 (flags 0x3f3fe, type 0, no info string); the menu itself is in
/// HudTests.GuildRequest.</summary>
public class GuildRequestPopupTests
{
    [Test]
    public void TheCallbackPassesThePositionTheParsedIdAndTheName()
    {
        var c = new GuildDialogController(GuildDialogTests.InGuild());
        var got = new List<(float, float, long, string)>();
        c.RequestPopupRequested += (x, y, id, name) => got.Add((x, y, id, name));
        Assert.That(c.OnCallback("OnAcceptGuildMemeberPopupMenu", new object[] { 10.0, 20.0, "77", "Asker" }), Is.True);
        Assert.That(c.OnCallback("onAcceptGuildMemeberPopupMenu", Array.Empty<object>()), Is.True, "no arguments: nothing, return 1");
        Assert.That(got, Is.EqualTo(new[] { (10f, 20f, 77L, "Asker") }));
    }
}

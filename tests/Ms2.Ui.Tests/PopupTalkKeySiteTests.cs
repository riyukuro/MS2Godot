using System;
using System.IO;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The small npc talk reads the talk key by itself while it is open (UIPopupNpcTalkDialog::vfunc_13,
/// uipopupnpctalkdialog.cpp:202). The field gives it every press, not only the one its own action takes: with no npc in reach there is
/// no such action.</summary>
[TestFixture]
public class PopupTalkKeySiteTests
{
    static string World(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "game", "scripts", "world"))) dir = dir.Parent;
        Assert.That(dir, Is.Not.Null, "no game folder above the tests");
        return File.ReadAllText(Path.Combine(dir!.FullName, "game", "scripts", "world", file));
    }

    [Test]
    public void EveryPressOfTheTalkKeyReachesTheSmallTalk()
    {
        string field = World("FieldContents.cs");
        int gate = field.IndexOf("actionKeyGate.Step(", StringComparison.Ordinal);
        int key = field.IndexOf("if (pressed) talk?.PopupTalkKey();", StringComparison.Ordinal);
        int actions = gate < 0 ? -1 : field.IndexOf("if (!offline)", gate, StringComparison.Ordinal);
        Assert.That(gate, Is.GreaterThan(0));
        Assert.That(key, Is.GreaterThan(gate).And.LessThan(actions), "the press goes to the talk before the field looks for an action");
    }

    [Test]
    public void TheFieldsOwnActionDoesNotPressItASecondTime()
    {
        string talk = World("NpcTalk.cs");
        Assert.That(talk, Does.Not.Contain("PopupKey(PopupNpcTalkController.PopupKey.Talk)"));
    }
}

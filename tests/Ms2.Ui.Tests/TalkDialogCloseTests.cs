using System.Linq;
using System.Reflection;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The dialogs a talk's end closes: ResetTalk (@0x141b20210, uitalkcinematic.cpp:1507) runs CUIService::FUN_141adc2c0
/// (uiservice.cpp:1545-1563), CloseDialog on sixteen UI ids in this order. <see cref="DialogGates.TalkDialogs"/> holds the
/// controllers of those ids; each one's UiId is the client's, in the client's order, with none missing or extra.
/// </summary>
public class TalkDialogCloseTests
{
    static readonly int[] ClientIds =
        { 0x4e7c, 0x4e97, 0x4e98, 0x4e6d, 0x4e6e, 0x4e92, 0x4e9d, 0x4ec0, 0x4eeb, 0x4e68, 0x4f5b, 0x4f6d, 0x4f8d, 0x4f94, 0x4f8e, 0x4f97 };

    [Test]
    public void TheTalkEndClosesTheClientsSixteenDialogsInOrder()
    {
        var ids = DialogGates.TalkDialogs.Select(t =>
        {
            var f = t.GetField("UiId", BindingFlags.Public | BindingFlags.Static);
            Assert.That(f, Is.Not.Null, $"{t.Name} has no UiId");
            return (int)f.GetRawConstantValue();
        }).ToArray();
        Assert.That(ids, Is.EqualTo(ClientIds));
        Assert.That(DialogGates.TalkDialogs.Distinct().Count(), Is.EqualTo(ClientIds.Length));
    }
}

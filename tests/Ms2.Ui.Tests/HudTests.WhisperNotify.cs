using Ms2.Avm2;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The whisper notice dialog (uiwhispernotifydialog, UI id 0x4e5e) over the real movies: the rows its calls add to the
/// movie's list, the whisper cooldown, the gift row and the boss notice row. No language's strings are compared.</summary>
public partial class HudTests
{
    /// <summary>The dialog class's private fields, read in their own namespace.</summary>
    static object WhisperField(UiHost h, string local)
    {
        var e = (AsObject)h.Entity;
        for (var k = e.Class; k != null; k = k.Super)
            foreach (var b in k.InstanceTraits.All)
                if (b.Local == local && b.Kind == BindingKind.Slot) return h.RT.GetProperty(e, new Name(local, new[] { b.Ns }));
        return null;
    }

    static List<object> WhisperRows(UiHost h) => ((AsArray)WhisperField(h, "m_whispers")).Items.ToList();

    [Test]
    [GameData]
    public void TheWhisperNoticeTakesTheConstantsAndKeepsASendersCooldown()
    {
        var m = Model();
        m.HasLocalPlayer = true;
        long now = 1000;
        var c = new WhisperNotifyController { Ticks = () => now, ProfileImage = (id, pic) => "img" + id + pic };
        var h = Load(c, m);
        // OnLoadInit: init(WisperMaxCount, WisperDurationTime)
        Assert.That((c.LastCall, Rt.ToNumber(WhisperField(h, "m_whisperMaxCnt")), Rt.ToNumber(WhisperField(h, "m_whisperDuration"))),
            Is.EqualTo(("init", (double)m.Tables.WisperMaxCount, (double)m.Tables.WisperDurationTime)));
        Assert.That(c.AlwaysOn, Is.True);

        c.AddWhisper(7, "hi", "pic");
        Assert.That(c.LastArgs, Is.EqualTo(new object[] { "7", "img7pic", "hi" }));
        Assert.That(WhisperRows(h).Select(r => h.Get(r, "key")), Is.EqualTo(new object[] { "7" }));
        c.AddWhisper(7, "again", "pic");
        Assert.That(WhisperRows(h), Has.Count.EqualTo(1), "the same sender within WisperIgnoreTime: nothing");
        c.AddWhisper(8, "other", "");
        Assert.That(WhisperRows(h), Has.Count.EqualTo(2), "another sender shows");
        now += m.Tables.WisperIgnoreTime + 1;
        c.AddWhisper(7, "later", "pic");
        Assert.That(c.LastArgs[2], Is.EqualTo("later"), "past the cooldown the sender shows again");

        c.OnProfileImage(7, "a/b/c/d/e");
        Assert.That((c.LastCall, c.LastArgs[0]), Is.EqualTo(("updateProfileImage", "7")));
    }

    [Test]
    [GameData]
    public void TheWhisperNoticeShowsAGiftAndTheBossNotice()
    {
        var m = Model();
        m.HasLocalPlayer = true;
        var c = new WhisperNotifyController();
        var h = Load(c, m);
        var data = m.Tables.Items.Get(20300327);
        Assume.That(data, Is.Not.Null, "20300327 is an item in this data");
        int before = WhisperRows(h).Count;
        c.OnGift("sender", 20300327, 1, 3);
        Assert.That(c.LastCall, Is.EqualTo("addGiftItem"));
        var slot = (AsObject)c.LastArgs[0];
        Assert.That((h.Get(slot, "iconPath"), h.Get(slot, "itemGrade")), Is.EqualTo((data.IconPath, 1)));
        Assert.That(h.Get(slot, "itemCount"), data.SlotMax > 1 ? Is.EqualTo(Math.Min(3, (int)data.SlotMax).ToString()) : Is.Null.Or.EqualTo(Undefined.Value));
        Assert.That((string)c.LastArgs[1], Does.Contain("sender"));
        Assert.That(WhisperRows(h), Has.Count.EqualTo(before + 1));
        Assume.That(m.Tables.Items.Get(1999999999), Is.Null);
        c.OnGift("sender", 1999999999, 1, 1);
        Assert.That(WhisperRows(h), Has.Count.EqualTo(before + 1), "an unknown item: nothing");

        var w = new SystemWhisperNotice
        {
            Loaded = () => c.Loaded, NpcDisplayName = id => "n", Portrait = id => "portrait", Common = _ => "{0}",
            AddSystemWhisper = c.AddSystemWhisper,
        };
        w.Add(11000001, 0, 0, 0);
        Assert.That((c.LastCall, c.LastArgs[0], c.LastArgs[1]), Is.EqualTo(("addSystemWhisper", "11000001", "portrait")));
        Assert.That(h.Get(WhisperRows(h)[^1], "key"), Is.EqualTo("11000001"));
    }

    [Test]
    public void TheWhisperNoticeIsQuietBeforeItsMovieLoads()
    {
        var c = new WhisperNotifyController();
        c.AddWhisper(7, "hi", "");
        c.AddGiftItem(null, "x");
        Assert.That((c.Loaded, c.LastCall), Is.EqualTo((false, (string)null)));
    }
}

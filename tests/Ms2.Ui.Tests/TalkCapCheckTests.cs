using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// UITalkManager::FUN_141b218b0 (uitalkcinematic.cpp:1879-1910): the cap check of the mirror npc (kind 0x23).
/// </summary>
[DataFixture]
public class TalkCapCheckTests
{
    static ItemModelTable.Model Head(string customize) => ItemModelTable.HeadOf(XElement.Parse(customize), new[] { 6 });

    [Test]
    public void TheCapFlagIsScaleRotationOrTranslation()
    {
        // KMS: attributes of <customize> (ItemModelHead::Load, itemdatastruct.cpp:945-947); capAttach is not one of the three
        Assert.That(Head("<customize scale=\"1\" />").CapEditable, Is.True);
        Assert.That(Head("<customize rotation=\"1\" />").CapEditable, Is.True);
        Assert.That(Head("<customize translation=\"1\" />").CapEditable, Is.True);
        Assert.That(Head("<customize capAttach=\"1\" color=\"1\" />").CapEditable, Is.False);
        Assert.That(ItemModelTable.HeadOf(null, Array.Empty<int>()).CapEditable, Is.False);
        // GMS2: the cap's part element of <customize>
        Assert.That(Head("<customize><CP scale=\"1\" /></customize>").CapEditable, Is.True);
        Assert.That(Head("<customize><CP xrotation=\"0\" yrotation=\"1\" zrotation=\"0\" /></customize>").CapEditable, Is.True);
        Assert.That(Head("<customize><CP xrotation=\"0\" yrotation=\"0\" zrotation=\"0\" attach=\"1\" /></customize>").CapEditable, Is.False);
        Assert.That(Head("<customize><FD scale=\"1\" /></customize>").CapEditable, Is.False, "another part's flag is not the cap's");
    }

    [Test]
    public void OnlyTheMirrorNpcChecksTheCap()
    {
        Assert.That(TalkCapCheck.Notice(0x22, null, null, false), Is.Zero);
        Assert.That(TalkCapCheck.Notice(0x24, null, null, true), Is.Zero);
        Assert.That(TalkCapCheck.Notice(TalkCapCheck.MirrorKind, null, null, false), Is.EqualTo(0x84), "no cap worn");
        Assert.That(TalkCapCheck.Notice(TalkCapCheck.MirrorKind, null, null, true), Is.EqualTo(0x84), "the gem only changes the notice of a worn cap");
    }

    [Test]
    public void TheNoticeIdsAreTheMirrorStrings()
    {
        Assert.That(CommonStringIds.Key(TalkCapCheck.NotEditable), Is.EqualTo("s_mirror_err_not_editable_cp"));
        Assert.That(CommonStringIds.Key(TalkCapCheck.HiddenByGem), Is.EqualTo("s_mirror_err_not_editable_cp_by_transp_badge"));
        Assert.That(CommonStringIds.Key(TalkCapCheck.NoCap), Is.EqualTo("s_mirror_err_not_equip_cp"));
    }

    [Test] [GameData("kms")] public void EveryMirrorNoticeHasATextOnKmsData() => NoticeTexts();
    [Test] [GameData("gms2")] public void EveryMirrorNoticeHasATextOnGms2Data() => NoticeTexts();

    static void NoticeTexts()
    {
        var t = new GameTables(TestData.Packs(DataSets.Dir()), "en");
        foreach (int id in new[] { TalkCapCheck.NotEditable, TalkCapCheck.HiddenByGem, TalkCapCheck.NoCap })
            Assert.That(t.Common(CommonStringIds.Key(id)), Is.Not.Null.And.Not.Empty, $"notice 0x{id:x}");
    }

    /// <summary>The flag as the raw data spells it. KMS: the client's reader, the first &lt;customize&gt;'s scale, rotation and
    /// translation attributes (ItemModelHead::Load, itemdatastruct.cpp:933-947), so a model that only has the GMS2 form fails the
    /// sweep there; GMS2: those or its &lt;CP&gt; child.</summary>
    static bool RawFlag(XElement model, bool gms2)
    {
        bool On(XElement e, string a) => ((string)e.Attribute(a))?.ToLowerInvariant() is "1" or "true";
        if (model.Element("customize") is not { } c) return false;
        if (On(c, "scale") || On(c, "rotation") || On(c, "translation")) return true;
        return gms2 && c.Element("CP") is { } cp && (On(cp, "scale") || On(cp, "xrotation") || On(cp, "yrotation") || On(cp, "zrotation"));
    }

    /// <summary>Whole list: every item with a cap model (slot CP) on the data set, worn in slot 6 with no gem: the talk goes on exactly
    /// for the models the raw data flags (and for no other), else the notice is 0x82, or 0x83 under a transparency gem's slot 0 flag.</summary>
    [Test] [GameData("kms")] public void EveryCapItemGetsTheClientsAnswerOnKmsData() => Sweep();
    [Test] [GameData("gms2")] public void EveryCapItemGetsTheClientsAnswerOnGms2Data() => Sweep();

    static void Sweep()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var t = new GameTables(packs, "en");
        var flagged = new HashSet<int>(); var capModels = new HashSet<int>();
        for (int prefix = 0; prefix < 1000; prefix++)
        {
            string path = $"itemmodel/{prefix}.xml";
            var doc = packs.Exists("Xml", path) ? GameStrings.Parse(packs.Read("Xml", path)) : PerFileTable.ItemModels(packs, prefix);
            if (doc == null) continue;
            foreach (var e in doc.Root.Elements("ItemModel"))
            {
                if (!e.Elements("slots").Elements("slot").Any(s => (string)s.Attribute("name") == "CP")) continue;
                int id = ItemData.Atoi((string)e.Attribute("id") ?? "0");
                capModels.Add(id);
                if (RawFlag(e, DataSets.Name == "gms2")) flagged.Add(id);
            }
        }
        int items = 0, passing = 0, refused = 0;
        foreach (int id in CapItemIds(packs))
        {
            var d = t.Items.Get(id);
            if (d == null || !capModels.Contains(d.ItemPreset)) continue;
            items++;
            var cap = Item.Create(d, 1);
            int plain = TalkCapCheck.Notice(TalkCapCheck.MirrorKind, cap, t.ItemModels, false);
            int hidden = TalkCapCheck.Notice(TalkCapCheck.MirrorKind, cap, t.ItemModels, true);
            if (flagged.Contains(d.ItemPreset)) { passing++; Assert.That((plain, hidden), Is.EqualTo((0, 0)), $"item {id} preset {d.ItemPreset}"); }
            else { refused++; Assert.That((plain, hidden), Is.EqualTo((0x82, 0x83)), $"item {id} preset {d.ItemPreset}"); }
        }
        TestContext.Out.WriteLine($"{capModels.Count} cap models, {flagged.Count} flagged; {items} cap items: {passing} pass, {refused} refused");
        Assert.That(flagged.Count, Is.GreaterThan(0));
        Assert.That(passing, Is.GreaterThan(0), "a flagged item is worn somewhere in the data");
        Assert.That(refused, Is.GreaterThan(0));
    }

    /// <summary>Every item id of the data set: the itemdata/ rows (KMS), or the per-item files (GMS2).</summary>
    static IEnumerable<int> CapItemIds(PackSet packs)
    {
        var perItem = ItemDataTable.PerItemIndex(packs.List("Xml"));
        if (perItem.Count > 0) { foreach (var id in perItem.Keys) yield return id; yield break; }
        for (int file = 0; file < 1000; file++)
        {
            string entry = $"itemdata/{file:000}.xml";
            if (!packs.Exists("Xml", entry)) continue;
            foreach (var e in GameStrings.Parse(packs.Read("Xml", entry)).Root.Elements("item"))
                if (int.TryParse((string)e.Attribute("id"), out int id)) yield return id;
        }
    }
}

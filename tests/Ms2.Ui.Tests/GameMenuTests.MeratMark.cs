using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

public partial class GameMenuTests
{
    /// <summary>FUN_14193daf0 (@0x14193daf0, uigamemenudialog.cpp:2314), called by UIMeratMarketDialog::ShowHelper: the button of
    /// menu 0xf's top entry gets the layerName (a setter: read back as m_layerName) of menu 0xf's own name, with "_event" while the mark is on.</summary>
    [Test]
    [GameData]
    public void TheMeratMarketMarkSetsTheMenuLayerName()
    {
        var (h, c) = Load();
        var def = c.Table.Find(0xf);
        Assert.That(def, Is.Not.Null, "menu 0xf");
        var top = c.Table.Find(c.Table.FindTopId(0xf));
        var menus = h.Child("m_menus") as AsObject;
        Assert.That(menus, Is.Not.Null);
        var entry = h.Invoke(menus, "getChildByName", top.Name);
        Assert.That(Rt.IsNullish(entry), Is.False, "the top entry " + top.Name);
        var button = h.Invoke(entry, "getChildByName", "m_button");
        c.SetEventMark(true);
        Assert.That(Rt.ToString(h.Get(button, "m_layerName")), Is.EqualTo(def.Name + "_event"));
        c.SetEventMark(false);
        Assert.That(Rt.ToString(h.Get(button, "m_layerName")), Is.EqualTo(def.Name));
    }
}

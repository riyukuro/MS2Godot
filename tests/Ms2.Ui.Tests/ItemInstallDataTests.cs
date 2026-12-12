using System.Xml.Linq;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>ItemInstallData::Load (itemdatastruct.cpp:1290-1317): attachable as an int, staticAngle as a float.</summary>
public class ItemInstallDataTests
{
    [Test]
    public void AttachableAndStaticAngleAreRead()
    {
        var d = ItemData.Load(50400001, XElement.Parse("<e><install attachable=\"1\" staticAngle=\"-90.5\"/></e>"));
        Assert.That(d.InstallAttachable, Is.EqualTo(1));
        Assert.That(d.InstallStaticAngle, Is.EqualTo(-90.5f));
    }

    [Test]
    public void MissingOrUnreadableAttributesStayZero()
    {
        var d = ItemData.Load(50400001, XElement.Parse("<e><install staticAngle=\"x\"/></e>"));
        Assert.That(d.InstallAttachable, Is.EqualTo(0));
        Assert.That(d.InstallStaticAngle, Is.EqualTo(0f));
        var none = ItemData.Load(50400001, XElement.Parse("<e/>"));
        Assert.That(none.InstallAttachable, Is.EqualTo(0));
    }

    [Test]
    public void AssetAndPresetAreRead()
    {
        // the lift item 30000856's install (both data sets): asset a NIF path, preset empty
        var d = ItemData.Load(30000856, XElement.Parse("<e><install asset=\"Data/Resource/Model/Npc/11/11003300/11003300_Lance.nif\" preset=\"\"/></e>"));
        Assert.That(d.InstallAsset, Is.EqualTo("Data/Resource/Model/Npc/11/11003300/11003300_Lance.nif"));
        Assert.That(d.InstallPreset, Is.Empty);
        Assert.That(ItemData.Load(1, XElement.Parse("<e/>")).InstallAsset, Is.Null);
    }

    [Test]
    public void ThePhysXFieldsAreRead()
    {
        // itemdatastruct.cpp:1301-1316: generatePhysX, cubeProp, propCollisionGroup ints, mapAttribute text, physXdimension "x,y,z"
        var d = ItemData.Load(50100001, XElement.Parse(
            "<e><install generatePhysX=\"1\" cubeProp=\"1\" propCollisionGroup=\"8\" mapAttribute=\"water\" physXdimension=\"150,75.5,300\"/></e>"));
        Assert.That((d.InstallGeneratePhysX, d.InstallCubeProp, d.InstallPropCollisionGroup), Is.EqualTo((1, 1, 8)));
        Assert.That(d.InstallMapAttribute, Is.EqualTo("water"));
        Assert.That(d.InstallPhysXDimension, Is.EqualTo(new System.Numerics.Vector3(150, 75.5f, 300)));
        var none = ItemData.Load(50100001, XElement.Parse("<e><install physXdimension=\"1,2\"/></e>"));
        Assert.That((none.InstallGeneratePhysX, none.InstallPropCollisionGroup), Is.EqualTo((0, 0)));
        Assert.That(none.InstallPhysXDimension, Is.EqualTo(System.Numerics.Vector3.Zero));
    }

    [Test]
    public void AModelPathSplitsIntoItsPackAndEntry()
    {
        Assert.That(ItemData.ModelPackEntry("Data/Resource/Model/Npc/11/11003300/11003300_Lance.nif"),
            Is.EqualTo(("Resource/Model/Npc", "11/11003300/11003300_Lance.nif")));
        Assert.That(ItemData.ModelPackEntry("data\\resource\\model\\Map\\Common\\Field\\co_fi_cubric_rock_A01.nif"),
            Is.EqualTo(("Resource/Model/Map", "Common/Field/co_fi_cubric_rock_A01.nif")));
        Assert.That(ItemData.ModelPackEntry("Resource/Model/Item/x.nif"), Is.EqualTo(("Resource/Model/Item", "x.nif")));
        Assert.That(ItemData.ModelPackEntry("./Data/Resource/Model/Effect/BG/Test/x.nif"), Is.EqualTo(("Resource/Model/Effect", "BG/Test/x.nif")));
        Assert.That(ItemData.ModelPackEntry("Data/Resource/Image/x.png"), Is.Null);
        Assert.That(ItemData.ModelPackEntry("Data/Resource/Model/Npc"), Is.Null);
        Assert.That(ItemData.ModelPackEntry(""), Is.Null);
    }

    [Test]
    public void ThePlacementRuleFieldsAreReadAsInts()
    {
        // itemdatastruct.cpp:1295-1300
        var d = ItemData.Load(50400001, XElement.Parse("<e><install placeable=\"3\" unchangeable=\"1\" cannotStackAttach=\"1\" stackable=\"6\" wall=\"1\"/></e>"));
        Assert.That((d.InstallPlaceable, d.InstallUnchangeable, d.InstallCannotStackAttach, d.InstallStackable, d.InstallWall),
            Is.EqualTo((3, 1, 1, 6, 1)));
        var none = ItemData.Load(50400001, XElement.Parse("<e><install/></e>"));
        Assert.That((none.InstallPlaceable, none.InstallUnchangeable, none.InstallCannotStackAttach, none.InstallStackable, none.InstallWall),
            Is.EqualTo((0, 0, 0, 0, 0)));
    }
}

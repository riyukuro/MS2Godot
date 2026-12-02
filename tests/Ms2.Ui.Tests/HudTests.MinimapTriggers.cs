using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The minimap's trigger marks (UIMinimapDialog::AddTrigger / SetTriggerVisible).</summary>
public partial class HudTests
{
    static FieldEntity TriggerEntity(string model, int id, string icon, bool visible, Vec3 at)
    {
        var raw = new XEntity { Id = "t" + id, ModelName = "T" + model, Name = "trigger" + id };
        raw.Props["TriggerObjectID"] = id.ToString();
        raw.Props["MinimapIconFrame"] = icon;
        raw.Props["IsVisible"] = visible ? "True" : "False";
        raw.Props["Position"] = $"{at.X}, {at.Y}, {at.Z}";
        var flat = new FlatModel { Name = "T" + model };
        flat.Mixins.Add(model);
        return new FieldEntity { Raw = raw, Flat = flat };
    }

    [Test]
    [GameData]
    public void MinimapTriggerMarksAreShownAndHiddenByTheTriggerEvents()
    {
        // AddTrigger (uiminimapentity.cpp:2818-2843): the entity "triggerobject" on layer "triggerobject", state = the icon property,
        // visible = IsVisible; SetTriggerVisible (:1868-1878) shows or hides the clip of that id (not in a house field)
        var ents = new[]
        {
            TriggerEntity("MS2TriggerActor", 7, "Red_Flag", false, new Vec3(10, 20, 0)),
            TriggerEntity("MS2TriggerMesh", 8, "", true, default),               // no icon: no mark
            TriggerEntity("MS2TriggerBox", 9, "blue_flag", true, default),       // not a mesh or an actor: no mark
            TriggerEntity("MS2TriggerMesh", 10, "blue_flag", true, new Vec3(30, 40, 0)),
        };
        var marks = MinimapIcons.TriggerMarks(ents);
        Assert.That(marks.Select(m => m.Id).ToArray(), Is.EqualTo(new[] { 10, 7 }), "meshes first, then actors");
        Assert.That(marks[1].Entity, Is.EqualTo(new MinimapIcons.Entity("triggerobject", "Red_Flag", "triggerobject", null, false, false)), "the icon is not lower-cased");

        var c = new MinimapController { ImageName = "map/minimap/02000001.dds", LocalPlayer = () => (default, 90f, false), Viewport = NpcView };
        Model();
        foreach (var m in marks) { var at = m.Position; c.Marks.Add(new() { Entity = m.Entity, Position = () => at, IsTrigger = true, TriggerId = m.Id }); }
        var h = Load(c, Model());
        Assert.That(c.OnCallback("onFieldLoadComplete", new object[] { c.FieldClip }), Is.True);
        Assert.That(c.TriggerMarkShown(7), Is.False, "the actor starts hidden (IsVisible false)");
        Assert.That(c.TriggerMarkShown(10), Is.True);
        Assert.That(c.TriggerMarkShown(8), Is.Null, "no icon, no mark");

        c.SetTriggerVisible(7, true, houseField: false);
        Assert.That(c.TriggerMarkShown(7), Is.True, "an actor event shows its mark");
        c.SetTriggerVisible(10, false, houseField: false, entityFollows: false);
        Assert.That(c.TriggerMarkShown(10), Is.False, "a mesh event hides its mark");
        c.SetTriggerVisible(7, false, houseField: true);
        Assert.That(c.TriggerMarkShown(7), Is.True, "a house field does nothing (FUN_1418fd2f0)");
        c.SetTriggerVisible(99, true, houseField: false);       // an id with no mark: nothing
        Assert.That(c.Marks.First(m => m.TriggerId == 7).Entity.Visible, Is.False,
            "an actor event sets the entity's IsVisible (FUN_140b60e10) even in a house field, as the next build reads it");
        Assert.That(c.Marks.First(m => m.TriggerId == 10).Entity.Visible, Is.True, "a mesh event does not set IsVisible");
        Assert.That(h.RT.Errors, Is.Empty);
    }
}

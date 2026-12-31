using Ms2.Formats.Model;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The bird head over the local pc's construction guide (UIBirdHead 0x4e84, <see cref="BirdHeadController"/>). The guide makes
/// it for the local owner only when it is created (CConstructionGuideObject::FUN_1410a1ee0, cubecraft_1.cpp:554-560) and
/// takes it down with itself (the dtor's Hide and FUN_1418ce830, :527-532). Each update (vfunc_53, :899-918) the guide's item
/// rule (<see cref="CubeCraftState.UpdateGuideItem"/>) shows the craft item's names on it (FUN_1410a2a60, :707-712: the item
/// name text, then string table 1's name) or hides it, and the head is ticked and moved 75 above the guide. A new guide
/// (another create) gets a new head; the guide goes with the field (NewPc), and the head with it.
/// </summary>
public partial class HudScene
{
    BirdHeadController birdHead;
    MovieDialog birdHeadMovie;
    CubeCraftState.ConstructionGuide birdHeadGuide;
    System.Func<int, bool> guideItemExists;

    /// <summary>Per frame: the head follows the local guide, made with it and dropped with it.</summary>
    void TickBirdHead()
    {
        var live = Net.LiveSession.Instance;
        var guide = live?.CubeCraft.Guide;
        if (guide != birdHeadGuide)
        {
            DropBirdHead();
            // the first of a session comes when its pictures are read, some frames later
            if (guide != null && hudModel.HasLocalPlayer && (Settings.OriginalInventory || Native.BirdSignArt.Of(assets).Read)) MakeBirdHead(guide);
        }
        var c = birdHead;
        if (c == null || guide == null) return;
        var tables = hudModel.Tables;
        switch (live.CubeCraft.UpdateGuideItem(guideItemExists ??= id => hudModel.Tables.Items.Get(id) != null))
        {
            case CubeCraftState.GuideHeadStep.Show:
                c.SetData(ItemTooltip.ItemNameText(tables, tables.Items.Get(guide.Item.ItemId)), tables.ItemName(guide.Item.ItemId));
                c.Show();
                break;
            case CubeCraftState.GuideHeadStep.Hide:
                c.Hide();
                break;
        }
        c.Tick();
        var at = guide.Position;
        c.SetAt(new Vec3(at.X, at.Y, at.Z + BirdHeadController.GuideHeadZ));
    }

    void MakeBirdHead(CubeCraftState.ConstructionGuide guide)
    {
        birdHeadGuide = guide;
        var c = birdHead = new BirdHeadController { Project = ProjectActionTarget };
        c.SetAt(new Vec3(guide.Position.X, guide.Position.Y, guide.Position.Z));
        uiRoot.AddChild(birdHeadMovie = NewBirdHeadDialog(c));
    }

    /// <summary>The guide's dtor: Hide, then the swf entity removed (FUN_1418ce830).</summary>
    void DropBirdHead()
    {
        birdHeadGuide = null;
        birdHead?.Hide();
        birdHead = null;
        birdSigns?.Stop();
        birdSigns = null;
        if (birdHeadMovie is not { } m) return;
        birdHeadMovie = null;
        m.Host.Unload();
        m.QueueFree();
    }
}

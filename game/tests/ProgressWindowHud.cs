using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Maple2.PacketLib.Tools;
using Ms2.Formats.Options;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>--hand right|left of the check: the page over what a player with a phone has on the screen, the touch buttons with a page of skills
/// and the lean HUD, not over the bar of the desktop.</summary>
public partial class ProgressWindowCheck
{
    static string Hand => Phone ? Arg("--hand") : null;
    public static bool RealHud => Hand != null;

    static void PhoneHud()
    {
        if (!RealHud) return;
        Settings.TouchMode = TouchOptions.Mode.On;
        TouchDisplay.TestDevice = true;
        Settings.TouchHelpRead = true;
        Settings.TouchLeftHanded = Hand == "left";
        Settings.TouchCompactControls = TouchOptions.Mode.Auto;
    }
}

public partial class ProgressDriver
{
    /// <summary>Fills the first page of the skill buttons, as it is in a fight, and takes the picture of the HUD alone.</summary>
    async Task PhoneHud()
    {
        if (!ProgressWindowCheck.RealHud) return;
        var model = Field<UiModel>("hudModel");
        var bar = Field<MainPlayerInfoController>("playerInfo");
        var entries = model.Tables.Skills.Jobs.GetJobData(10).Skills.Select(r => (int)r.SkillId)
            .Where(id => model.Tables.Skills.GetSkillData((uint)id) is { IsPassive: false }).Take(6).Select((id, i) => (i, new QuickSlotEntry(id, 0, 0))).ToList();
        Check(entries.Count == 6, "there are six skills for the buttons");
        var keys = new ServerKeyTable();
        keys.Apply(new ByteReader(ServerKeyTable.Write(0, true, null, 0, null)));
        keys.Apply(new ByteReader(ServerKeyTable.Write(7, false, null, 0, new IReadOnlyList<(int, QuickSlotEntry)>[] { entries })));
        model.ServerKeys = keys;
        var fields = (QuickSlotEntry[])typeof(MainPlayerInfoController).GetField("slotFields", Private)!.GetValue(bar);
        Array.Clear(fields);
        foreach (var (i, e) in entries) fields[i] = e;
        await Seconds(1);
        await ToSignal(Godot.RenderingServer.Singleton, Godot.RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        if (shotDir != null) image.SavePng(System.IO.Path.Combine(shotDir, "hud.png"));
    }

    /// <summary>A page takes every press on the screen, so no button of the HUD under it can be pressed through it. A card leaves the game its part.</summary>
    void TakesTheScreen()
    {
        if (!ProgressWindowCheck.RealHud || Page is not { } page || it.Card != null) return;
        var t = page.Touched;
        Check(t.X <= 0 && t.Y <= 0 && t.X + t.W >= Wanted.X && t.Y + t.H >= Wanted.Y, $"the page takes the whole screen, not {t}");
    }
}

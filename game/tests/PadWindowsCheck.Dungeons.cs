using System;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Tests;

/// <summary>The dungeon windows under the pad: the finder, the room, the week's rewards and a boss's rewards.</summary>
public partial class PadWindowsDriver
{
    async Task Dungeons()
    {
        await Dungeon<FinderWindowHost>("the dungeon finder", "dungeon-finder", () => Call("OpenDungeonControlCenter"));
        await Dungeon<RoomWindowHost>("the dungeon room", "dungeon-room", () => Call("OpenDungeonRoom", new object[] { null }));
        await Dungeon<PopupRewardWindowHost>("the week's dungeon rewards", "dungeon-week", () => Call("ToggleDungeonPopupReward"));
        await Dungeon<BossRewardWindowHost>("a boss's rewards", "dungeon-boss", () =>
        {
            var previews = Field<UiModel>("hudModel").Tables.RewardPreviews;
            Call("OpenBossRewardPreview", previews.BossIds.OrderByDescending(id => previews.GetBoss(id).Count).ThenBy(static id => id).First());
        });
    }

    async Task Dungeon<THost>(string what, string shot, Action open) where THost : class
    {
        open();
        Check(await Until(In<THost>), $"{what}: the window has the focus: {Where}");
        if (Focus.Window is not THost) return;
        await Seconds(1);
        await Shot(shot);
        await Sweep(what);
        for (int i = 0; i < 4 && Focus.Window != null; i++) { await Press(East); await Seconds(0.6); }
        Check(Focus.Window == null, $"{what} closes: {Where}");
    }
}

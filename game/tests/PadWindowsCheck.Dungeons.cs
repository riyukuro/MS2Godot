using System;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The dungeon windows under the pad: the finder, the room, the week's rewards, a boss's rewards, the closing photo and the result.</summary>
public partial class PadWindowsDriver
{
    async Task Dungeons()
    {
        await Dungeon<FinderWindowHost>("the dungeon finder", "dungeon-finder", () => Call("OpenDungeonControlCenter"));
        await Dungeon<RoomWindowHost>("the dungeon room", "dungeon-room", () => Call("OpenDungeonRoom", new object[] { null }));
        await Dungeon<PopupRewardWindowHost>("the week's dungeon rewards", "dungeon-week", () => Call("ToggleDungeonPopupReward"));
        if (FieldRewardsCanvas.In(Field<UiAssets>("assets"))) await Dungeon<FieldRewardsWindowHost>("the field rewards", "field-rewards", () => Call("FieldRewardsShot"));
        await Dungeon<DungeonSearchWindowHost>("the dungeon search", "dungeon-search", () => Call("OpenDungeonSearch"));
        await Dungeon<RoomPickWindowHost>("the finder's bookmarks", "dungeon-bookmarks", () => Call("OpenDungeonSearchSetting", new object[] { Array.Empty<uint>() }));
        await Dungeon<RoomPickWindowHost>("the rooms to search", "dungeon-search-rooms", () =>
        {
            var rooms = Field<UiModel>("hudModel").Tables.DungeonRooms.RoomList.Select(static r => (uint)r.Id).Take(12).ToArray();
            Call("OpenDungeonSearchSelect", 1, rooms, Array.Empty<uint>());
        });
        await Dungeon<BossRewardWindowHost>("a boss's rewards", "dungeon-boss", () =>
        {
            var previews = Field<UiModel>("hudModel").Tables.RewardPreviews;
            Call("OpenBossRewardPreview", previews.BossIds.OrderByDescending(id => previews.GetBoss(id).Count).ThenBy(static id => id).First());
        });
        await Dungeon<ClosingPhotoHost>("the closing photo", "dungeon-photo", () =>
        {
            var photo = (DungeonClosingPhotoWindow)Call("ClosingPhotoWindow");
            photo.NowMs = static () => 1000;        // its time does not run out
            photo.FindPlayer = static id => new ClosingActor(id, "Member " + id, 10, new Ms2Godot.Net.CharacterLook(id, "Member " + id, 0, 10, [], default));
            photo.OpenReward = photo.Refused = static () => { };
            Call("OnDungeonClosingPhoto", (byte)0, Enumerable.Range(1, 4).Select(static i => new ClosingPhotoEntry(i, i, 3, 1000L * i)).ToList());
        });
        await Dungeon<DungeonResultHost>("the dungeon's result", "dungeon-result", () =>
        {
            var tables = Field<UiModel>("hudModel").Tables;
            var room = tables.DungeonRooms.RoomList.First(static r => r.GroupType != 6 && !r.IsLeaveAfterCloseReward);
            Call("OnDungeonReward", DungeonWindowsDriver.Packet("reward", (int)room.Id, tables));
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

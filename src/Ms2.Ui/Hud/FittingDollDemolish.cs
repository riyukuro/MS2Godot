using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// The home demolish prelude (UIHomeMenuDialog::SendRequestCube, uihomemenudialog.cpp:758-772, calls it before RequestCube 0x1f
/// with feature 0xd4 on): the fitting dolls on the own plot hand back the worn items bound to a character off the account.
/// </summary>
public static class FittingDollDemolish
{
    /// <summary>
    /// MyPC::FUN_14152f3c0 (@0x14152f3c0, mypc.cpp:4127-4147): every fitting doll in the world (FUN_141bd1750, class 0x6200046,
    /// in object id order) whose cube (FUN_1410b8c90: the placed cube of its entity) lies on a plot the own account owns
    /// (GetOwnerId(cube group, floor)) goes to FUN_14152f140 with the cube's item uid, the doll's instance id.
    /// MyPC::FUN_14152f140 (@0x14152f140, mypc.cpp:4096-4122) finds the doll again by that id and repeats the owner test; then
    /// each shown item (CEquipment::CollectShownItems, equipment.cpp:850-862: slot order, then layer) that the own player may not
    /// use with reason 4 or 5 (<see cref="ItemBinding.UsableByOwnPlayer"/>) goes out as FittingDoll mode 9, and mode 10 closes
    /// the doll. Returns the number of packets sent.
    /// STILL-OPEN: the doll's slot shown flags (m_bShown); every worn item counts as shown.
    /// </summary>
    public static int Send(IEnumerable<FittingDollEntity> dolls, CubeCellMap cells, long ownAccount, Func<EquipItem, bool> handBack,
        Action<IOutPacket> send)
    {
        if (dolls == null || cells == null) return 0;
        int sent = 0;
        foreach (var doll in dolls.OrderBy(static d => d.ObjectId))
        {
            if (!cells.TryPlacedCubeOf(doll.InstanceId, out var cube)) continue;
            if (cells.OwnerIdOf(cube.Group, cube.Floor) != ownAccount) continue;
            foreach (var (_, item) in doll.Worn.OrderBy(static w => w.Key))
            {
                if (item == null || !handBack(item)) continue;
                send(new FittingDollItemRequest(doll.InstanceId, item.Uid));
                sent++;
            }
            send(new FittingDollPlotRequest(doll.InstanceId));
            sent++;
        }
        return sent;
    }

    /// <summary>The item test of MyPC::FUN_14152f140 (mypc.cpp:4115-4116): FUN_140a66200 refuses it with reason 4 or 5, a
    /// transfer binding or a gem bound to a character the account does not have.</summary>
    public static bool HandBack(EquipItem item, ItemData data, bool hasPlayer, bool dead, long self, bool skinShare,
        Func<long, bool> accountHasCharacter)
        => !ItemBinding.UsableByOwnPlayer(item, data, hasPlayer, dead, self, skinShare, accountHasCharacter, out int reason)
            && reason is 4 or 5;
}

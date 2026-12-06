using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// The maid managers (client/ms2/maidmanager.cpp): CFieldMaidManager (FieldMaid 0x9D) holds the maids standing in the field,
/// CUserMaidManager (UserMaid 0x9E) the player's own; both keyed on the maid's uid (CMaid::m_nId). CNpc::GetMaid
/// (unit_14108e1e0_npcactorandvibrate.cpp:1209) looks the npc's maid uid up in the field one first, then in the user one.
/// The manufacture records of MaidCraftItem (0xA9, CManufactureManager) are kept here by their key as well.
/// </summary>
public sealed class MaidBook
{
    readonly Dictionary<long, MaidRecord> field = new();
    readonly Dictionary<long, MaidRecord> user = new();
    readonly Dictionary<long, ManufactureRecord> crafts = new();

    /// <summary>UserMaid mode 3: the open maid dialog's UpdateStatus (maidmanager.cpp:139-144).</summary>
    public event Action StatusChanged;
    /// <summary>UserMaid mode 4 with the npc object id: the open maid dialog's UpdateProperty (:165-170).</summary>
    public event Action<int> PropertyChanged;

    public int FieldCount => field.Count;
    public int UserCount => user.Count;
    public IReadOnlyCollection<ManufactureRecord> Crafts => crafts.Values;

    /// <summary>CFieldMaidManager::OnPacket (@0x14127e250): mode 0 sets the maid by its uid, mode 1 removes the uid.</summary>
    public void Apply(FieldMaidPacket packet)
    {
        switch (packet)
        {
            case FieldMaidPacket.Add a: field[a.Maid.Uid] = a.Maid; break;
            case FieldMaidPacket.Remove r: field.Remove(r.Uid); break;
        }
    }

    /// <summary>CUserMaidManager::OnPacket (@0x14127e550): mode 0 replaces the whole list, 1 sets one, 3 sets one and updates
    /// the open dialog's status, 2 removes the uid, 4 updates the open dialog's profile.</summary>
    public void Apply(UserMaidPacket packet)
    {
        switch (packet)
        {
            case UserMaidPacket.List l:
                user.Clear();
                foreach (var m in l.Maids) user[m.Uid] = m;
                break;
            case UserMaidPacket.Add a: user[a.Maid.Uid] = a.Maid; break;
            case UserMaidPacket.Update u:
                user[u.Maid.Uid] = u.Maid;
                StatusChanged?.Invoke();
                break;
            case UserMaidPacket.Remove r: user.Remove(r.Uid); break;
            case UserMaidPacket.Property p: PropertyChanged?.Invoke(p.NpcObjectId); break;
        }
    }

    /// <summary>CManufactureManager::OnPacket's record modes: the list replaces every record, a set keeps one by its key, a
    /// remove drops the key. The result and reward modes carry no record.</summary>
    public void Apply(MaidCraftItemPacket packet)
    {
        switch (packet)
        {
            case MaidCraftItemPacket.List l:
                crafts.Clear();
                foreach (var c in l.Crafts) crafts[c.Id] = c;
                break;
            case MaidCraftItemPacket.Set s: crafts[s.Craft.Id] = s.Craft; break;
            case MaidCraftItemPacket.Remove r: crafts.Remove(r.Id); break;
        }
    }

    /// <summary>CFieldMaidManager::RemoveAllMaids: the world's unload (worldservice_1.cpp:10017) empties the field maids.</summary>
    public void ClearField() => field.Clear();

    /// <summary>CNpc::GetMaid (@0x141093800): the field maid of the uid, else the user maid, else null.</summary>
    public MaidRecord Find(long uid)
    {
        if (uid == 0) return null;
        if (field.TryGetValue(uid, out var m)) return m;
        return user.TryGetValue(uid, out m) ? m : null;
    }
}

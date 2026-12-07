using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>
/// What a kept <see cref="SlotWorld"/> was taken from: the live skill book, the sub job, the field and the own worn list. The
/// hands (<see cref="SlotWorld.Weapon"/>, PC::UpdateWeaponAction, pc.cpp:2838) come from the worn list, which MyCharacter
/// replaces on every put-on and put-off (MyPC::vfunc_127 / vfunc_128, pc.cpp:1400-1427, 1454-1459), on the own
/// FieldAddUser and on ReplaceWorn; the book and the list are compared by reference. 0 B.
/// </summary>
public struct SlotWorldStamp
{
    SkillBook book;
    int subJob;
    int? field;
    IReadOnlyList<EquipItem> equips;
    bool taken;

    /// <summary>Records the inputs; true when they differ from the last ones (or none were taken): the world is taken again.</summary>
    public bool Take(SkillBook book, int subJob, int? field, IReadOnlyList<EquipItem> equips)
    {
        if (taken && (object)this.book == book && this.subJob == subJob && this.field == field
            && (object)this.equips == equips) return false;
        taken = true;
        this.book = book; this.subJob = subJob; this.field = field; this.equips = equips;
        return true;
    }

    /// <summary>Forgets the inputs: the next <see cref="Take"/> is true.</summary>
    public void Clear() => this = default;
}

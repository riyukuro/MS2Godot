using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>
/// Ours: the learned skills that were made ready last, and for what (a field, a body, the weapon in hand). Every level up brings the
/// whole skill book again (the Job packet's mode 1) with nothing learned in it, and making the same skills ready again walks every one
/// of them, its follow-ups and its effects to find each done already.
/// </summary>
public sealed class ListedBook
{
    readonly List<(int Id, int Level)> learned = new();
    object field, body;
    string weapon;

    /// <summary>Whether <paramref name="book"/>'s learned skills were the last made ready for the same field, body and weapon; if not,
    /// they are now.</summary>
    public bool Same(SkillBook book, object forField, object forBody = null, string forWeapon = null)
    {
        if (Holds(book, forField, forBody, forWeapon)) return true;
        learned.Clear();
        (field, body, weapon) = (forField, forBody, forWeapon);
        for (int i = 0, n = book?.Skills.Count ?? 0; i < n; i++)
            if (book.Skills[i] is { Level: > 0 } s) learned.Add((s.SkillId, s.Level));
        return false;
    }

    bool Holds(SkillBook book, object forField, object forBody, string forWeapon)
    {
        if (field == null || field != forField || body != forBody || weapon != forWeapon) return false;
        int at = 0;
        for (int i = 0, n = book?.Skills.Count ?? 0; i < n; i++)
        {
            if (book.Skills[i] is not { Level: > 0 } s) continue;
            if (at >= learned.Count || learned[at++] != (s.SkillId, s.Level)) return false;
        }
        return at == learned.Count;
    }

    /// <summary>Nothing is made ready: the session or the field is over, and is not held by this.</summary>
    public void Forget()
    {
        learned.Clear();
        (field, body, weapon) = (null, null, null);
    }
}

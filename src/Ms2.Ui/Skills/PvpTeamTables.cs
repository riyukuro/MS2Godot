using System;
using System.Collections.Generic;
using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>
/// Unk_PvpEntryBlock (CPVPManager m_entries, pvpmanager.h:119; unit_14101b7f0_pvpteammembertables.cpp): the team PvP's two member
/// tables, team 0xc9 (red) and 0xca (blue), each with its score and its rows. Pvp 0x6c sets both scores (SetTeamScores
/// @0x14101c470); 0x6d puts a record on the row of a PC in the field, the table chosen by that PC's PvP point (AddOrUpdateEntry
/// @0x14101c220); a PC with a point that leaves the field marks its row offline (FUN_14101c0b0 @0x14101c0b0, called from the PC's
/// teardown, pc.cpp:761); CPVPManager::Clear (Pvp 'f') empties both (Clear @0x14101b7f0). The rows are sorted online first, then by
/// name (FUN_14101c5b0) when one is added or goes offline; a record on an existing row does not move it.
/// </summary>
public sealed class PvpTeamTables
{
    /// <summary>The two teams, as the PC's PvP point (CPvPInfo::GetPoint) holds them.</summary>
    public const int RedTeam = 0xc9, BlueTeam = 0xca;

    /// <summary>Unk_PvpEntryItem (0x28, pvpmanager.h:70). The ctor takes (id, name, job, kill, win, lose); AddOrUpdateEntry passes the
    /// record's kill as <see cref="Kill"/>, its win as <see cref="Win"/> and its lose as <see cref="Lose"/>, which the result dialog
    /// shows as steal (+0x10), kill (+0x14) and death (+0x18).</summary>
    public sealed class Row
    {
        public long CharacterId { get; internal set; }
        /// <summary>The PC's name (vfunc_77) when the row was made, "Unknown" when the PC was not in the field.</summary>
        public string Name { get; internal set; } = "";
        public int Kill { get; internal set; }
        public int Win { get; internal set; }
        public int Lose { get; internal set; }
        /// <summary>The PC's sub job (GetSubJob) when the row was made, 0 when it was not in the field.</summary>
        public int Job { get; internal set; }
        public bool Online { get; internal set; } = true;
    }

    /// <summary>Unk_PvpEntryTable (0x30): m_4 the score, the rows and the id map.</summary>
    sealed class Table
    {
        public int Score;
        public readonly List<Row> Rows = new();
        public readonly Dictionary<long, Row> ById = new();

        public void Clear() { Score = 0; Rows.Clear(); ById.Clear(); }
    }

    readonly Table red = new(), blue = new();

    /// <summary>The PC in the field with this character id (WorldService::FUN_141bd1530): its name, sub job and PvP point; null when none.</summary>
    public Func<long, (string Name, int Job, int Point)?> FieldPc = _ => null;

    /// <summary>GetTeamTable (@0x14101c560): the table of 0xc9 or 0xca, else none.</summary>
    Table TeamTable(int team) => team == RedTeam ? red : team == BlueTeam ? blue : null;

    /// <summary>GetTeamRows (@0x14101c160): the rows of a team in order, empty for any other team.</summary>
    public IReadOnlyList<Row> Rows(int team) => TeamTable(team)?.Rows ?? (IReadOnlyList<Row>)Array.Empty<Row>();

    /// <summary>GetTeamScores (@0x14101c1a0): the red and blue scores.</summary>
    public (int Red, int Blue) Scores => (red.Score, blue.Score);

    /// <summary>Clear (@0x14101b7f0): both tables.</summary>
    public void Clear() { red.Clear(); blue.Clear(); }

    /// <summary>
    /// OnMessage's table part (@0x14101b830): 0x6c sets the scores; 0x6d, for a PC in the field (else nothing), puts the record on its
    /// team's table. Returns whether a table changed (the caller then refreshes the dialogs; the client returns early on a 0x6d
    /// whose PC is gone or has no PvP info). Our PC records always carry a PvP info, so only a PC that is gone returns false; a PC
    /// with a point that is no team still refreshes, as in the client. The client also writes the record into the PC's CPvPInfo
    /// (ReadRecordFromPacket); nothing reads it there, so the row alone keeps it.
    /// </summary>
    public bool Apply(PvpMessage m)
    {
        switch (m)
        {
            case PvpTeamScores s:
                SetScores(s.ScoreA, s.ScoreB);
                return true;
            case PvpTeamMemberRecord r:
                if (FieldPc(r.CharacterId) is not { } pc) return false;
                AddOrUpdate(pc.Point, r.CharacterId, r.Win, r.Lose, r.Kill);
                return true;
        }
        return false;
    }

    /// <summary>SetTeamScores (@0x14101c470).</summary>
    public void SetScores(int red, int blue) { this.red.Score = red; this.blue.Score = blue; }

    /// <summary>AddOrUpdateEntry (@0x14101c220): a new row takes the field PC's name and sub job ("Unknown" and 0 without one) and
    /// sorts the table; an existing row only takes the values.</summary>
    public void AddOrUpdate(int team, long characterId, int win, int lose, int kill)
    {
        if (TeamTable(team) is not { } t) return;
        if (t.ById.TryGetValue(characterId, out var row))
        {
            row.Win = win; row.Lose = lose; row.Kill = kill;
            return;
        }
        string name = "Unknown";
        int job = 0;
        if (FieldPc(characterId) is { } pc) { name = pc.Name ?? ""; job = pc.Job; }
        row = new Row { CharacterId = characterId, Name = name, Job = job, Kill = kill, Win = win, Lose = lose };
        t.Rows.Add(row);
        t.ById[characterId] = row;
        Sort(t);
    }

    /// <summary>FUN_14101c0b0 (@0x14101c0b0): the character's row in either table goes offline and its table is sorted.</summary>
    public void MarkOffline(long characterId)
    {
        Offline(red, characterId);
        Offline(blue, characterId);
    }

    static void Offline(Table t, long characterId)
    {
        if (!t.ById.TryGetValue(characterId, out var row)) return;
        row.Online = false;
        Sort(t);
    }

    /// <summary>SortTeamRows (@0x14101c4e0) with FUN_14101c5b0: online rows before offline ones, then by name (CStringW operator&lt;,
    /// an ordinal compare); two offline rows keep no order between them (the compare says false both ways), so the sort keeps them
    /// stable here (an in-place insertion sort: a team holds a handful of rows).</summary>
    static void Sort(Table t)
    {
        var rows = t.Rows;
        for (int i = 1; i < rows.Count; i++)
        {
            var row = rows[i];
            int j = i - 1;
            for (; j >= 0 && Before(row, rows[j]); j--) rows[j + 1] = rows[j];
            rows[j + 1] = row;
        }
    }

    static bool Before(Row a, Row b) =>
        a.Online != b.Online ? a.Online : a.Online && string.CompareOrdinal(a.Name, b.Name) < 0;
}

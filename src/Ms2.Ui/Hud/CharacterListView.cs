namespace Ms2.Ui.Hud;

/// <summary>How far a character's deletion is: none, in its waiting time, or past it (delete for good or restore).</summary>
public enum CharacterDelete { None, Waiting, Ready }

/// <summary>What changed of the character list.</summary>
[Flags]
public enum CharacterListChange { None = 0, List = 1, Row = 2, Picked = 4, Buttons = 8, Stage = 16, All = -1 }

/// <summary>A character's row: what is written on it, and its deletion.</summary>
public sealed class CharacterRow
{
    public string Sn, Name, LevelJob, Date, Place, Picture, Wait;
    public int Job;
    public bool Burning;
    public CharacterDelete Delete;
}

/// <summary>
/// The character list as the engine draws it: the characters, the free and the locked places under them, which row is picked, and what a
/// press asks for. The window with a mouse and the phone's page both show one (uicharacterlistdialog.cpp:755-1395 for what is in it).
/// </summary>
public sealed class CharacterListView : WindowView
{
    public Action<CharacterListChange, int> Moved = static (_, _) => { };
    readonly List<CharacterRow> rows = new();
    public IReadOnlyList<CharacterRow> Rows => rows;
    /// <summary>How many characters the account may have, and how many rows the list shows: those between are locked.</summary>
    public int Limit { get; private set; }
    public int Most { get; private set; }
    public int Count => Math.Max(Most, rows.Count);
    /// <summary>The picked row, a character's or a free one; -1 for none.</summary>
    public int Picked { get; private set; } = -1;
    public CharacterRow Character => Picked >= 0 && Picked < rows.Count ? rows[Picked] : null;

    public string Server { get; private set; } = "";
    public string ServerIcon { get; private set; } = "";
    public bool ServerList { get; private set; }
    public bool RegionList { get; private set; }
    public bool Health { get; private set; }
    public bool Burning { get; private set; }

    /// <summary>The list takes input: not while a character is brought in, the game starts or a deletion is answered.</summary>
    public Func<bool> Takes = static () => true;

    public bool IsCharacter(int row) => row >= 0 && row < rows.Count;
    public bool IsFree(int row) => row >= rows.Count && row < Limit;
    public bool IsLocked(int row) => row >= Math.Max(Limit, rows.Count) && row < Count;
    /// <summary>A character that waits for its deletion cannot be picked, nor can a locked place.</summary>
    public bool CanPick(int row) => IsCharacter(row) ? rows[row].Delete == CharacterDelete.None : IsFree(row);
    public bool CanStart => Character is { Delete: CharacterDelete.None };
    /// <summary>With no character picked the big button makes one. It stays when there is no place left: the press says so.</summary>
    public bool Creates => Character == null;
    public bool CanDelete => CanStart;
    public bool CanMove(int by) => Character != null && Picked + by >= 0 && Picked + by < rows.Count;

    // ---- what the controller says

    /// <summary><see cref="Server"/> without its markup.</summary>
    public string ServerPlain { get; private set; } = "";
    internal static string PlainName(string name) => System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(name, "<[^>]*>", ""));
    public void SetServer(string name, string icon)
    {
        (Server, ServerIcon) = (name ?? "", icon ?? "");
        ServerPlain = PlainName(Server);
        Moved(CharacterListChange.List, -1);
    }

    public void SetButtons(bool serverList, bool regionList, bool health)
    {
        (ServerList, RegionList, Health) = (serverList, regionList, health);
        Moved(CharacterListChange.Buttons, -1);
    }

    /// <summary>The size of the stage in the list's own units, for the buttons at its left edge.</summary>
    public (double Width, double Height) Stage { get; private set; } = (1920, 1080);
    public void SetStage(double width, double height)
    {
        if (Stage == (width, height)) return;
        Stage = (width, height);
        Moved(CharacterListChange.Stage, -1);
    }

    public void ShowBurning() { Burning = true; Moved(CharacterListChange.Buttons, -1); }

    /// <summary>The whole list. The row to pick is given up for the next one when it cannot be picked; whether that happened.</summary>
    public bool SetRows(IEnumerable<CharacterRow> list, int picked, int limit, int most)
    {
        rows.Clear();
        rows.AddRange(list);
        (Limit, Most) = (limit, most);
        Picked = picked < 0 || CanPick(picked) ? picked : NextTo(picked);
        Moved(CharacterListChange.All, -1);
        return Picked != picked;
    }

    void Changed(int row) => Moved(CharacterListChange.Row, row);
    public void SetName(int row, string name) { if (IsCharacter(row)) { rows[row].Name = name; Changed(row); } }
    public void SetPicture(int row, string path) { if (IsCharacter(row)) { rows[row].Picture = path; Changed(row); } }
    public void SetBurning(int row) { if (IsCharacter(row)) { rows[row].Burning = true; Changed(row); } }

    /// <summary>The row's deletion moved on. The picked row that begins to wait gives the pick to another.</summary>
    public void SetDelete(int row, CharacterDelete now, string wait = null)
    {
        if (!IsCharacter(row)) return;
        var r = rows[row];
        if (r.Delete == now && r.Wait == wait) return;
        bool same = r.Delete == now;
        (r.Delete, r.Wait) = (now, wait);
        Changed(row);
        if (same) return;
        Moved(CharacterListChange.Picked, row);
        if (row == Picked && now != CharacterDelete.None) Take(NextTo(row));
    }

    public int IndexOf(string sn) => rows.FindIndex(r => r.Sn == sn);

    /// <summary>A character is gone for good.</summary>
    public void Remove(int row)
    {
        if (!IsCharacter(row)) return;
        rows.RemoveAt(row);
        bool picked = Picked == row;
        if (Picked > row) Picked--;
        else if (picked) Picked = -1;
        Moved(CharacterListChange.All, -1);
        if (picked && rows.Count > 0) Take(NextTo(row));
    }

    /// <summary>Two characters change places; the pick stays on the one that was moved.</summary>
    public bool Swap(int a, int b)
    {
        if (!IsCharacter(a) || !IsCharacter(b)) return false;
        (rows[a], rows[b]) = (rows[b], rows[a]);
        if (Picked == a) Picked = b; else if (Picked == b) Picked = a;
        Moved(CharacterListChange.All, -1);
        return true;
    }

    /// <summary>The nearest character that can be picked, the ones after it first; else the first free place.</summary>
    int NextTo(int row)
    {
        for (int i = Math.Max(0, row); i < rows.Count; i++) if (CanPick(i)) return i;
        for (int i = Math.Min(row, rows.Count) - 1; i >= 0; i--) if (CanPick(i)) return i;
        return IsFree(rows.Count) ? rows.Count : -1;
    }

    void Take(int row)
    {
        if (row == Picked) return;
        Picked = row;
        Moved(CharacterListChange.Picked, row);
        if (row >= 0) TellPicked();
    }
    /// <summary>Tells which character is picked: "" for a free place.</summary>
    public void TellPicked() => Tell("OnSelectCharacter", Character?.Sn ?? "");

    // ---- what a press asks for

    public void Pick(int row) { if (Takes() && CanPick(row)) Take(row); }

    /// <summary>One row up or down for the keys and the pad, over those that cannot be picked.</summary>
    public bool Step(int by)
    {
        if (!Takes() || by == 0) return false;
        for (int i = Picked + by; i >= 0 && i < Count; i += by) if (CanPick(i)) { Take(i); return true; }
        return false;
    }

    /// <summary>The big button: the game with the picked character, or the making of a new one.</summary>
    public void Start()
    {
        if (!Takes()) return;
        if (Creates) Tell("OnCreatePC");
        else if (CanStart) Tell("OnGameStart", Character.Sn);
    }

    public void Move(int by) { if (Takes() && CanMove(by)) Tell(by < 0 ? "onClickUpArrow" : "onClickDownArrow", Picked); }
    public void Delete() { if (Takes() && CanDelete) Tell("OnDeletePC"); }
    public void CancelDelete(int row) { if (Takes() && IsCharacter(row) && rows[row].Delete == CharacterDelete.Waiting) Tell("onClickCancelDelete", rows[row].Sn); }
    public void Restore(int row) { if (Ready(row)) Tell("onClickRevivalChar", rows[row].Sn); }
    public void FinalDelete(int row) { if (Ready(row)) Tell("onClickFinalDelete", rows[row].Sn); }
    bool Ready(int row) => Takes() && IsCharacter(row) && rows[row].Delete == CharacterDelete.Ready;
    public void PickServers() { if (Takes() && ServerList) Tell("OnSceneLobbyServer"); }
    public void PickRegions() { if (Takes() && RegionList) Tell("onClickRegionList"); }
    public void Exit() { if (Takes()) Tell("OnGameExit"); }
    public void Options() { if (Takes()) Tell("OnGameOption"); }
    public void PickBurning() { if (Takes() && Burning) Tell("onClickBurningLevelupDescBtn"); }
    /// <summary>The three pages of the health advice.</summary>
    public void PickHealth(int page)
    {
        if (Takes() && Health) Tell(page switch { 0 => "onClickUserConsultation", 1 => "onClickUserPrivacyPolicy", _ => "onClickThirdPartyInfomationSharingList" });
    }
}

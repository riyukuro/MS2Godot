using Ms2.Avm2;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Hud;

/// <summary>
/// UINameTagSymbolSettingDialog (client/ms2/uinametagsymbolsettingdialog.cpp; UI id 0x4ed5, type name "NameTagSymbolSettingDialog",
/// movie uinametagsymbolsettingdialog): the picker for the symbol shown on the player's name tag, opened by the character window's
/// symbol button (<see cref="MyInfoController"/>, onSymbolClick). OnLoadComplete (@0x14131da30) adds one row per symbol of the
/// table that is not hidden for the local player (IsShown @0x1406c5c80) to "m_list" and selects the row of the symbol the player
/// wears. onOk (vfunc_28 @0x14131df40) sends the picked id as Insignia when the table has it; onOk and onCancel close the window.
/// <para>STILL-OPEN: ASScrollingList::vfunc_24(true) is run as invalidate + validateNow.</para>
/// </summary>
public sealed partial class NametagSymbolSettingController : UiController
{
    public override string Movie => "uinametagsymbolsettingdialog";
    protected override string EntityMethod => "alignment";
    public override string TypeName => "NameTagSymbolSettingDialog";
    /// <summary>The ctor (@0x14131d910) calls SetTweenEnabled(0): the window unloads at once.</summary>
    protected override bool TweenEnabled => false;

    public const int UiId = 0x4ed5;

    /// <summary>The local player's state the symbol conditions read.</summary>
    public Func<NametagSymbols.Player> Player = () => null;
    /// <summary>The symbol the local player wears (PCBase::FUN_141661e00).</summary>
    public Func<ushort> Current = () => 0;
    /// <summary>Sends the packet (FUN_140710590).</summary>
    public Action<IOutPacket> Send = _ => { };

    /// <summary>The rows added on the load, in list order.</summary>
    public IReadOnlyList<ushort> Rows => rows;
    readonly List<ushort> rows = new();

    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        var list = Native == null ? Host.Child("m_list") : null;
        var dp = list == null ? null : Host.Get(list, "dataProvider");
        if (Native == null && Rt.IsNullish(dp)) return;
        var table = Model.Tables.NametagSymbols;
        var player = Player();
        ushort current = kept ?? Current();
        kept = null;
        int selected = 0;
        rows.Clear();
        var symbols = Native == null ? null : new List<NameSymbol>();
        foreach (var id in table.Ids)
        {
            if (table.Get(id) is not { } info || table.IsHiddenFor(id, player)) continue;
            string icon = table.IconRanked(id, player), title = Model.Tables.NametagSymbolTitle(id), desc = Model.Tables.NametagSymbolDesc(id);
            string buff = info.BuffId != 0 ? Model.Tables.AdditionalDescription(info.BuffId, info.BuffLv, "tooltipDescription") : null;
            bool disabled = table.CheckCondition(id, player) == 0;
            if (id == current) selected = rows.Count;
            rows.Add(id);
            if (symbols != null) { symbols.Add(new(id, icon, disabled, title, desc, buff)); continue; }
            var row = new Dictionary<string, object> { ["id"] = (int) id, ["icon"] = icon, ["disabled"] = disabled, ["title"] = title, ["desc"] = desc };
            if (buff != null) row["info"] = buff;
            Host.Invoke(dp, "push", row);                                   // AddItem
        }
        if (Native != null) { Native.Set(symbols, selected); return; }
        Host.Invoke(list, "invalidate");                                    // vfunc_24(true)
        Host.Invoke(list, "validateNow");
        Host.Set(list, "selectedIndex", selected);
    }

    /// <summary>vfunc_28: onOk(id) sends Insignia when the table has the id, then closes; onCancel closes.</summary>
    public override bool OnCallback(string name, object[] args)
    {
        switch (name.ToLowerInvariant())
        {
            case "onok":
                if (args is { Length: > 0 })
                {
                    var id = (ushort) (short) Rt.ToInt32(args[0]);
                    if (Model.Tables.NametagSymbols.Exists(id)) Send(new InsigniaRequest(id));
                }
                Close();
                return true;
            case "oncancel":
                Close();
                return true;
        }
        return base.OnCallback(name, args);
    }
}

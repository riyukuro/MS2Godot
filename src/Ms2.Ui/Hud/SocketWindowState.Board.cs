namespace Ms2.Ui.Hud;

// What stands on the page of the socket window beside its lists, and what is written there.
public abstract partial class SocketWindowState
{
    protected bool Choosing => Board.Moment == SocketMoment.Chosen;
    /// <summary>The materials.</summary>
    public int Lines => Choosing ? Math.Min(MostLines, Board.Lines.Count) : 0;
    public bool EquipShown => Tab == Unlock && Choosing && Board.EquipNeed > 0;
    /// <summary>A second item stands on the page: the next tier, the item that takes the sockets, or the one the gemstones go to.</summary>
    public bool OtherShown => Tab switch
    {
        Upgrade => Choosing && Board.Notice.Length == 0,
        Transfer => Choosing,
        Swap => Board.Dest != null && Board.Moment is SocketMoment.Chosen or SocketMoment.Success,
        _ => false,
    };
    public string OtherBinding => !OtherShown ? null : Tab == Swap ? Board.Dest?.Binding : Board.OtherBinding;
    /// <summary>The sockets with a slot of their own; on the swap page those of the second item follow the first four.</summary>
    public int HoleSlots => Tab == Equip ? Choosing ? Math.Min(MostHoles, Board.Holes.Count) : 0 : Tab == Swap && Board.Source != null ? 2 * MostHoles : 0;
    public SocketHole? HoleAt(int index)
    {
        var holes = Tab == Equip ? Board.Holes : Tab != Swap ? null : index < MostHoles ? Board.Source?.Holes : OtherShown ? Board.Dest?.Holes : null;
        int i = Tab == Swap ? index % MostHoles : index;
        return holes != null && index < HoleSlots && i < holes.Count ? holes[i] : null;
    }

    // ---- the slots, by the controller's names; null for one that is empty or not there

    public string ChosenBinding => Board.Moment == SocketMoment.Start ? null : Tab == Swap ? Board.Source?.Binding : Board.Binding;
    public string EquipBinding => EquipShown ? Board.EquipBinding : null;
    public string LineBinding(int index) => index < Lines ? Board.Lines[index].Binding : null;
    public string HoleBinding(int index) => HoleAt(index)?.Binding is { Length: > 0 } hole ? hole : null;

    // ---- the texts

    protected const string Key = "$s_itemsocketsystem_";
    public static string TitleKey(int tab, int list) => tab switch
    {
        Equip => Key + (list == 0 ? "gemstonemanage_title_equip_slots" : "gemstonemanage_title_gem_slots"),
        Unlock => Key + (list == 0 ? "socketunlock_title_equip_slots" : "socketunlock_title_ingredient_slots"),
        Transfer => Key + (list == 0 ? "sockettransfer_title_source_slots" : "sockettransfer_title_target_slots"),
        Swap => Key + (list == 0 ? "gemstoneswap_source_slot" : "gemstoneswap_dest_slot"),
        _ => null,
    };
    public static string HelpKey(int tab) => tab switch
    {
        Equip => Key + "gemstonemanage_msg_gem_slots",
        Unlock => Key + "socketunlock_msg_ingredient_slots",
        Transfer => Key + "sockettransfer_msg_target_slots",
        Swap => Key + "gemstoneswap_msg_gem_slots",
        _ => null,
    };

    /// <summary>The help that stands in the second list's place now, null while the list is there.</summary>
    public string HelpNow => !HelpShown ? null : Tab == Unlock && Board.NoPieces ? HelpKey(Tab) + "_no" : HelpKey(Tab);

    /// <summary>What an empty page asks for.</summary>
    public static string StartKey(int tab) => Key + (tab switch
    {
        Upgrade => "gemstoneupgrade_msg_puton_gemstone",
        Equip => "gemstonemanage_msg_puton_equip",
        Unlock => "socketunlock_msg_puton_equip",
        Transfer => "sockettransfer_msg_puton_source",
        _ => "gemstoneswap_msg_puton_equip",
    });

    /// <summary>The page still asks for something: the first piece an unlock uses up, the equipment that takes the sockets. With one piece
    /// in, an unlock that needs more shows its chance; the count in red says how many are missing.</summary>
    public bool Asks => Choosing && Tab switch
    {
        Unlock => Board.EquipNeed > 0 && List(1).Picked is not { Count: > 0 },
        Transfer => Board.OtherName.Length == 0,
        _ => false,
    };
    /// <summary>What it asks for then.</summary>
    public string AskKey => Key + (Tab == Unlock ? "socketunlock_msg_puton_ingredient" : "sockettransfer_msg_puton_target");
    /// <summary>The red line about what is lost.</summary>
    public string WarningKey => Tab switch
    {
        Unlock => Key + "socketunlock_msg_select_warning",
        Transfer => Key + "sockettransfer_msg_select_warning",
        _ => null,
    };

    /// <summary>The text key a list's info button tells about, null for a list without the button.</summary>
    public string InfoKey(int list) => list != 1 || !ListShown(1) ? null : Tab switch
    {
        Unlock => Key + "socketunlock_tooltip_info_ingredient_slots",
        Transfer => Key + "sockettransfer_tooltip_info_target_slots",
        _ => null,
    };
}

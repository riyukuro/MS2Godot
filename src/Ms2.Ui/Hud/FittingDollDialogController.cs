using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.Hud;

/// <summary>What the dialog shows of the doll it dresses (FittingDollPC): the item the doll is made from (FUN_140967160), whether it
/// wears skins (FUN_14121c710 != 0) and the gender (PC::GetGender).</summary>
public sealed record FittingDollView(int ItemId, bool Skin, int Gender);

/// <summary>
/// The fitting doll window, UIFittingDollDialog (client/ms2/uifittingdolldialog.cpp, 0x141933270-0x141934c10; UI id 0x4e77, type
/// name "FittingDollDialog" @0x141933340): the window of a cube fitting doll the home owner dresses. It shows the doll's name,
/// description and the character / equip / emblem frames (SetDollInfo @0x141933b00), tells the movie its bag id and whether the
/// local player owns the plot (FUN_141934070 @0x141934070), and its one callback OnTransform (vfunc_28 @0x1419339d0) asks the host
/// whether the doll can wear the worn equipment (CanWearEquipment @0x141934430): 0 sends FittingDoll mode 3 and disables
/// "m_transform" until the player's state is no longer 0x22 (EnableTransformButton @0x141934340, from vfunc_15), 0x16 means the
/// bound-item confirm box was asked (string 0x303, its answer 0 sends), any other code is a notice (FUN_14121b840). The dialog opens
/// from the action key on a doll (actionkeyobject.cpp:2167) with the doll's id (DAT_143af25f0), which closing clears.
/// <para>STILL-OPEN: the FittingDollPC entity, the plot owner (CubeMapInformationService), the worn-item checks of CanWearEquipment
/// (FUN_14121c870 / FUN_14121c910 and the equipment lists) and the slot bag (CreateSlotBag, FUN_14121e760) are the host's hooks
/// below; none is ported, so the defaults answer as the client does with no doll (0xd). The inventory dialog 0x4e2d beside it
/// (OnLoadComplete, vfunc_66) and the drag start / end events (vfunc_dl_3 / vfunc_dl_4) are not driven here either.</para>
/// </summary>
public sealed class FittingDollDialogController : UiController
{
    public const int UiId = 0x4e77;
    /// <summary>CanWearEquipment's code for the confirm box having been asked.</summary>
    public const int ConfirmAsked = 0x16;
    /// <summary>CanWearEquipment's code with no doll, no player or no plot.</summary>
    public const int NoDoll = 0xd;
    /// <summary>The player state (GetCurStateId) the transform runs in: the button stays off while the player is in it.</summary>
    public const int TransformState = 0x22;

    public override string Movie => "uifittingdolldialog";
    protected override string EntityMethod => "alignment";
    public override string TypeName => "FittingDollDialog";

    /// <summary>The id of the doll shown (DAT_143af25f0), set before the dialog opens; closing clears it.</summary>
    public long DollId;
    /// <summary>The doll's data, null with no doll (GetMyPC of the doll id).</summary>
    public Func<long, FittingDollView> Doll = _ => null;
    /// <summary>WorldService::GetLocalPlayer() != null.</summary>
    public Func<bool> HasPlayer = () => false;
    /// <summary>The local player owns the plot the doll stands on (CubeMapInformationService owner == account id).</summary>
    public Func<long, bool> OwnsPlot = _ => false;
    /// <summary>CanWearEquipment's checks (0 can, 2 not the plot's owner, 0xd none, a worn item's error code), and whether a
    /// worn item is bound (the confirm box); only the host knows the equipment.</summary>
    public Func<long, (int Result, bool Bound)> CanWear = _ => (NoDoll, false);
    /// <summary>The own player's state id (PCBase::GetCurStateId).</summary>
    public Func<int> PlayerState = () => 0;
    /// <summary>FittingDoll sends (FUN_140710590).</summary>
    public Action<IOutPacket> Send = _ => { };
    /// <summary>FUN_14121b840: the notice of a result code (FUN_141275260 by string id, FUN_1412752d0 by string key).</summary>
    public Action<FittingDollNotice> ShowNotice = _ => { };
    public Action<MessageBoxData> ShowBox = MessageBoxQueue.Show;
    /// <summary>CreateSlotBag / FUN_14121e760 (the slot bag the movie shows): type name, doll id, wears skins; the host adds the
    /// local player object id the client passes first.</summary>
    public Action<string, long, bool> CreateBag = (_, _, _) => { };
    public Action<string> FreeBag = _ => { };
    /// <summary>CInputKeyHandler::IsActionKeyDown(0x49406, 0, 0) (MS2DragSlot::vfunc_19, FittingDollSlot::SetEnabled(true), fittingdollslot_2.cpp:134).</summary>
    public Func<int, bool> ActionKeyDown = _ => false;
    /// <summary>ItemPreviewMgr::IsHudOn (ms2dragslot.cpp:53).</summary>
    public Func<bool> IsPreviewHudOn = () => true;
    /// <summary>ItemPreviewMgr::OpenPreview(item, 0) (MS2DragSlot::vfunc_16 @0x140a7bbd0, ms2dragslot.cpp:46-56).</summary>
    public Action<Items.Item> PreviewItem;

    /// <summary>m_nTransforming: the transform was sent and the button waits.</summary>
    public bool Transforming { get; private set; }
    /// <summary>DAT_143af25f8: a fitting doll's equipment changed (set by FittingDoll modes 6 and 7 and by item event 0x6200046);
    /// the next vfunc_15 rebuilds the bag and clears it.</summary>
    public bool EquipmentChanged;

    /// <summary>OnLoadComplete @0x141933910: UIDialog's, then SetDollInfo and FUN_141934070.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        SetDollInfo();
        TellBag();
    }

    /// <summary>SetDollInfo @0x141933b00 (:330-365): the doll's name and description (functionDescription) and the frames
    /// "skin_N" / "game_N" (character), "_S" (equip) and "_N" (emblem), N the gender, S 1 with skins.</summary>
    public void SetDollInfo()
    {
        if (Doll(DollId) is not { } d) return;
        if (Host.Child("m_name") is { } name) Host.Set(name, "text", Model.Tables.ItemName(d.ItemId));
        if (Host.Child("m_desc") is { } desc) Host.Set(desc, "text", Model.Tables.ItemDescription(d.ItemId, "functionDescription"));
        if (Host.Child("m_character") is { } ch) Host.Invoke(ch, "gotoAndStop", $"{(d.Skin ? "skin" : "game")}_{d.Gender}");
        if (Host.Child("m_equip") is { } eq) Host.Invoke(eq, "gotoAndStop", $"_{(d.Skin ? 1 : 0)}");
        if (Host.Child("m_emblem") is { } em) Host.Invoke(em, "gotoAndStop", $"_{d.Gender}");
    }

    /// <summary>FUN_141934070 @0x141934070: the slot bag for the doll, and the movie's members bagID and owner.</summary>
    public void TellBag()
    {
        if (!HasPlayer()) return;
        if (Doll(DollId) is not { } d) return;
        bool owner = OwnsPlot(DollId);
        CreateBag(TypeName, DollId, d.Skin);
        Host.Set(Host.Entity, "bagID", TypeName);
        Host.Set(Host.Entity, "owner", owner ? 1 : 0);
    }

    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "notifySlotUse", StringComparison.OrdinalIgnoreCase))
        {
            if (args is not { Length: > 0 } || args[0] is not string slotName || !slotName.StartsWith(TypeName + ".", StringComparison.Ordinal))
                return false;
            int button = args.Length > 1 ? InventoryController.ArgInt(args[1]) : 0;
            if (button == 1 && ActionKeyDown(0x49406))
            {
                if (PreviewItem != null && Model != null && Model.ItemSlots.TryGetValue(slotName, out var slot)
                    && slot.Item is { } pv && IsPreviewHudOn())
                    PreviewItem(pv);
                return true;
            }
            return false;
        }
        if (!string.Equals(name, "OnTransform", StringComparison.OrdinalIgnoreCase)) return false;
        if (!HasPlayer()) return false;
        var (result, bound) = CanWear(DollId);
        if (result == 0 && bound)
        {
            // CanWearEquipment's own confirm box (string 0x303, type 1); its answer 0 sends
            ShowBox(MessageBoxQueue.CreateWithCallback(Model.Tables.Common(0x303), 1, OnConfirmTransform));
            result = ConfirmAsked;
        }
        if (result == 0) SendTransform();
        else if (result != ConfirmAsked) ShowNotice(FittingDollNotice.For(result));
        return true;
    }

    /// <summary>OnConfirmTransform @0x141934c10: the answer 0 sends.</summary>
    public bool OnConfirmTransform(int result, MessageBoxData box)
    {
        if (result == 0) SendTransform();
        return true;
    }

    /// <summary>SendFittingDoll @0x141933390: FittingDoll mode 3 with the doll's id, then the button waits.</summary>
    public void SendTransform()
    {
        if (!HasPlayer()) return;
        Send(new FittingDollTransformRequest(DollId));
        if (Host.Child("m_transform") is { } button)
        {
            Transforming = true;
            Host.Set(button, "enabled", false);
        }
    }

    /// <summary>EnableTransformButton @0x141934340 (called by vfunc_15 each update): once the player has left the transform state the
    /// button is on again. Then the doll's equipment change rebuilds the bag (vfunc_15 @0x141933a90).</summary>
    public void Update()
    {
        if (Transforming && HasPlayer() && PlayerState() != TransformState && Host.Child("m_transform") is { } button)
        {
            Transforming = false;
            Host.Set(button, "enabled", true);
        }
        if (EquipmentChanged)
        {
            TellBag();
            EquipmentChanged = false;
        }
    }

    /// <summary>vfunc_33 @0x141933ad0: item event 0x6200046 marks the equipment changed.</summary>
    public void OnItemEvent(int classId)
    {
        if (classId == 0x6200046) EquipmentChanged = true;
    }

    /// <summary>vfunc_67 @0x141933510: the doll id and the slot bag go with the dialog.</summary>
    public override void Close()
    {
        if (!IsClosed)
        {
            DollId = 0;
            FreeBag(TypeName);
        }
        base.Close();
    }

    /// <summary>Slot binding keys exposed to the movie's bag (prefix "{TypeName}."). Host's <see cref="CreateBag"/> populates Model.ItemSlots.</summary>
    public override IEnumerable<string> GetBagSlotBindings(string bag)
    {
        if (bag != TypeName || Model == null) return Array.Empty<string>();
        string prefix = TypeName + ".";
        var list = new List<string>();
        foreach (var k in Model.ItemSlots.Keys)
            if (k.StartsWith(prefix, StringComparison.Ordinal)) list.Add(k);
        return list;
    }

    public override object GetBinding(string name)
    {
        if (name != null && name.StartsWith(TypeName + ".", StringComparison.Ordinal)
            && Model != null && Model.ItemSlots.TryGetValue(name, out var slot))
            return slot.Value(Host, Model, Model.ItemSlotSources);
        return base.GetBinding(name);
    }

    public override IDictionary<string, object> GetSlotTooltip(string name)
    {
        if (name != null && name.StartsWith(TypeName + ".", StringComparison.Ordinal)
            && Model != null && Model.ItemSlots.TryGetValue(name, out var slot) && slot.Item != null)
        {
            var tip = new Items.ItemTooltip(Model, 0x20) { Localize = k => Host.Player.Translate?.Invoke(k) ?? k };
            return tip.Fill(slot.Item) ? tip.Data : new AsTooltip();
        }
        return base.GetSlotTooltip(name);
    }
}

/// <summary>A doll result's system notice: a common string id (StringId &gt; 0), or a string key (Key), with the result as the
/// parameter of the default text.</summary>
public readonly record struct FittingDollNotice(int StringId, string Key, int Param)
{
    /// <summary>FUN_14121b840 @0x14121b840 (fittingdollslot_1.cpp:201): result code to notice. An unlisted code is 0x85e with
    /// the code as its parameter.</summary>
    public static FittingDollNotice For(int result) => result switch
    {
        0xc => new(0x863, null, 0),
        2 => new(0x85c, null, 0),
        3 => new(0x85f, null, 0),
        4 => new(0x860, null, 0),
        1 => new(0x85d, null, 0),
        5 => new(0x864, null, 0),
        6 => new(0x865, null, 0),
        7 => new(0x866, null, 0),
        8 => new(0x867, null, 0),
        0x10 => new(0x868, null, 0),
        0x12 => new(0x869, null, 0),
        0x13 => new(0, "s_item_err_binditem_by_gemstone", 0),
        0xd => new(0x86a, null, 0),
        0x14 => new(0, "s_fittingdoll_failswap", 0),
        0x15 => new(0x86b, null, 0),
        _ => new(0x85e, null, result),
    };
}

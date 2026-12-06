using System.Globalization;
using Ms2.Avm2;
using Ms2.Quest;
using Ms2.Ui.Items;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIWhisperNotifyDialog (client/ms2/uiwhispernotifydialog.cpp, UI id 0x4e5e, type name "WhisperNotifyDialog", movie
/// uiwhispernotifydialog): the notices that roll in over the chat for a received whisper, a received gift and a boss notice.
/// The game scene opens it with the HUD (UISceneGame's open list, uiservice.cpp:733) and it stays (the ctor's SetFlag(0, 1)).
/// The movie rolls its rows out itself (init's count and duration); the dialog has no callbacks of its own (vfunc_13 / vfunc_28
/// are UIDialog's).
/// <para>The callers: a received whisper (UIMessengerBrowser, uimessenger.cpp:2884, <see cref="AddWhisper"/>), a gift mail
/// (scenestategame.cpp:11630, <see cref="AddGiftItem"/>) and the boss notice the side popup has no popup for
/// (uisidepopuptalk_1.cpp:273, <see cref="SystemWhisperNotice"/>).</para>
/// <para>STILL-OPEN: a gift of a designed item (its UGC look, CUgcManager FUN_1418841f0) or a score item (the instrument
/// category icon, CInstrumentDataTable::GetCategoryIconById) shows the item's own icon; updateItemIcon (vfunc_ugc_2, the UGC
/// item icon download) is not raised.</para>
/// </summary>
public sealed class WhisperNotifyController : UiController
{
    public const int UiId = 0x4e5e;
    const string EntityClass = "scaleform.ms2.controls.dialog.WhisperNotifyDialog";

    public override string Movie => "uiwhispernotifydialog";
    protected override string EntityMethod => "";
    public override AsObject FindEntity() => FindByClass(EntityClass);
    /// <summary>GetTypeName (@0x141b518b0).</summary>
    public override string TypeName => "WhisperNotifyDialog";
    /// <summary>The ctor (@0x141b51780): SetFlag(0, 1).</summary>
    public override bool AlwaysOn => true;

    /// <summary>GetTickCountMs2, in ms.</summary>
    public Func<long> Ticks = () => Environment.TickCount64;
    /// <summary>FUN_141028be0(id, picture, 1, ""): the sender's profile picture, the default one while it downloads.</summary>
    public Func<long, string, string> ProfileImage = (_, _) => "";
    /// <summary>GetProfileImagePath(key, 0): the downloaded picture's file.</summary>
    public Func<string, string> ProfileImagePath = _ => "";

    readonly Dictionary<long, long> whisperTimes = new();     // m_whisperTimes

    /// <summary>What was last given to the movie, for checks.</summary>
    public string LastCall { get; private set; }
    public object[] LastArgs { get; private set; }

    /// <summary>FUN_1422dc2d0: the movie is loaded.</summary>
    public bool Loaded => Host?.Entity != null;

    int Cooldown => Model?.Tables?.WisperIgnoreTime ?? GameTables.DefaultWisperIgnoreTime;   // m_nCooldown

    /// <summary>
    /// OnLoadInit (@0x141b519d0): init(WisperMaxCount, WisperDurationTime). vfunc_65 (@0x141b51900) adds the dialog to the
    /// UGC event listeners: the host forwards a downloaded picture to <see cref="OnProfileImage"/>.
    /// </summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        var t = Model?.Tables;
        Call("init", t?.WisperMaxCount ?? GameTables.DefaultWisperMaxCount, t?.WisperDurationTime ?? GameTables.DefaultWisperDurationTime);
    }

    /// <summary>vfunc_43 (@0x141b51a90): ASDialog::vfunc_2(3, 0, -60).</summary>
    public override void Layout(double stageW, double stageH)
    {
        if (!Loaded) return;
        Host.Align(Host.Entity, 3, 0, -60);
    }

    /// <summary>vfunc_67 (@0x141b51960): UIDialog's, the whisper times dropped and the UGC listener removed.</summary>
    public override void Close()
    {
        base.Close();
        whisperTimes.Clear();
    }

    void Call(string method, params object[] args)
    {
        LastCall = method;
        LastArgs = args;
        Host.Invoke(Host.Entity, method, args);
    }

    /// <summary>FormatId (%I64u).</summary>
    static string FormatId(long id) => unchecked((ulong)id).ToString(CultureInfo.InvariantCulture);

    /// <summary>FUN_141b529f0 (@0x141b529f0): a whisper of the id within the cooldown (WisperIgnoreTime ms).</summary>
    bool Cooling(long id) => whisperTimes.TryGetValue(id, out long t) && unchecked((uint)(Ticks() - t)) <= (uint)Cooldown;

    /// <summary>
    /// AddWhisper (@0x141b51e30): nothing before the movie is loaded (FUN_1422dc2d0) or within the cooldown of the sender's
    /// last one; else addWhisper(id, the sender's picture (FUN_141028be0(id, picture, 1, "")), text) and the time kept.
    /// </summary>
    public void AddWhisper(long characterId, string text, string picture)
    {
        if (!Loaded) return;
        if (Cooling(characterId)) return;
        Call("addWhisper", FormatId(characterId), ProfileImage(characterId, picture ?? "") ?? "", text ?? "");
        whisperTimes[characterId] = Ticks();
    }

    /// <summary>The movie's addSystemWhisper(id, portrait, text) (AddSystemWhisper @0x141b52570; the checks and the chat
    /// line are <see cref="SystemWhisperNotice"/>'s).</summary>
    public void AddSystemWhisper(string id, string portrait, string text) => Call("addSystemWhisper", id ?? "", portrait ?? "", text ?? "");

    /// <summary>
    /// The gift mail (scenestategame.cpp:11622, mode 0x16): a new item of the gift's id, rarity and count (InitWithCount;
    /// nothing for an unknown id), and AddGiftItem with s_mail_get_gift_item of its name in the rarity's colour
    /// (FUN_14183e9c0) and the sender.
    /// </summary>
    public void OnGift(string sender, int itemId, int rarity, int count)
    {
        if (Model?.Tables is not { } t) return;
        var item = Item.Create(t.Items, itemId, rarity);
        if (item == null) return;
        item.SetCountClamped(count);
        string name = $"<FONT color='#{t.Items.TextColor(rarity).ToString("x", CultureInfo.InvariantCulture)}'>{t.ItemName(itemId)}</FONT>";
        AddGiftItem(item, ClientFormat.Format(t.Common("s_mail_get_gift_item") ?? "", name, sender ?? ""));
    }

    /// <summary>
    /// AddGiftItem (@0x141b52210): an ASSlot(2) of the item's GUID, icon path, grade, count (a stackable item only) and UGC
    /// tag, and addGiftItem(slot, text). Nothing before the movie is loaded.
    /// </summary>
    public void AddGiftItem(Item item, string text)
    {
        if (!Loaded || item == null) return;
        var slot = new List<(string, object)>
        {
            ("itemGUID", FormatId(item.Uid)),                       // SetItemGUID(FUN_140719a80(uid))
            ("iconPath", item.IconPath ?? ""),                      // SetIconPathString
            ("itemGrade", item.Rarity),                             // SetItemGrade
        };
        if (item.Data.SlotMax > 1 && item.Count > 0)                // SetItemCountValue: n > 0 only
            slot.Add(("itemCount", item.Count.ToString(CultureInfo.InvariantCulture)));
        if (item.UgcTag != 0) slot.Add(("ugctag", item.UgcTag));   // SetUgcTag
        Call("addGiftItem", Host.Obj(slot.ToArray()), text ?? "");
    }

    /// <summary>vfunc_ugc_1 (@0x141b51b80): a downloaded profile picture: updateProfileImage(id, GetProfileImagePath(key, 0)).</summary>
    public void OnProfileImage(long characterId, string key)
    {
        if (!Loaded) return;
        Call("updateProfileImage", FormatId(characterId), ProfileImagePath(key ?? "") ?? "");
    }
}

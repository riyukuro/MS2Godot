using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>
/// TabContents (tabcontents.h): one page of the pet window. The dialog keeps them in m_198 and the current one in m_188; the
/// movie's onChangeTab calls OnRemoveTab (vfunc_4 of the old page) then OnChangeTab (vfunc_3 with the frame's root). vfunc_2 is
/// the pet window's notify, vfunc_1 the destroy, vfunc_5 the getUserData answer the dialog's vfunc_45 takes over its own,
/// vfunc_6 the callbacks.
/// </summary>
public abstract class PetSystemTab
{
    protected readonly PetSystemDialogController c;
    protected object root;

    protected PetSystemTab(PetSystemDialogController owner) => c = owner;

    /// <summary>The movie frame (the bar row's "frame").</summary>
    public abstract string Name { get; }
    /// <summary>TabContents::vfunc_8 (tabcontentspet*.cpp): the sub index UIPetSystemDialog::vfunc_82 returns to guide conditions.</summary>
    public virtual int TabSubIndex => -1;
    /// <summary>The bar row's label string id.</summary>
    public abstract int LabelId { get; }
    public object Root => root;
    protected UiHost Host => c.Host;

    /// <summary>vfunc_3: the page shown with its frame's root.</summary>
    public virtual void Show(object ui) => root = ui;
    /// <summary>vfunc_2: the pet window's notify.</summary>
    public virtual void Notify(int ev) { }
    /// <summary>All the page shows, for the window drawn by the engine; told again after everything that can change it.</summary>
    public virtual void FillNative(PetSystemView v) { }
    /// <summary>A request got no answer in time.</summary>
    public virtual void AskExpired() { }
    /// <summary>vfunc_4: the page left.</summary>
    public virtual void Leave() => root = null;
    /// <summary>vfunc_1: the root dropped.</summary>
    public virtual void Destroy() => root = null;
    /// <summary>vfunc_6: a callback of the page; true when taken.</summary>
    public virtual bool OnCallback(string name, object[] args) => false;
    /// <summary>vfunc_5: the page's getUserData answer, null to keep the dialog's.</summary>
    public virtual IDictionary<string, object> GetUserData(string name, object[] args) => null;
    /// <summary>vfunc_10 (@0x140c8efd0, petsystemtabcontents.cpp:64): UIPetSystemDialog::vfunc_3 (UIItemEventListener item removed).</summary>
    public virtual void OnItemRemoved(Items.Item item) { }
    public virtual IEnumerable<string> BagSlotBindings(string bag) => null;
    public virtual object Binding(string name) => null;
    public virtual IDictionary<string, object> SlotTooltip(string name) => null;
    /// <summary>m_avatar: the page's UIAvatarPet in its render target, null while it has none.</summary>
    public PetPreviewAvatar Avatar { get; protected set; }
}

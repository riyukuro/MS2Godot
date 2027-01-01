using Ms2.Net.Packets;

namespace Ms2.Ui;

/// <summary>
/// Session-lived VIP state shared by <see cref="Hud.VipDialogController"/> (UIVIPDialog 0x4f1b, uivipdialog.cpp) and
/// the VIP goods shop (UIVIPGoodsShopDialog 0x4f1d, uivipgoodsshopdialog.cpp). Holds the claimed daily benefit ids
/// (PremiumClub modes 1 and 2) and the remaining limited-goods counts (mode 3).
/// </summary>
public sealed class VipState
{
    readonly HashSet<int> claimedIds = new();
    readonly Dictionary<int, int> goodsRemaining = new();

    public IReadOnlyCollection<int> ClaimedIds => claimedIds;
    public IReadOnlyDictionary<int, int> GoodsRemaining => goodsRemaining;
    public bool GoodsReady { get; private set; }

    /// <summary>The memberships that were paid for and not answered yet: until then theirs cannot be bought again, in this shop or in one
    /// that is opened meanwhile.</summary>
    public Hud.OnceEach GoodsOrders { get; } = new();

    public event Action ClaimedListChanged;
    public event Action<int> BenefitClaimed;
    public event Action GoodsListChanged;
    public event Action<int> GoodsPurchased;

    public void Reset()
    {
        claimedIds.Clear();
        goodsRemaining.Clear();
        GoodsOrders.Clear();
        GoodsReady = false;
    }

    /// <summary>UIVIPDialog::IsBenefitClaimable (@0x140fb9720, uivipdialog.cpp:346).</summary>
    public bool IsBenefitClaimable(int benefitId, bool isVip) => isVip && !claimedIds.Contains(benefitId);

    /// <summary>UIVIPDialog::GetClaimableBenefitCount (@0x140fb8680, uivipdialog.cpp:212).</summary>
    public int GetClaimableBenefitCount(VipTable table, bool isVip)
    {
        if (!isVip || table == null) return 0;
        int n = 0;
        foreach (var b in table.BenefitItems)
            if (IsBenefitClaimable(b.Id, true)) n++;
        return n;
    }

    /// <summary>Applies inbound PremiumClub modes 1 and 2 (UIVIPDialog::FUN_140fb87d0, uivipdialog.cpp:234).</summary>
    public void ApplyClaimedList(IReadOnlyList<int> ids)
    {
        claimedIds.Clear();
        foreach (int id in ids) claimedIds.Add(id);
        ClaimedListChanged?.Invoke();
    }

    /// <summary>Applies inbound PremiumClub mode 2 (UIVIPDialog::FUN_140fb87d0, uivipdialog.cpp:245).</summary>
    public void ApplyBenefitClaimed(int benefitId)
    {
        claimedIds.Add(benefitId);
        ClaimedListChanged?.Invoke();
        BenefitClaimed?.Invoke(benefitId);
    }

    /// <summary>Applies inbound PremiumClub mode 3 (UIVIPGoodsShopDialog::vfunc_79, uivipgoodsshopdialog.cpp:281).</summary>
    public void ApplyGoodsRemaining(IReadOnlyList<(int GoodsId, int Remaining)> remaining)
    {
        goodsRemaining.Clear();
        foreach (var (id, left) in remaining) goodsRemaining[id] = left;
        GoodsReady = true;
        GoodsListChanged?.Invoke();
    }

    /// <summary>Applies inbound PremiumClub mode 4 (UIVIPGoodsShopDialog::vfunc_79, uivipgoodsshopdialog.cpp:292).</summary>
    public void ApplyGoodsPurchased(int goodsId)
    {
        GoodsOrders.End(goodsId);
        GoodsPurchased?.Invoke(goodsId);
    }

    public int RemainingOf(int goodsId) => goodsRemaining.TryGetValue(goodsId, out int n) ? n : 0;
}

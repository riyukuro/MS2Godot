using System;
using System.Collections.Generic;
using System.Globalization;
using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>
/// CSurvivalStormManager (the restored client's maplesurvival.cpp:687-760, after the GMS 2019 client's 0x74b290-0x74baa0): the
/// Mushking Royale storm zones the SurvivalEvent packet fills, kept by id in id order (the restore's std::map m_zones), and the
/// storm lines. The storm bar listens to <see cref="ZonesChanged"/> (MushkingUI::Storm_OnZones) and <see cref="Countdown"/>
/// (Storm_OnCountdown). Its text lookup and system line are the owning <see cref="MapleSurvivalManager"/>'s.
/// The storm's field effects and minimap markers (MushkingUI::StormFx_*, survivalstormfx.cpp) are <see cref="Fx"/>'s, called at
/// the restore's points.
/// </summary>
public sealed class SurvivalStormManager
{
    readonly MapleSurvivalManager owner;
    readonly SortedDictionary<short, SurvivalStormZone> zones = new();

    public SurvivalStormManager(MapleSurvivalManager owner) => this.owner = owner;

    /// <summary>MushkingUI::StormFx_*: the zone nifs and the minimap storm markers.</summary>
    public SurvivalStormFx Fx { get; } = new();

    /// <summary>m_zones, by id.</summary>
    public IReadOnlyDictionary<short, SurvivalStormZone> Zones => zones;
    /// <summary>m_bStormLoaded: set by the shrink start (mode 5).</summary>
    public bool StormLoaded { get; private set; }

    /// <summary>MushkingUI::Storm_OnZones (modes 0-3): the bar reads <see cref="FirstZone"/>.</summary>
    public event Action ZonesChanged;
    /// <summary>MushkingUI::Storm_OnCountdown (mode 6): the seconds.</summary>
    public event Action<int> Countdown;

    /// <summary>m_zones.begin(): the zone with the lowest id, null when there is none (the bar's ClearZone).</summary>
    public SurvivalStormZone? FirstZone
    {
        get
        {
            foreach (var z in zones.Values) return z;
            return null;
        }
    }

    /// <summary>CSurvivalStormManager::OnPacket (maplesurvival.cpp:687-760).</summary>
    public void Apply(SurvivalEventPacket p)
    {
        switch (p.Mode) {
            case SurvivalEventPacket.AddZoneMode:
                zones[p.Zone.Id] = p.Zone;
                Fx.OnAdd(p.Zone);
                ZonesChanged?.Invoke();
                break;
            case SurvivalEventPacket.UpdateZoneMode:
                // the radius rounds as (short)(int)(r + 0.5f); a zone the client does not hold is skipped, the bar still refreshes
                if (zones.TryGetValue(p.ZoneId, out var z))
                {
                    zones[p.ZoneId] = z = z with { Radius = (short)(int)(p.Radius + 0.5f), X = p.X, Y = p.Y, Z = p.Z };
                    Fx.OnUpdate(z);
                }
                ZonesChanged?.Invoke();
                break;
            case SurvivalEventPacket.RemoveZoneMode:
                Fx.OnRemove(p.ZoneId);
                zones.Remove(p.ZoneId);
                ZonesChanged?.Invoke();
                break;
            case SurvivalEventPacket.ClearZonesMode:
                Fx.OnClear();
                zones.Clear();
                ZonesChanged?.Invoke();
                break;
            case SurvivalEventPacket.ShrinkReadyMode:
                owner.SystemLine(FormatArg0(owner.CommonByKey(ReadyKey), p.Seconds));
                break;
            case SurvivalEventPacket.ShrinkStartMode:
                StormLoaded = true;
                Fx.OnShrinkStart();
                owner.SystemLine(owner.CommonByKey(StartKey));
                break;
            case SurvivalEventPacket.CountdownMode:
                Countdown?.Invoke(p.Seconds);
                owner.SystemLine(FormatArg0(owner.CommonByKey(ReadyKey), p.Seconds));
                break;
        }
    }

    /// <summary>Survival mode 0x13 (maplesurvival.cpp:476-481, the restore's own choice): a previous game's zones go, so a field change
    /// that skipped storm mode 3 leaves nothing stale: the effects and markers first (StormFx_OnClear, maplesurvival.cpp:522), then
    /// the zones. The bar is told on the next zone event, as in the restore.</summary>
    public void OnGameStart()
    {
        Fx.OnClear();
        zones.Clear();
    }

    public const string ReadyKey = "s_survival_event_reduce_safezone_ready", StartKey = "s_survival_event_reduce_safezone_start";

    /// <summary>FormatArg0 (maplesurvival.cpp:86-92): every "{0}" becomes the number.</summary>
    static string FormatArg0(string text, int n) => (text ?? "").Replace("{0}", n.ToString(CultureInfo.InvariantCulture));
}

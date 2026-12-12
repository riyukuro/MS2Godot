using System;

namespace Ms2.Ui;

/// <summary>
/// MyPC::FUN_14152feb0 (@0x14152feb0, mypc.cpp:4151-4191), the build mode request's checks in the client's order, before
/// RequestSetCraftMode goes out.
/// </summary>
public static class CraftModeEnter
{
    public enum Outcome
    {
        /// <summary>A dead pc asking mode 1 or 2 (:4153-4154): returns 0.</summary>
        Dead,
        /// <summary>Not a free field and the pc is off its build cells (:4161-4167): ShowBuildNotice(0x3c), returns 0. The caller
        /// shows the notice with its cell check.</summary>
        OffPlot,
        /// <summary>IsRiding and SendRequestRideMode1(0) returned 0 (:4168-4169): returns 0.</summary>
        RideOffRefused,
        /// <summary>FUN_141527960 (:4170-4171, mypc.cpp:1996): in StateHold (0x20) holding a pc that rides: returns 0.</summary>
        HeldOnMount,
        /// <summary>RequestSetCraftMode goes out (:4172-4189).</summary>
        Send,
    }

    /// <summary>The checks of FUN_14152feb0. <paramref name="cellsAllow"/> is the free-field or build-cell test (it shows the
    /// notice itself); <paramref name="rideOff"/> is SendRequestRideMode1(0), asked only while riding (the ride-off request
    /// goes out before the craft mode request, as in the client).</summary>
    public static Outcome Check(int mode, bool dead, Func<bool> cellsAllow, bool riding, Func<bool> rideOff, bool holdsRidee)
    {
        if (dead && (mode == 1 || mode == 2)) return Outcome.Dead;
        if (cellsAllow != null && !cellsAllow()) return Outcome.OffPlot;
        if (riding && (rideOff == null || !rideOff())) return Outcome.RideOffRefused;
        if (holdsRidee) return Outcome.HeldOnMount;
        return Outcome.Send;
    }
}

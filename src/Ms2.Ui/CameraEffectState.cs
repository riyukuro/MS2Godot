namespace Ms2.Ui;

/// <summary>
/// The camera manager's effect state the trigger camera objects drive (camera.h:301-311): the depth of field request
/// (m_1b4 on, m_1b8 fading out, FUN_140af0b70 @0x140af0b70, camera.cpp:1588-1603), the remembered setting flag (m_248, RememberSetting @0x140aed180 / FUN_140aed1c0 @0x140aed1c0) and the
/// effect state's EndInterpolationTime (m_effect.m_20, set by TriggerObjectCamera::vfunc_3 :934). The effects flag (m_244,
/// FUN_140af7be0) and the shake queue are <see cref="Ms2.Formats.World.CameraEffects"/>.
/// <see cref="DofNear"/> and <see cref="DofFar"/> are what the DoF post effect was last given (FUN_1411780e0
/// @0x1411780e0, the shader constants gfRange and gfNearZ), at first the effect file's 250 / 18000; the field's bloom pass
/// reads them when the graphic option advancedEffect draws the depth of field (Ms2.Formats.Options.DepthOfField).
/// The client's constants are global and outlive a field change; this state is the field camera's and starts over.
/// </summary>
public sealed class CameraEffectState
{
    /// <summary>m_1b4: a trigger camera asked for the depth of field and it has not been handed back.</summary>
    public bool DofOn { get; private set; }
    /// <summary>m_1b8: the off request, applied when the follow mode is set.</summary>
    public bool DofFadeOut { get; private set; }
    public float DofNear { get; private set; } = Ms2.Formats.Options.DepthOfField.DefaultNear;
    public float DofFar { get; private set; } = Ms2.Formats.Options.DepthOfField.DefaultFar;
    /// <summary>m_248: a setting is remembered (RememberSetting) and the next effect stop puts it back.</summary>
    public bool Remembered { get; private set; }
    /// <summary>m_effect.m_20: the end interpolation time the action camera's end flies for.</summary>
    public float EndInterpolation { get; set; }

    /// <summary>FUN_140af0b70(bOn, near, far): only when the state differs. On sets m_1b4, clears m_1b8 and gives the
    /// effect near and far; off asks for the fade (m_1b8).</summary>
    public void Dof(bool on, float near, float far)
    {
        if (DofOn == on) return;
        if (on)
        {
            DofOn = true;
            DofFadeOut = false;
            DofNear = near;
            DofFar = far;
        }
        else DofFadeOut = true;
    }

    /// <summary>The follow mode's SetMode tail (camera.cpp:2175-2182): a pending off request ends and the effect takes the
    /// follow mode's near and far.</summary>
    public void FollowModeSet(float near, float far)
    {
        if (!DofFadeOut) return;
        DofOn = false;
        DofFadeOut = false;
        DofNear = near;
        DofFar = far;
    }

    /// <summary>RememberSetting: m_248 = 1 (the setting itself is kept by the camera).</summary>
    public void Remember() => Remembered = true;

    /// <summary>FUN_140aed1c0: m_248 = 0.</summary>
    public void Forget() => Remembered = false;

    /// <summary>FUN_140af1a90's reset of the effect state (camera.cpp:1658-1673): the end interpolation back to 0. The
    /// remembered setting it then puts on the mode (:1674-1682) is the camera's to do.</summary>
    public void StopEffects() => EndInterpolation = 0;
}

namespace Ms2.Net;

/// <summary>
/// The home setting's three bytes (background, light, camera) waiting for the field to be built. An option packet
/// (ResponseCube 0x33, 0x34, 0x36, scenestategame.cpp:10699-10743) carries one of them and runs only its own apply (ApplyBg,
/// ApplyLight, ApplyCamera, ugchomebgdata.cpp:166-172); each byte is its own field of the setting (Unk_UhSetting), so a later
/// packet does not take back an earlier one's byte.
/// </summary>
public static class HomeSettingParts
{
    /// <summary>The waiting parts with a later packet's parts over them: a part the packet does not carry (null) stays.</summary>
    public static (byte? Bg, byte? Light, byte? Camera) Merge((byte? Bg, byte? Light, byte? Camera)? waiting, byte? bg, byte? light, byte? camera) =>
        (bg ?? waiting?.Bg, light ?? waiting?.Light, camera ?? waiting?.Camera);
}

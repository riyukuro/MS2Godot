using Ms2.Avm2;

namespace Ms2.Ui.Hud;

/// <summary>
/// UIUGCCameraDialog (uiugcbannerdialog.cpp:813-960, UI 0x4e5b, movie uiugccameradialog, "UGCCameraDialog"): the photo frame
/// over the field. Key row 400008 (keytable.cpp:787) and the game menu's FUN_14193e760 (uigamemenudialog.cpp:2426) toggle it.
/// <list type="bullet">
/// <item>The load gives the movie the frame's default, min and max size and the preview time ("open", the client constants
/// UGCCameraDefaultSize 320, UGCCameraMinSize 160, UGCCameraMaxSize 640, UGCCameraSnapshotPreviewTime 3000).</item>
/// <item>The shutter ("OnSnapShot": the frame's stage x, y, width, height) keeps the rect divided by the UI scale; two frames
/// later the photo sounds play, the back buffer's rect is saved as a PNG under Custom\Image and the movie is told
/// ("savedSnapShot" / "failedSnapShop", the client's spelling); an open image upload dialog (0x4e56) rebuilds its list.</item>
/// <item>The profile button ("onProfile") opens the profile upload (CUgcManager::OpenProfileUpload).</item>
/// </list>
/// The ctor (@0x141b37fb0) turns the tween on (m_80 = 1).
/// </summary>
public sealed class UgcCameraDialogController : UiController
{
    public const int DialogId = 0x4e5b;

    public override string Movie => "uiugccameradialog";
    protected override string EntityMethod => "failedSnapShop";
    public override string TypeName => "UGCCameraDialog";

    /// <summary>UGCCameraDefaultSize (constantsblocks.cpp:768).</summary>
    public int DefaultSize = 320;
    /// <summary>UGCCameraMinSize (:769).</summary>
    public int MinSize = 160;
    /// <summary>UGCCameraMaxSize (:770).</summary>
    public int MaxSize = 640;
    /// <summary>UGCCameraSnapshotPreviewTime (:771).</summary>
    public int PreviewTime = 3000;

    /// <summary>CUIService::GetUIScale: the movie's stage rect divided by it is the back buffer's.</summary>
    public Func<float> UiScale = () => 1f;
    /// <summary>SaveUgcThumbnailImage(rect, 0) (ugcmanager_1.cpp:914): the back buffer's left, top, right, bottom saved as
    /// Custom\Image\cmr_&lt;time&gt;.png and its icon made; the file's name, or null on failure.</summary>
    public Func<int, int, int, int, string> SaveThumbnail = (_, _, _, _) => null;
    /// <summary>PlaySystemSound.</summary>
    public Action<string> PlaySound = _ => { };
    /// <summary>The open image upload dialog's FUN_141b3a600 (its list rebuilt, nothing selected); nothing when it is closed.</summary>
    public Action RefreshUpload = () => { };
    /// <summary>CUgcManager::OpenProfileUpload.</summary>
    public Action OpenProfileUpload = () => { };

    /// <summary>s_strProfileTakePhoto / s_strPCTakePhoto.</summary>
    public const string ProfileTakePhoto = "profile_take_photo", PcTakePhoto = "PC_take_photo";
    /// <summary>FUN_141028910(5): the url folder savedSnapShot names (the movie only checks the url is not empty).</summary>
    public const string ProfileUrlFolder = "./Custom/Profile";

    /// <summary>m_188: 1 after the shutter, 2 a frame later, saved and 0 the frame after.</summary>
    public int State { get; private set; }
    /// <summary>m_18c / m_190 / m_194 / m_198: the rect in back buffer pixels.</summary>
    public (int X, int Y, int W, int H) Rect { get; private set; }
    /// <summary>m_178: the url sent with savedSnapShot.</summary>
    public string SavedUrl { get; private set; } = "";
    /// <summary>m_180: the file's client path (ImageFolder\name).</summary>
    public string SavedPath { get; private set; } = "";

    /// <summary>OnLoadInit (@0x141b38320): "open" with the sizes and the preview time.</summary>
    public override void OnLoadComplete()
    {
        base.OnLoadComplete();
        if (Host?.Entity != null) Host.Invoke(Host.Entity, "open", DefaultSize, MinSize, MaxSize, PreviewTime);
    }

    /// <summary>vfunc_28 (@0x141b384b0).</summary>
    public override bool OnCallback(string name, object[] args)
    {
        if (string.Equals(name, "OnSnapShot", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length > 0 && Host?.Entity != null)
            {
                float scale = UiScale();
                int At(int i) => (int)(Rt.ToNumber(args.ElementAtOrDefault(i)) / scale);
                Rect = (At(0), At(1), At(2), At(3));
                State = 1;
            }
            return true;
        }
        if (string.Equals(name, "onProfile", StringComparison.OrdinalIgnoreCase)) OpenProfileUpload();
        return false;
    }

    /// <summary>vfunc_72 (@0x141b381d0), each frame while open.</summary>
    public void Tick()
    {
        if (IsClosed || State == 0) return;
        if (State == 1) { State = 2; return; }
        State = 0;
        PlaySound(ProfileTakePhoto);
        PlaySound(PcTakePhoto);
        SaveSnapshot(Rect.X, Rect.Y, Rect.W, Rect.H);
        RefreshUpload();
    }

    /// <summary>SaveSnapshot (@0x141b386b0).</summary>
    void SaveSnapshot(int x, int y, int w, int h)
    {
        string name = SaveThumbnail(x, y, x + w, y + h);
        if (Host?.Entity == null) return;
        if (!string.IsNullOrEmpty(name))
        {
            SavedUrl = ProfileUrlFolder + "/" + name;
            SavedPath = UgcManager.ImageFolder + "\\" + name;
            Host.Invoke(Host.Entity, "savedSnapShot", SavedUrl);
        }
        else Host.Invoke(Host.Entity, "failedSnapShop");
    }

    /// <summary>SaveUgcThumbnailImage's file name: "cmr_" and the 64-bit time.</summary>
    public static string SnapshotName(long unixSeconds) => $"cmr_{unixSeconds}.png";
}

namespace Ms2.Ui.Hud;

/// <summary>A directory entry as FindFirstFileW / FindNextFileW give it: the name, the write and create times (any
/// increasing tick unit), and whether it is a directory.</summary>
public readonly record struct UgcFileEntry(string Name, long WriteTime, long CreateTime, bool IsDirectory);

/// <summary>
/// The file system and shell calls of the UGC uploads, in the client's own path forms (".\Custom\Image\a.png",
/// ".\Custom\Thumbnail/a.png", "./Custom/Thumbnail/a.png"): the host maps the client's Custom folder to its own.
/// </summary>
public interface IUgcFiles
{
    /// <summary>The entries of a folder (FindFirstFileW on folder\*.*), "." and ".." left out; none for a missing folder.</summary>
    IEnumerable<UgcFileEntry> List(string folder);
    /// <summary>_waccess(path, 0).</summary>
    bool Exists(string path);
    /// <summary>FindFirstFileW's last write time; null for a missing file.</summary>
    long? WriteTime(string path);
    /// <summary>GetImageFileInfo (D3DXGetImageInfoFromFile): the image's size, null when it cannot be read.</summary>
    (int Width, int Height)? ImageSize(string path);
    /// <summary>CUgcImageConverter::ConvertThumbnail (ugcmanager_1.cpp:510): <paramref name="src"/> loaded, any old
    /// <paramref name="dst"/> deleted, scaled to size x size A8R8G8B8 and saved as a PNG; 0, or the converter's error.</summary>
    int MakeThumbnail(string src, string dst, int size);
    /// <summary>DeleteThumbnails: every file in the folder deleted.</summary>
    void DeleteFiles(string folder);
    /// <summary>CopyFileW(src, dst, bFailIfExists 1).</summary>
    bool Copy(string src, string dst);
    /// <summary>_wfopen(path, "rb") and the whole file; null when it cannot be opened.</summary>
    byte[] Read(string path);
    /// <summary>DeleteFileW.</summary>
    void Delete(string path);
    /// <summary>ShellExecute of explorer on the folder.</summary>
    void OpenFolder(string folder);
    /// <summary>ShellExecute of mspaint on the file.</summary>
    void OpenInEditor(string path);
    /// <summary>FUN_141b6e360, the Open File dialog in <paramref name="dir"/> with <paramref name="filter"/>: the picked path,
    /// or "" when cancelled. The client's dialog is modal; the host's answers later.</summary>
    void PickImage(string dir, string filter, Action<string> picked);
}

/// <summary>
/// CUploadFile (ugcmanager_*.cpp): one image file of the upload folder. <see cref="Set"/> splits the path into the title
/// (the name without its extension) and the extension.
/// </summary>
public sealed class UgcUploadFile
{
    public string Path { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Title { get; private set; } = "";
    public string Ext { get; private set; } = "";
    public long WriteTime { get; private set; }
    public long CreateTime { get; private set; }

    /// <summary>CUploadFile::Set(path, name, write, create, 1): _wsplitpath of the path gives the title and extension.</summary>
    public void Set(string path, string name, long write, long create)
    {
        Path = path; Name = name; WriteTime = write; CreateTime = create;
        string file = path[(Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/')) + 1)..];
        int dot = file.LastIndexOf('.');
        Title = dot >= 0 ? file[..dot] : file;
        Ext = dot >= 0 ? file[dot..] : "";
    }

    /// <summary>GetThumbnailDir: the thumbnail's file system path.</summary>
    public string ThumbnailDir => UgcManager.ThumbnailFolder + "/" + Title + ".png";

    /// <summary>GetThumbnailFilePath: the thumbnail's url for the movies.</summary>
    public string ThumbnailPath => "./Custom/Thumbnail/" + Title + ".png";

    /// <summary>Refresh: FindFirstFileW on the path; true (the new write time kept) when the file changed since.</summary>
    public bool Refresh(IUgcFiles files)
    {
        if (files.WriteTime(Path) is not long t || t == WriteTime) return false;
        WriteTime = t;
        return true;
    }
}

/// <summary>m_user of CUgcUploadCtrl: the uploading user (DAT_143ab2830 the picked server's id, the account and the
/// character).</summary>
public readonly record struct UgcUser(int Type, long AccountId, long CharacterId);

/// <summary>
/// CUgcViewer (ugcviewerequip.cpp): what an upload kind previews its picked file on and restores when the upload ends.
/// </summary>
public interface IUgcViewer
{
    /// <summary>vfunc_2: whether the viewer has content of its own (HasViewerContent); the base's 0.</summary>
    bool HasContent { get; }
    /// <summary>vfunc_3(file): show the file; false when it could not.</summary>
    bool Preview(UgcUploadFile file);
    /// <summary>vfunc_4: put back what was shown before the preview.</summary>
    void Restore();
    /// <summary>vfunc_5: the per-frame refresh mark.</summary>
    void MarkRefreshed();
    /// <summary>vfunc_10: the value UploadUgcFile posts after the uid (FUN_1418a41a0).</summary>
    long Value { get; }
}

/// <summary>
/// CUgcViewerProfile (ugcviewerequip.cpp:705-790): the profile picture shows on the character window.
/// <list type="bullet">
/// <item>vfunc_3 needs the current upload, a local player, the file on disk and a thumbnail path; the upload's file
/// becomes it, and with the character window (0x2711) up ShowProfileImage(thumbnail path).</item>
/// <item>vfunc_4: the window's RefreshProfileImage; vfunc_5: m_bRefreshed; vfunc_9: 0x6b; vfunc_10: the character id.</item>
/// </list>
/// </summary>
public sealed class ProfileUploadViewer : IUgcViewer
{
    readonly UgcManager manager;
    public ProfileUploadViewer(UgcManager manager, UgcUser user) { this.manager = manager; User = user; }

    public UgcUser User { get; }
    /// <summary>m_bRefreshed.</summary>
    public bool Refreshed { get; private set; }
    public bool HasContent => false;
    public long Value => User.CharacterId;
    /// <summary>vfunc_9: 0x6b.</summary>
    public int Id => 0x6b;

    public bool Preview(UgcUploadFile file)
    {
        var ctrl = manager.Current;
        if (ctrl == null || !manager.HasLocalPlayer() || file == null || !manager.Files.Exists(file.Path)) return false;
        if (file.ThumbnailPath.Length == 0) return false;
        ctrl.File = file;
        if (manager.MyInfo?.Invoke() is not { } info) return false;
        info.ShowProfileImage(file.ThumbnailPath);
        return true;
    }

    public void Restore() => manager.MyInfo?.Invoke()?.RefreshProfileImage();
    public void MarkRefreshed() => Refreshed = true;
}

/// <summary>
/// CUgcViewerGuildMark (ugcviewerequip.cpp:1250-1320): the guild mark shows on the guild window.
/// <list type="bullet">
/// <item>vfunc_3 (@0x1418a1c10) needs the current upload, a local player, a guild, the file on disk and a thumbnail path; the
/// upload's file becomes it, then the guild window (0x4e4f) SetGuildMarkIfOpen(thumbnail path); no window gives false.</item>
/// <item>vfunc_4 (@0x1418a1ee0): the window's SetOwnGuildMark; vfunc_5: m_bRefreshed; vfunc_9: 0x6b; vfunc_10: the guild id;
/// vfunc_6 (@0x1418a2000): CUgcGuildMarkProxy::Write, the guild id alone.</item>
/// </list>
/// </summary>
public sealed class GuildMarkUploadViewer : IUgcViewer
{
    readonly UgcManager manager;
    public GuildMarkUploadViewer(UgcManager manager, long guildId) { this.manager = manager; GuildId = guildId; }

    /// <summary>m_mark.m_nGuildId.</summary>
    public long GuildId { get; }
    public bool Refreshed { get; private set; }
    public bool HasContent => false;
    public long Value => GuildId;
    public int Id => 0x6b;

    public bool Preview(UgcUploadFile file)
    {
        var ctrl = manager.Current;
        if (file == null || ctrl == null || !manager.HasLocalPlayer() || manager.GuildId() == 0) return false;
        if (!manager.Files.Exists(file.Path) || file.ThumbnailPath.Length == 0) return false;
        ctrl.File = file;
        if (manager.GuildDialog() is not { } guild) return false;
        guild.SetGuildMarkIfOpen(file.ThumbnailPath);
        return true;
    }

    public void Restore() => manager.GuildDialog()?.SetOwnGuildMark();
    public void MarkRefreshed() => Refreshed = true;
}

/// <summary>
/// CUgcViewerWeddingProfile (ugcviewerequip.cpp:788-865, 1327): the wedding profile picture previews on the married
/// couple window (0x4f8c).
/// <list type="bullet">
/// <item>vfunc_3 (@0x1418a16b0) needs a file, current upload, local player, wedding proxy state 2 (married), the file
/// on disk and a thumbnail path; stores the file on the upload and calls UIWeddingDialog::SetProfile(thumbnail path).</item>
/// <item>vfunc_4 (@0x1418a1970): UIWeddingDialog::SetOwnProfile; vfunc_5: m_bRefreshed; vfunc_9: 0xaa; vfunc_10: character id.</item>
/// </list>
/// </summary>
public sealed class WeddingProfileUploadViewer : IUgcViewer
{
    readonly UgcManager manager;
    public WeddingProfileUploadViewer(UgcManager manager, UgcUser user) { this.manager = manager; User = user; }

    public UgcUser User { get; }
    public bool Refreshed { get; private set; }
    public bool HasContent => false;
    public long Value => User.CharacterId;
    /// <summary>vfunc_9 (@0x1418a1b30): 0xaa.</summary>
    public int Id => 0xaa;

    public bool Preview(UgcUploadFile file)
    {
        var ctrl = manager.Current;
        if (file == null || ctrl == null || !manager.HasLocalPlayer()) return false;
        if (manager.WeddingProxyState() != 2) return false;
        if (!manager.Files.Exists(file.Path) || file.ThumbnailPath.Length == 0) return false;
        ctrl.File = file;
        if (manager.WeddingDialog?.Invoke() is not { } dlg) return false;
        dlg.SetProfile(file.ThumbnailPath);
        return true;
    }

    public void Restore() => manager.WeddingDialog?.Invoke()?.SetOwnProfile();
    public void MarkRefreshed() => Refreshed = true;
}

/// <summary>
/// CUgcUploadCtrl: one upload, its kind, dialog, picked file and viewer, and m_upload (the type, uid, name, the
/// answer's path) with m_strResult, the file PrepareUpload chose to post.
/// </summary>
public sealed class UgcUploadCtrl
{
    public int Kind { get; set; }
    public int Dialog { get; set; }
    public UgcUploadFile File { get; set; }
    public IUgcViewer Viewer { get; set; }
    public UgcUser User { get; set; }
    /// <summary>m_upload.m_nType: 1 while a prepared upload is out.</summary>
    public int UploadType { get; set; }
    public long Uid { get; set; }
    public string Name { get; set; } = "";
    /// <summary>m_upload.m_strPath: the web host's answer text.</summary>
    public string Path { get; set; } = "";
    /// <summary>m_strResult: the file to post.</summary>
    public string Result { get; set; } = "";
    /// <summary>m_itemId: the item a blueprint upload edits (0 for a new blueprint).</summary>
    public long ItemUid { get; set; }

    /// <summary>
    /// PrepareUpload(uid) (PrepareUploadByKind, ugcviewerequip.cpp:1516-1521). Kinds 5, 6 and 10 are FUN_1418a43d0
    /// (ugcviewerequip.cpp:1579): no file gives 0xb, else the file's thumbnail is the one posted.
    /// </summary>
    public int PrepareUpload()
    {
        if (Kind is not (UgcManager.ProfileKind or UgcManager.GuildMarkKind or UgcManager.WeddingProfileKind)) return 0xd;
        if (File == null) return 0xb;
        Result = File.ThumbnailDir;
        return 0;
    }
}

/// <summary>
/// CUgcManager's uploads (ugcmanager_4.cpp): the current upload, its folder's image files (m_files), the preview, the
/// upload through CSoapClient::UploadPendingUgc (soapclient.cpp:99) and its answer (FUN_141882d80).
/// The client's upload is synchronous; here <see cref="Post"/> answers later and the rest runs then.
/// </summary>
public sealed class UgcManager
{
    public const int ProfileKind = 5;
    /// <summary>The guild mark upload's kind (OpenGuildMarkUpload's SetKind(6)).</summary>
    public const int GuildMarkKind = 6;
    /// <summary>The wedding profile upload's kind (OpenWeddingProfileUpload's SetKind(10), ugcmanager_4.cpp:792).</summary>
    public const int WeddingProfileKind = 10;
    public const int UploadDialogId = 0x4e56;
    /// <summary>The equip / cube / mount upload's dialog (UIUGCItemEditDialog, eUI_4e69).</summary>
    public const int EquipDialogId = 0x4e69;
    /// <summary>UIItemBlueprintCreateDialog's UI id.</summary>
    public const int BlueprintDialogId = 0x4f7b;
    /// <summary>The blueprint upload kind (the upload dialog's m_188 9; its icon file is kind 0xd1 on the viewer's image).</summary>
    public const int BlueprintKind = 9;
    /// <summary>The feature table's id 0xe9 (the blueprint create dialog's upload).</summary>
    public const int BlueprintFeature = 0xe9;
    /// <summary>FUN_141026920(3 / 5): the image folder of the banner and profile kinds.</summary>
    public const string ImageFolder = @".\Custom\Image";
    /// <summary>FUN_141026920(10) (stringidinterface.cpp:269): the wedding profile image folder.</summary>
    public const string WeddingProfileFolder = @".\Custom\WeddingProfile";
    public const string ThumbnailFolder = @".\Custom\Thumbnail";
    /// <summary>ConvertThumbnail's size.</summary>
    public const int ThumbnailSize = 107;
    /// <summary>The extensions the scan takes (m_extensions).</summary>
    static readonly string[] Extensions = { ".dds", ".png", ".jpg" };
    /// <summary>AddImage's open-file filter.</summary>
    public const string ImageFilter = "Image Files (*.dds, *.png, *.jpg)";

    public UgcManager(IUgcFiles files, GameTables tables) { Files = files; Tables = tables; }

    public IUgcFiles Files { get; }
    GameTables Tables { get; }

    /// <summary>GetMode (Ugc mode 0x16).</summary>
    public Func<int> Mode = () => 0;
    /// <summary>GetCurrentUpload.</summary>
    public UgcUploadCtrl Current { get; private set; }
    /// <summary>The upload lock (LockForUpload / UnlockUpload).</summary>
    public bool Locked { get; private set; }

    /// <summary>A post is out (<see cref="Post"/> has not answered yet).</summary>
    bool posting;
    /// <summary>m_bInit: set by SetInitialized (@0x14187f1f0) during a frame's preview refresh, closing the dialog.</summary>
    bool initialized;

    readonly List<UgcUploadFile> files = new();

    // ---- the host ---------------------------------------------------------------------------------------------------

    /// <summary>FUN_141275260(id, 1, 1): a system notice of common string id.</summary>
    public Action<int> CommonNotice;
    /// <summary>ShowSystemNotice(text).</summary>
    public Action<string> Notice;
    /// <summary>A box of common string id (FUN_140d73bc0), with the listener and tag; null listener = none.</summary>
    public Action<int, IMessageBoxListener, string> Box;
    /// <summary>A box of a text (CommonByKey / FormatStringId).</summary>
    public Action<string> TextBox;
    /// <summary>CBlockManager::FindBlockedAction(3) (FUN_140a30ad0 shows its notice). STILL-OPEN: no block list.</summary>
    public Func<bool> UploadBlocked = () => false;
    /// <summary>FindDialog(id): open and not closed.</summary>
    public Func<int, bool> DialogOpen = _ => false;
    public Action<int> CloseDialog;
    public Action<int> ToggleDialog;
    /// <summary>The open upload dialog (FindDialog(0x4e56) as UIUGCImageUploadDialog).</summary>
    public Func<UgcImageUploadController> UploadDialog = () => null;
    /// <summary>The open blueprint create dialog (FindObject(0x4f7b)), null when it is not up.</summary>
    public Func<UgcBlueprintCreateDialogController> BlueprintDialog = () => null;
    /// <summary>The open item design dialog (GetUGCItemEditDialog(0x4e69)), null when it is not up.</summary>
    public Func<UgcItemEditDialogController> ItemEditDialog = () => null;
    /// <summary>The feature table's id <see cref="BlueprintFeature"/> is on for this client's data.</summary>
    public Func<bool> BlueprintFeatureOn = () => true;
    /// <summary>FindMyInfoDialog(0x2711), null when it is not up.</summary>
    public Func<MyInfoController> MyInfo;
    public Func<bool> HasLocalPlayer = () => false;
    /// <summary>The scene is the field (0x620000c).</summary>
    public Func<bool> InField = () => false;
    /// <summary>DAT_143ab2830 / DAT_143ab2820 / DAT_143ab2828.</summary>
    public Func<UgcUser> User = () => default;
    /// <summary>
    /// CSoapClient::UploadUgcFile in SOAP mode 2: the body posted to urq.aspx; the answer's text (the code is not read by
    /// UploadPendingUgc). False when the client is not in SOAP mode 2 (UploadPendingUgc's "NoUploadWithSoap", 1).
    /// </summary>
    public Func<byte[], Action<string>, bool> Post = (_, _) => false;
    /// <summary>SendUGCMode11(key): the profile picture's key to the game server.</summary>
    public Action<string> SendProfileKey;
    /// <summary>SendUGCMode12(key) (@0x141883780, ugcmanager_4.cpp:1525): the wedding profile picture's key to the game server.</summary>
    public Action<string> SendWeddingProfileKey;
    /// <summary>IsWeddingEnabled (weddingproxy.cpp:474): feature 0x104, gates OpenWeddingProfileUpload.</summary>
    public Func<bool> WeddingEnabled = () => true;
    /// <summary>WeddingManager::GetWeddingProxy()->m_nState: must be 2 (married) to preview wedding profile.</summary>
    public Func<int> WeddingProxyState = () => 0;
    /// <summary>UIWeddingDialog (0x4f8c) when open, else null.</summary>
    public Func<WeddingDialogController> WeddingDialog;
    /// <summary>Optional off-thread file reader for <see cref="UploadPending"/> so large files never block the main thread.
    /// When null, reads synchronously via <see cref="IUgcFiles.Read"/>.</summary>
    public Action<string, Action<byte[]>> ReadFileAsync;
    /// <summary>SendUGCMode0: the upload failed.</summary>
    public Action SendUploadFailed;
    /// <summary>UICharacterListDialog(0x4ef1).FUN_1418ed4e0(character id, key): the lobby's upload.</summary>
    public Action<long, string> LobbyProfile;
    /// <summary>CGuildManager::GetGuildId: the own guild, 0 for none.</summary>
    public Func<long> GuildId = () => 0;
    /// <summary>The guild window (0x4e4f) the guild mark viewer shows on, or null.</summary>
    public Func<GuildDialogController> GuildDialog = () => null;
    /// <summary>CBlockManager::FindBlockedAction(8) with its notice (FUN_140a30ad0): true when the guild mark upload is
    /// blocked. STILL-OPEN: the port has no block manager feed, so nothing blocks.</summary>
    public Func<bool> GuildMarkBlocked = () => false;
    /// <summary>SendUGCMode1 (@0x141883170): the upload asked of the game server first.</summary>
    public Action<UgcUploadCtrl> SendUpload;
    /// <summary>SendUGCMode3 (@0x1418832a0): the posted upload confirmed to the game server.</summary>
    public Action<UgcUploadCtrl> SendConfirm;
    /// <summary>SaveBufferToFileW(path, D3DXIFF_PNG, target, rect, 0): the back buffer's left, top, right, bottom written as a
    /// PNG at the client path; false when it is not written.</summary>
    public Func<string, int, int, int, int, bool> SaveBuffer = (_, _, _, _, _) => false;
    /// <summary>time(): the seconds the snapshot's name takes.</summary>
    public Func<long> Now = () => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    // ---- opening ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// OpenProfileUpload (@0x14187fb30, ugcmanager_4.cpp:734): mode 1 gives notice 0x2e7; a blocked upload stops;
    /// OpenExclusiveUploadDialog(0x4e56) (@0x14188fdb0) stops when the dialog is up, else closes 0x4e69 and 0x4e70.
    /// Then the upload: a profile viewer for the user, kind 5, the dialog 0x4e56, toggled open.
    /// </summary>
    public void OpenProfileUpload()
    {
        if (Mode() == 1) { CommonNotice?.Invoke(0x2e7); return; }
        if (UploadBlocked()) return;
        if (DialogOpen(UploadDialogId)) return;
        CloseDialog?.Invoke(0x4e69);
        CloseDialog?.Invoke(0x4e70);
        var user = User();
        var ctrl = new UgcUploadCtrl { Kind = ProfileKind, User = user, Dialog = UploadDialogId };
        ctrl.Viewer = new ProfileUploadViewer(this, user);
        Current = ctrl;
        ToggleDialog?.Invoke(UploadDialogId);
    }

    /// <summary>
    /// OpenWeddingProfileUpload (@0x14187fd80, ugcmanager_4.cpp:768-798): mode 1 gives notice 0x2e7; blocked action 3
    /// stops; !IsWeddingEnabled stops; OpenExclusiveUploadDialog(0x4e56) stops when open, else closes 0x4e69 and 0x4e70.
    /// Creates kind 10 upload with <see cref="WeddingProfileUploadViewer"/> and toggles dialog 0x4e56.
    /// </summary>
    public void OpenWeddingProfileUpload()
    {
        if (Mode() == 1) { CommonNotice?.Invoke(0x2e7); return; }
        if (UploadBlocked()) return;
        if (!WeddingEnabled()) return;
        if (DialogOpen(UploadDialogId)) return;
        CloseDialog?.Invoke(EquipDialogId);
        CloseDialog?.Invoke(0x4e70);
        var user = User();
        var ctrl = new UgcUploadCtrl { Kind = WeddingProfileKind, User = user, Dialog = UploadDialogId };
        ctrl.Viewer = new WeddingProfileUploadViewer(this, user);
        Current = ctrl;
        ToggleDialog?.Invoke(UploadDialogId);
    }

    /// <summary>
    /// OpenGuildMarkUpload (@0x14187ffe0, ugcmanager_4.cpp:802; the guild window's "OnChangeMark"): mode 1 gives notice
    /// 0x2e7; a blocked action 8 stops with its notice; OpenExclusiveUploadDialog(0x4e56); no guild stops. Then the upload: a
    /// guild mark viewer for the guild, kind 6, the dialog 0x4e56, toggled open. SetKind(6) (CUgcUploadCtrl::Clear) takes
    /// the user from the logged in globals.
    /// </summary>
    public void OpenGuildMarkUpload()
    {
        if (Mode() == 1) { CommonNotice?.Invoke(0x2e7); return; }
        if (GuildMarkBlocked()) return;
        if (DialogOpen(UploadDialogId)) return;
        CloseDialog?.Invoke(EquipDialogId);
        CloseDialog?.Invoke(0x4e70);
        long guildId = GuildId();
        if (guildId == 0) return;
        var ctrl = new UgcUploadCtrl { Kind = GuildMarkKind, User = User(), Dialog = UploadDialogId };
        ctrl.Viewer = new GuildMarkUploadViewer(this, guildId);
        Current = ctrl;
        ToggleDialog?.Invoke(UploadDialogId);
    }

    /// <summary>FUN_14088db30 / FUN_14088db90 (ugccubecategorytable.cpp:477): the kinds the game server takes first (1, 2,
    /// 3, 6, 7, 8, 9).</summary>
    public static bool ServerFirst(int kind) => kind is 1 or 2 or 3 or 6 or 7 or 8 or 9;

    /// <summary>
    /// OpenEquipUpload (@0x14187f3d0, ugcmanager_4.cpp:632): OpenExclusiveUploadDialog(0x4e69) (a dialog that is up refuses;
    /// else 0x4e56 and 0x4e70 close), then <see cref="BeginUpload"/>.
    /// </summary>
    public bool OpenEquipUpload()
    {
        if (DialogOpen(EquipDialogId)) return false;
        CloseDialog?.Invoke(UploadDialogId);
        CloseDialog?.Invoke(0x4e70);
        return BeginUpload();
    }

    /// <summary>
    /// BeginUpload (@0x14187f410, ugcmanager_4.cpp:642): a blocked upload stops (its notice is the host's); mode 1 gives
    /// notice 0x2e7; else a new upload of kind 0 for dialog 0x4e69 becomes the current one.
    /// </summary>
    public bool BeginUpload()
    {
        if (UploadBlocked()) return false;
        if (Mode() == 1) { CommonNotice?.Invoke(0x2e7); return false; }
        Current = new UgcUploadCtrl { Kind = 0, Dialog = EquipDialogId, User = User() };
        return true;
    }

    /// <summary>SetCurrentUpload (the blueprint dialog's own upload becomes the current one, or null clears it).</summary>
    public void SetCurrentUpload(UgcUploadCtrl ctrl) => Current = ctrl;

    /// <summary>
    /// ShowUploadInDialog (@0x141880490): no upload gives false; mode 1 notice 0x2e7 and false; the feature 0xe9 off false;
    /// RequestCloseDialog(0x4e56); OpenExclusiveUploadDialog(0x4e56) (a dialog that is still up refuses, else 0x4e69 and
    /// 0x4e70 close). Then the upload becomes the current one for dialog 0x4e56, toggled open.
    /// </summary>
    public bool ShowUploadInDialog(UgcUploadCtrl ctrl)
    {
        if (ctrl == null) return false;
        if (Mode() == 1) { CommonNotice?.Invoke(0x2e7); return false; }
        if (!BlueprintFeatureOn()) return false;
        CloseDialog?.Invoke(UploadDialogId);
        if (DialogOpen(UploadDialogId)) return false;
        CloseDialog?.Invoke(EquipDialogId);
        CloseDialog?.Invoke(0x4e70);
        Current = ctrl;
        ctrl.Dialog = UploadDialogId;
        ToggleDialog?.Invoke(UploadDialogId);
        return true;
    }

    // ---- the folder -------------------------------------------------------------------------------------------------

    /// <summary>FUN_141026920(kind) (stringidinterface.cpp:250-272): the kind's image folder.</summary>
    public static string FolderOf(int kind) => kind switch
    {
        1 => @".\Custom\Equip", 2 => @".\Custom\Cube", 6 => @".\Custom\Guild", 8 => @".\Custom\Guild\Poster",
        WeddingProfileKind => WeddingProfileFolder,
        _ => ImageFolder,
    };

    public int FileCount => files.Count;

    /// <summary>GetUploadFile(i): null out of range.</summary>
    public UgcUploadFile GetFile(int i) => i >= 0 && i < files.Count ? files[i] : null;

    /// <summary>
    /// RefreshLocalFiles(kind) @0x141889ce0: the folder scanned; at UGCImgFileCountCheck files or more the box 0x2e3; a
    /// list that is not the cached one (FUN_14188c020: the count, and each index's name and write time) deletes every
    /// thumbnail and replaces it.
    /// </summary>
    public void RefreshLocalFiles(int kind)
    {
        var scan = Scan(FolderOf(kind));
        if (scan.Count >= Tables.UGCImgFileCountCheck) Box?.Invoke(0x2e3, null, "");
        if (SameFiles(scan)) return;
        Files.DeleteFiles(ThumbnailFolder);
        files.Clear();
        files.AddRange(scan);
    }

    bool SameFiles(List<UgcUploadFile> scan)
    {
        if (scan.Count != files.Count) return false;
        for (int i = 0; i < scan.Count; i++)
            if (scan[i].Name != files[i].Name || scan[i].WriteTime != files[i].WriteTime) return false;
        return true;
    }

    /// <summary>
    /// FUN_14188d380: the folder's files (no directories) whose lowercased extension is .dds, .png or .jpg and whose image
    /// reads at no more than UGCImgUploadSizeLimit each way, sorted by FUN_141890240: the newest created first, equal
    /// times by name (ordinal).
    /// </summary>
    List<UgcUploadFile> Scan(string folder)
    {
        int limit = Tables.UGCImgUploadSizeLimit;
        var list = new List<UgcUploadFile>();
        foreach (var e in Files.List(folder))
        {
            if (e.IsDirectory || e.Name == "." || e.Name == "..") continue;
            int dot = e.Name.LastIndexOf('.');
            string ext = dot >= 0 ? e.Name[dot..].ToLowerInvariant() : "";
            if (Array.IndexOf(Extensions, ext) < 0) continue;
            string path = folder + "\\" + e.Name;
            if (Files.ImageSize(path) is not { } size || size.Width > limit || size.Height > limit) continue;
            var f = new UgcUploadFile();
            f.Set(path, e.Name, e.WriteTime, e.CreateTime);
            list.Add(f);
        }
        list.Sort((a, b) => a.CreateTime != b.CreateTime ? b.CreateTime.CompareTo(a.CreateTime) : string.CompareOrdinal(a.Name, b.Name));
        return list;
    }

    /// <summary>
    /// FUN_141889e20(count, start): the rows of the files from <paramref name="start"/>, each thumbnail made when it is not
    /// on disk: fileName, tooltip (FormatStringId(0x2ec, name)) and imgPath (the thumbnail's url).
    /// </summary>
    public List<Dictionary<string, object>> Rows(int count, int start)
    {
        var rows = new List<Dictionary<string, object>>();
        for (int i = start; i < start + count && i < files.Count; i++)
        {
            if (i < 0) continue;
            var f = files[i];
            if (!Files.Exists(f.ThumbnailDir)) ConvertIconFile(f.Path);
            rows.Add(new Dictionary<string, object>
            {
                ["fileName"] = f.Name,
                ["tooltip"] = Ms2.Quest.ClientFormat.Format(MessageBoxData.Common(0x2ec), f.Name),
                ["imgPath"] = f.ThumbnailPath,
            });
        }
        return rows;
    }

    /// <summary>ConvertIconFile (ugcmanager_1.cpp:888): 0x17 for an empty path, 0x18 for a missing file, else
    /// ConvertThumbnail's result, into FUN_14102a5d0's Custom\Thumbnail\&lt;title&gt;.png (107 x 107).</summary>
    public int ConvertIconFile(string path)
    {
        if (string.IsNullOrEmpty(path)) return 0x17;
        if (!Files.Exists(path)) return 0x18;
        var f = new UgcUploadFile();
        f.Set(path, "", 0, 0);
        return Files.MakeThumbnail(path, ThumbnailFolder + "\\" + f.Title + ".png", ThumbnailSize);
    }

    /// <summary>SaveUgcThumbnailImage (ugcmanager_1.cpp:914): 0xc without the local player; else the rect written as
    /// ImageFolder\cmr_&lt;time&gt;.png (0x16 when it is not) and its icon made (ConvertIconFile's code when that fails). The result
    /// and the file name (null on failure).</summary>
    public (int Result, string Name) SaveUgcThumbnailImage(int left, int top, int right, int bottom)
    {
        if (!HasLocalPlayer()) return (0xc, null);
        string name = UgcCameraDialogController.SnapshotName(Now());
        string path = ImageFolder + "\\" + name;
        if (!SaveBuffer(path, left, top, right, bottom)) return (0x16, null);
        int r = ConvertIconFile(path);
        return r != 0 ? (r, null) : (0, name);
    }

    // ---- the dialog's calls -----------------------------------------------------------------------------------------

    /// <summary>DoesFileExistByIndex: _waccess on the file's path.</summary>
    public bool FileExists(int i) => GetFile(i) is { } f && Files.Exists(f.Path);

    /// <summary>IsCurrentUploadFile(i): the file is on disk and is the upload's file.</summary>
    public bool IsCurrentUploadFile(int i) => GetFile(i) is { } f && Files.Exists(f.Path) && Current?.File == f;

    /// <summary>HasViewerContent (:985): the viewer's vfunc_2.</summary>
    public bool HasViewerContent() => Current?.Viewer?.HasContent ?? false;

    /// <summary>FUN_141881800(kind, i) -> FUN_141881650: the file, the upload and its kind must match; the viewer's
    /// preview of the file.</summary>
    public bool Preview(int kind, int i)
    {
        var f = GetFile(i);
        var ctrl = Current;
        if (f == null || ctrl == null || ctrl.Kind != kind || ctrl.Viewer == null) return false;
        return ctrl.Viewer.Preview(f);
    }

    /// <summary>OpenUploadFolder: explorer on the kind's folder.</summary>
    public void OpenUploadFolder(int kind) => Files.OpenFolder(FolderOf(kind));

    /// <summary>OpenFileInPaint(i, notice) (@0x141882a70, ugcmanager_4.cpp:1358): no file gives false; not .png or .jpg gives
    /// notice 0x2de and false (when <paramref name="notice"/>), else mspaint on the file and true.</summary>
    public bool OpenFileInPaint(int i, bool notice = true)
    {
        if (GetFile(i) is not { } f) return false;
        string ext = f.Ext.ToLowerInvariant();
        if (notice && ext != ".png" && ext != ".jpg") { CommonNotice?.Invoke(0x2de); return false; }
        Files.OpenInEditor(f.Path);
        return true;
    }

    /// <summary>
    /// AddImage (FUN_1418810c0, :1002): kind 0 gives the "select a design" box; the open-file dialog's pick, read as an
    /// image, at no more than UGCImgUploadSizeLimit each way (else box 0x2ea with the limit), copied into the kind's
    /// folder unless a file of the name is there (box 0x2e9). <paramref name="done"/> gets true when it was added.
    /// </summary>
    public void AddImage(string dir, string filter, Action<bool> done)
    {
        var ctrl = Current;
        if (ctrl == null) { done(false); return; }
        if (ctrl.Kind == 0) { TextBox?.Invoke(MessageBoxData.CommonByKey?.Invoke("s_msg_ugc_fail_select_design") ?? ""); done(false); return; }
        int kind = ctrl.Kind;
        Files.PickImage(dir, filter, src =>
        {
            if (string.IsNullOrEmpty(src) || !Files.Exists(src)) { done(false); return; }
            if (Files.ImageSize(src) is not { } size) { done(false); return; }
            int limit = Tables.UGCImgUploadSizeLimit;
            if (size.Width > limit || size.Height > limit)
            {
                TextBox?.Invoke(Ms2.Quest.ClientFormat.Format(MessageBoxData.Common(0x2ea), limit, limit));
                done(false); return;
            }
            var f = new UgcUploadFile();
            f.Set(src, "", 0, 0);
            if (!Files.Copy(src, FolderOf(kind) + "\\" + f.Title + f.Ext)) { Box?.Invoke(0x2e9, null, ""); done(false); return; }
            done(true);
        });
    }

    // ---- the upload -------------------------------------------------------------------------------------------------

    /// <summary>
    /// StartUpload (FUN_141882020, :1162): no upload 0xd, no file 0xb, no local player 0xc, locked already 4.
    /// <list type="bullet">
    /// <item>A kind the game server takes first (<see cref="ServerFirst"/>): a blocked upload 0x7a, else SendUGCMode1 and 0,
    /// with no result shown; the server's mode 2 answer goes to <see cref="OnUploadAccepted"/>. Only the guild mark's viewer
    /// writes its proxy here; STILL-OPEN: the other server-first kinds' viewers (they keep PrepareUpload's 0xd).</item>
    /// <item>Else: uid 0, name "", type 1; a blocked upload 0x7a; PrepareUpload's error; then UploadPendingUgc. A nonzero
    /// result goes to ShowUploadResult now; the post's own answers go to <see cref="OnUploaded"/>. (The client's
    /// ShowUploadResult(0) after its synchronous upload finds the upload already cleared.)</item>
    /// </list>
    /// The client's server-first 0x7a returns with the upload still locked, so no later upload starts until the dialog's
    /// unlock; here it goes to ShowUploadResult, which unlocks.
    /// </summary>
    public int StartUpload()
    {
        // the client's post is synchronous, so nothing can start while it is out; here an upload agreed again before the
        // answer would take ShowUploadResult(4)'s unlock and drop the answer: it is refused with no result shown
        if (posting) return 4;
        var ctrl = Current;
        int r;
        if (ctrl == null) r = 0xd;
        else if (ctrl.File == null) r = 0xb;
        else if (!HasLocalPlayer()) r = 0xc;
        else if (Locked) r = 4;
        else
        {
            Locked = true;
            if (ServerFirst(ctrl.Kind) && ctrl.Viewer is GuildMarkUploadViewer)
            {
                if (UploadBlocked()) r = 0x7a;
                else { SendUpload?.Invoke(ctrl); return 0; }
                ShowUploadResult(r);
                return r;
            }
            ctrl.Uid = 0; ctrl.Name = ""; ctrl.UploadType = 1;
            r = UploadBlocked() ? 0x7a : ctrl.PrepareUpload();
            if (r == 0) UploadPending();
        }
        if (r != 0) ShowUploadResult(r);
        return r;
    }

    /// <summary>
    /// UploadPendingUgc (soapclient.cpp:99): no upload 0xd; no file to post 0xf; a file that does not open is
    /// Exception("file.Open"), whose code is 0; empty or 1 MB and more 0xd2; outside SOAP mode 2 1. The post's answer text
    /// is the result and the posted file is deleted; the error is 0 whatever code the answer had. Then FUN_141882d80.
    /// </summary>
    void UploadPending()
    {
        var ctrl = Current;
        if (ctrl == null) { OnUploaded(null, 0xd, ""); return; }
        string path = ctrl.Result;
        if (path.Length == 0) { OnUploaded(ctrl, 0xf, ""); return; }
        void ContinueWithBytes(byte[] data)
        {
            if (ctrl != Current) { posting = false; return; }
            if (data == null) { posting = false; OnUploaded(ctrl, 0, ""); return; }
            if (data.Length == 0 || data.Length >= 0x100000) { posting = false; OnUploaded(ctrl, 0xd2, ""); return; }
            var u = ctrl.User;
            var body = ProfileImages.UploadBody(u.Type, ctrl.Kind, u.AccountId, u.CharacterId, ctrl.Uid, ctrl.Viewer?.Value ?? 0, data);
            data = null;    // drop source file buffer before posting
            posting = true;
            bool sent = Post(body, text =>
            {
                posting = false;
                Files.Delete(path);
                OnUploaded(ctrl, 0, text ?? "");
            });
            body = null;    // caller no longer retains upload body
            if (!sent) { posting = false; OnUploaded(ctrl, 1, ""); }
        }
        if (ReadFileAsync != null)
        {
            posting = true;
            ReadFileAsync(path, ContinueWithBytes);
        }
        else
        {
            ContinueWithBytes(Files.Read(path));
        }
    }

    /// <summary>
    /// OnUploadAccepted (@0x14188dd70; OnUgc mode 2): no upload 0xd; another kind 0x5b; else the uid and name, type 1,
    /// PrepareUpload(uid) and UploadPendingUgc. OnUgc shows a nonzero result (ShowUploadResult); the post's own answers go
    /// to <see cref="OnUploaded"/>. Returns the result.
    /// </summary>
    public int OnUploadAccepted(int kind, long uid, string name)
    {
        var ctrl = Current;
        int r;
        if (ctrl == null) r = 0xd;
        else if (ctrl.Kind != kind) r = 0x5b;
        else
        {
            ctrl.Uid = uid; ctrl.Name = name ?? ""; ctrl.UploadType = 1;
            r = ctrl.PrepareUpload();
            if (r == 0) { UploadPending(); return 0; }
        }
        ShowUploadResult(r);
        return r;
    }

    /// <summary>
    /// OnUgc mode 4: CheckUploadResponse (@0x14188e0d0): no upload 0xd, another kind 0x5b, another uid 0x5c, shown by
    /// ShowUploadResult; else FUN_141883860(path): with a local player, the viewers' downloads (the guild mark viewer's
    /// vfunc_8 is the base's 0, so none), then unlock and clear. Returns the check's result.
    /// </summary>
    public int OnUploadPath(int kind, long uid, string path)
    {
        var ctrl = Current;
        int r = ctrl == null ? 0xd : ctrl.Kind != kind ? 0x5b : ctrl.Uid != uid ? 0x5c : 0;
        if (r != 0) { ShowUploadResult(r); return r; }
        if (!HasLocalPlayer()) return 0;
        Unlock();
        return 0;
    }

    /// <summary>
    /// FUN_141882d80 (:1387): only for the current upload with a viewer. The answer text is m_upload's path;
    /// ShowUploadResult. A finished profile upload sends the key in the field (SendUGCMode11) or hands it to the lobby's
    /// character list, then unlocks and clears; a finished server-first upload (FUN_14088db90) is confirmed with
    /// SendUGCMode3 and stays locked for the mode 4 answer; a failed one sends SendUGCMode0.
    /// </summary>
    public void OnUploaded(UgcUploadCtrl ctrl, int n, string text)
    {
        if (ctrl == null || ctrl != Current || ctrl.Viewer == null) return;
        ctrl.Path = text;
        ShowUploadResult(n);
        if (n != 0) { SendUploadFailed?.Invoke(); return; }
        if (ServerFirst(ctrl.Kind)) { SendConfirm?.Invoke(ctrl); return; }
        if (ctrl.Kind == WeddingProfileKind)
        {
            // FUN_141882d80 (ugcmanager_4.cpp:1421-1426): SendUGCMode12(strPath), UnlockUpload, ClearCurrentUpload
            SendWeddingProfileKey?.Invoke(text);
            Unlock();
            return;
        }
        if (ctrl.Kind != ProfileKind) return;
        if (InField() && HasLocalPlayer()) SendProfileKey?.Invoke(text);
        else LobbyProfile?.Invoke(ctrl.User.CharacterId, text);
        Unlock();
    }

    /// <summary>
    /// ShowUploadResult @0x1418826a0 (ugcmanager_4.cpp:1302-1325): by the upload's dialog, the open upload dialog's
    /// OnUploadResult(n) (0x4e56) or the open item design dialog's OnMakeResult(n) (0x4e69); a nonzero result restores the
    /// viewer, unlocks and clears. STILL-OPEN: 0x7a's block notice; the banner dialog (0x4e70) is not ported.
    /// </summary>
    public void ShowUploadResult(int n)
    {
        if (Current == null) return;
        if (Current.Dialog == UploadDialogId) { if (DialogOpen(UploadDialogId)) UploadDialog()?.OnUploadResult(n); }
        else if (Current.Dialog == EquipDialogId) { if (DialogOpen(EquipDialogId)) ItemEditDialog()?.OnMakeResult(n); }
        if (n != 0 && Current != null)
        {
            Current.Viewer?.Restore();
            Unlock();
        }
    }

    /// <summary>UnlockUpload and ClearCurrentUpload.</summary>
    void Unlock() { Locked = false; Current = null; }

    /// <summary>
    /// OnUploadResult(dialog) @0x141880ec0 (:960), as the upload dialog closes: FUN_1418a3af0 restores the viewer when the
    /// upload is of that dialog and not of type 3; with no prepared upload out (type 0) it unlocks and clears.
    /// </summary>
    public void OnUploadResult(int dialog)
    {
        var ctrl = Current;
        if (ctrl == null) return;
        if (ctrl.Dialog == dialog && ctrl.Viewer != null && ctrl.UploadType != 3) ctrl.Viewer.Restore();
        if (ctrl.UploadType == 0) Unlock();
    }

    /// <summary>GetUploadResultMessage (:594): "" for 0 and 0x7a, else BlockFormat(0x461, n).</summary>
    public static string ResultMessage(int n) =>
        n == 0 || n == 0x7a ? "" : Ms2.Quest.ClientFormat.Format(MessageBoxData.Common(0x461), n);

    /// <summary>SetInitialized (@0x14187f1f0).</summary>
    public void SetInitialized() => initialized = true;

    /// <summary>
    /// Update (@0x14187f1c0), each frame: FUN_14188bbb0. m_bInit cleared, the upload's RefreshPreview (@0x1418a38a0): with
    /// its dialog up, the viewer's refresh mark, and a picked file whose write time moved gets a new thumbnail, a new
    /// preview and the dialog's thumbnail update (UIUGCEventDispatcher vfunc_4 -> m_18c). Set m_bInit closes the dialog.
    /// The downloads (FUN_14188bce0) run in <see cref="ProfileImages"/>.
    /// </summary>
    public void Update()
    {
        initialized = false;
        var ctrl = Current;
        if (ctrl == null || !DialogOpen(ctrl.Dialog)) return;
        if (ctrl.Viewer != null)
        {
            ctrl.Viewer.MarkRefreshed();
            if (ctrl.File != null && ctrl.File.Refresh(Files))
            {
                ConvertIconFile(ctrl.File.Path);
                ctrl.Viewer.Preview(ctrl.File);
                UploadDialog()?.ThumbnailChanged(ctrl.Dialog);
            }
        }
        if (initialized && DialogOpen(ctrl.Dialog)) CloseDialog?.Invoke(ctrl.Dialog);
    }
}

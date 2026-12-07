using Godot;
using Ms2.Ui.Hud;

namespace Ms2Godot.Net;

/// <summary>
/// The files behind <see cref="UgcManager"/>: the client's Custom folders next to the exe are user://ugc/ here
/// (".\Custom\Image" is user://ugc/image/, ".\Custom\Thumbnail" user://ugc/thumbnail/; Custom\Download\Profile stays
/// <see cref="ProfileImageService.Dir"/>). Any other path (the Open File dialog's pick) is the file system's.
/// </summary>
public sealed class UgcFileService : IUgcFiles
{
    readonly Node host;

    /// <param name="host">The node the Open File dialog is added under.</param>
    public UgcFileService(Node host) { this.host = host; }

    /// <summary>The user:// path of a client path under ".\Custom", else the path as it is; a <paramref name="folder"/>
    /// path is all folder names. A Custom path that would leave the folder is "" (<see cref="Ms2.Ui.UgcPaths.Local"/>).</summary>
    public static string Local(string path, bool folder = false) => Ms2.Ui.UgcPaths.Local(path, folder);

    /// <summary>The file system path of a client path; "" for a refused one, which every file call here treats as no file. A
    /// path under ".\Custom" is "" too when a link inside the folder would lead it elsewhere (<see cref="GlobalUnderRoot"/>).</summary>
    public static string Global(string path, bool folder = false)
    {
        var l = Local(path, folder);
        if (l.Length == 0) return "";
        if (l.StartsWith(Ms2.Ui.UgcPaths.Root, StringComparison.Ordinal)) return InRoot(l);
        return l.StartsWith("user://", StringComparison.Ordinal) || l.StartsWith("res://", StringComparison.Ordinal) ? ProjectSettings.GlobalizePath(l) : l;
    }

    /// <summary>The file system path of a client path under ".\Custom" (the files this service writes, deletes or hands to
    /// the shell); "" for any other path, a refused one, or one that a symbolic link or junction inside the folder would
    /// lead elsewhere (<see cref="Ms2.Ui.UgcPaths.ResolveUnder"/>).</summary>
    public static string GlobalUnderRoot(string path, bool folder = false)
    {
        var l = Local(path, folder);
        return l.StartsWith(Ms2.Ui.UgcPaths.Root, StringComparison.Ordinal) ? InRoot(l) : "";
    }

    static string InRoot(string local) =>
        Ms2.Ui.UgcPaths.ResolveUnder(ProjectSettings.GlobalizePath(Ms2.Ui.UgcPaths.Root), ProjectSettings.GlobalizePath(local)) ?? "";

    public IEnumerable<UgcFileEntry> List(string folder)
    {
        string g = Global(folder, true);
        if (g.Length == 0) yield break;
        var dir = new System.IO.DirectoryInfo(g);
        if (!dir.Exists) yield break;
        foreach (var e in dir.EnumerateFileSystemInfos())
            yield return new UgcFileEntry(e.Name, e.LastWriteTimeUtc.ToFileTimeUtc(), e.CreationTimeUtc.ToFileTimeUtc(),
                (e.Attributes & System.IO.FileAttributes.Directory) != 0);
    }

    public bool Exists(string path) => Global(path) is { Length: > 0 } g && (System.IO.File.Exists(g) || System.IO.Directory.Exists(g));

    public long? WriteTime(string path)
    {
        string g = Global(path);
        if (g.Length == 0) return null;
        var f = new System.IO.FileInfo(g);
        return f.Exists ? f.LastWriteTimeUtc.ToFileTimeUtc() : null;
    }

    public (int Width, int Height)? ImageSize(string path)
    {
        try
        {
            string g = Global(path);
            if (g.Length == 0) return null;
            using var s = System.IO.File.OpenRead(g);
            return UgcImageInfo.Size(s);
        }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// ConvertThumbnail: LoadFile's 0x3d when the image does not read, the old thumbnail deleted, scaled to size x size
    /// (CopySurfaces' D3DX_DEFAULT filter, a triangle filter: here the trilinear resize, which averages through the
    /// mipmaps), Save's 0x49 when the PNG is not written.
    /// </summary>
    public int MakeThumbnail(string src, string dst, int size)
    {
        string from = Global(src), to = GlobalUnderRoot(dst);
        if (from.Length == 0) return 0x3d;
        if (to.Length == 0) return 0x49;
        if (!Decodable(from)) return 0x3d;
        using var img = Image.LoadFromFile(from);
        if (img == null || img.IsEmpty()) return 0x3d;
        if (System.IO.File.Exists(to)) System.IO.File.Delete(to);
        if (img.IsCompressed() && img.Decompress() != Error.Ok) return 0x3f;
        img.Convert(Image.Format.Rgba8);
        img.Resize(size, size, Image.Interpolation.Trilinear);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)!);
        return img.SavePng(to) == Error.Ok ? 0 : 0x49;
    }

    public void DeleteFiles(string folder)
    {
        string g = GlobalUnderRoot(folder, true);
        if (g.Length == 0) return;
        var dir = new System.IO.DirectoryInfo(g);
        if (!dir.Exists) return;
        foreach (var f in dir.EnumerateFiles()) f.Delete();
    }

    public bool Copy(string src, string dst)
    {
        string from = Global(src), to = GlobalUnderRoot(dst);
        if (from.Length == 0 || to.Length == 0 || System.IO.File.Exists(to)) return false;
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(to)!);
            System.IO.File.Copy(from, to, false);
            return true;
        }
        catch (Exception) { return false; }
    }

    public byte[] Read(string path)
    {
        try { return Global(path) is { Length: > 0 } g ? System.IO.File.ReadAllBytes(g) : null; }
        catch (Exception) { return null; }
    }

    public void Delete(string path)
    {
        try { if (GlobalUnderRoot(path) is { Length: > 0 } g) System.IO.File.Delete(g); }
        catch (Exception) { }
    }

    /// <summary>explorer on the folder: the system's file manager (the folder made first, as explorer opens a missing one
    /// at its default). Only a folder under ".\Custom" (<see cref="GlobalUnderRoot"/>): nothing else is handed to the shell.</summary>
    public void OpenFolder(string folder)
    {
        string g = GlobalUnderRoot(folder, true);
        if (g.Length == 0) return;
        System.IO.Directory.CreateDirectory(g);
        OS.ShellOpen(g);
    }

    /// <summary>mspaint on the file: the system's default program for it. Only an image file under ".\Custom" (the upload
    /// list's, <see cref="GlobalUnderRoot"/>): the client starts mspaint, which only opens pictures, where the system's
    /// default program for another kind of file could run it. Nothing else is handed to the shell.</summary>
    public void OpenInEditor(string path)
    {
        string g = GlobalUnderRoot(path);
        if (g.Length == 0 || !EditorImage(g) || !System.IO.File.Exists(g)) return;
        OS.ShellOpen(g);
    }

    /// <summary>The image kinds <see cref="OpenInEditor"/> hands to the shell (the ones mspaint opens that the upload list holds).</summary>
    public static bool EditorImage(string path) =>
        System.IO.Path.GetExtension(path).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".dds" or ".bmp";

    /// <summary>
    /// FUN_141b6e360: an Open File dialog in the client's folder (".\" is user://) for the filter's extensions; the pick's
    /// file system path, or "" when it is cancelled.
    /// </summary>
    public void PickImage(string dir, string filter, Action<string> picked) =>
        PickFile(host, dir, "*.dds, *.png, *.jpg ; " + filter, false, picked);

    /// <summary>
    /// FUN_141b6e360 (open) or FUN_141b6e6f0 (save, the overwrite asked) (util.cpp): a file dialog under <paramref name="host"/> in
    /// the client folder <paramref name="dir"/> with one Godot filter; the pick's file system path, or "" when it is cancelled.
    /// </summary>
    public static void PickFile(Node host, string dir, string filter, bool save, Action<string> picked)
    {
        var d = new FileDialog
        {
            FileMode = save ? FileDialog.FileModeEnum.SaveFile : FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = false,
            CurrentDir = ProjectSettings.GlobalizePath(dir == "./" || dir == ".\\" ? "user://" : Local(dir, true)),
            Filters = new[] { filter },
        };
        bool done = false;
        void Answer(string path)
        {
            if (done) return;
            done = true;
            d.QueueFree();
            picked(path);
        }
        d.FileSelected += p => Answer(p);
        d.Canceled += () => Answer("");
        host.AddChild(d);
        d.PopupCentered(new Vector2I(720, 480));
    }

    // ---- the movies' images ------------------------------------------------------------------------------------------

    /// <summary>The largest Custom image decoded, each way (the upload list keeps UGCImgUploadSizeLimit, 1024 by default;
    /// the thumbnails are 107): a header that claims more is not decoded.</summary>
    public const int MaxImageSide = 4096;

    /// <summary>The movies' Custom textures kept: the ones used longest ago go first, and one pushed out, read again or
    /// gone from disk has its wrapper disposed (a movie still showing it holds the engine texture itself).</summary>
    static readonly Ms2.Ui.LruCache<string, (long Write, ImageTexture Texture)> textures = new(64, StringComparer.Ordinal, c => c.Texture?.Dispose());

    /// <summary>An image file whose header reads (PNG, DDS, JPEG) at no more than <see cref="MaxImageSide"/> each way.</summary>
    static bool Decodable(string global)
    {
        try
        {
            using var s = System.IO.File.OpenRead(global);
            return UgcImageInfo.Decodable(s, MaxImageSide) != UgcImageInfo.Kind.None;
        }
        catch (Exception) { return false; }
    }

    /// <summary>
    /// The texture of a movie url's path under Custom (the thumbnails "./Custom/Thumbnail/&lt;title&gt;.png"), null for any
    /// other path or a missing file. A file rewritten since (a thumbnail made again for a changed image) is read again.
    /// </summary>
    public static Texture2D TextureOfPath(string path)
    {
        string l = Local(path);
        string g = GlobalUnderRoot(path);
        if (g.Length == 0) return null;
        var f = new System.IO.FileInfo(g);
        if (!f.Exists) { textures.Remove(l); return null; }
        long write = f.LastWriteTimeUtc.Ticks;
        if (textures.TryGetValue(l, out var c) && c.Write == write) return c.Texture;
        if (!Decodable(g)) return null;
        using var img = Image.LoadFromFile(g);
        if (img == null || img.IsEmpty()) return null;
        var t = ImageTexture.CreateFromImage(img);
        textures.Set(l, (write, t));
        return t;
    }
}

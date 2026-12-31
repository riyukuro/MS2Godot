using System.ComponentModel;
using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;

namespace Ms2.Formats.Update;

/// <summary>
/// Unpacks a release archive into an empty folder: the Windows .zip here, the Linux .tar.xz through the system's own xz (its output is
/// read as it comes; no file is made for it). Only plain files are taken, each under a name <see cref="PackageNames"/> lets through and
/// below the archive's one folder, up to the counts and sizes of <see cref="PackageList"/>. Then the folder has to be what the package's
/// own list says, file by file as read back from the disk: nothing missing, nothing more.
/// </summary>
public static class PackageArchive
{
    public const string Xz = "xz";

    /// <summary>The system's xz, null when it has none.</summary>
    public static string FindXz(string path = null)
    {
        foreach (string dir in (path ?? Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Concat(["/usr/bin", "/bin"]))
            if (Path.IsPathRooted(dir) && File.Exists(Path.Combine(dir, Xz))) return Path.Combine(dir, Xz);
        return null;
    }

    /// <summary>Unpacks and checks. <paramref name="done"/> hears the bytes written. Throws <see cref="InvalidDataException"/> for an archive
    /// that is not a package of ours, <see cref="IOException"/> when the disk does not take it.</summary>
    public static PackageList Unpack(string archive, string into, Action<long> done = null, CancellationToken stop = default)
    {
        if (Directory.Exists(into)) throw new IOException("the folder for the new version is there already");
        Directory.CreateDirectory(into);
        var target = new Target(into, done, stop);
        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var zip = ZipFile.OpenRead(archive);
            foreach (var e in zip.Entries)
            {
                // the upper half holds a Unix mode when the archive was made there: a link is one
                int kind = (e.ExternalAttributes >> 16) & 0xF000;
                if (kind is not (0 or 0x8000 or 0x4000)) throw new InvalidDataException("an entry that is no file");
                if (e.FullName.EndsWith('/')) { target.Folder(e.FullName); continue; }
                using var s = e.Open();
                target.Write(e.FullName, s, e.Length);
            }
        }
        else Tar(archive, target, stop);

        var list = PackageList.Read(into) ?? throw new InvalidDataException("no list of files");
        foreach (var f in list.Files)
        {
            if (!target.Names.Contains(f.Path) || !PackageList.Holds(into, f, stop)) throw new InvalidDataException("not as listed: " + f.Path);
            if (f.Program && !OperatingSystem.IsWindows())
                File.SetUnixFileMode(PackageNames.In(into, f.Path), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
        if (target.Names.Count != list.Files.Count + 1) throw new InvalidDataException("files that are not listed");
        return list;
    }

    static void Tar(string archive, Target target, CancellationToken stop)
    {
        var start = new ProcessStartInfo(FindXz() ?? throw new FileNotFoundException("no xz")) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in new[] { "--decompress", "--stdout", "--quiet", "--", archive }) start.ArgumentList.Add(a);
        start.Environment.Remove("XZ_OPT");
        start.Environment.Remove("XZ_DEFAULTS");
        Process started = null;
        Options.HeldThreads.WhileFree(() => started = Process.Start(start));
        using var xz = started ?? throw new FileNotFoundException("no xz");
        xz.ErrorDataReceived += (_, _) => { };
        xz.BeginErrorReadLine();
        try
        {
            using (var tar = new TarReader(xz.StandardOutput.BaseStream, leaveOpen: true))
                while (tar.GetNextEntry() is { } e)
                {
                    stop.ThrowIfCancellationRequested();
                    if (e.EntryType == TarEntryType.Directory) { target.Folder(e.Name); continue; }
                    if (e.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) throw new InvalidDataException("an entry that is no file");
                    target.Write(e.Name, e.DataStream ?? Stream.Null, e.Length);
                }
            // the end of the archive is blank blocks: read out, so that xz ends by itself and can say whether all was well
            var rest = new byte[1 << 16];
            long more = 0;
            for (int n; (n = xz.StandardOutput.BaseStream.Read(rest)) > 0;) if ((more += n) > 1 << 20) throw new InvalidDataException("more behind the archive's end");
            if (!xz.WaitForExit(10_000) || xz.ExitCode != 0) throw new InvalidDataException("xz could not read the archive");
        }
        finally
        {
            try { if (!xz.HasExited) xz.Kill(); } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
        }
    }

    sealed class Target(string into, Action<long> done, CancellationToken stop)
    {
        public readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase);
        readonly byte[] buffer = new byte[1 << 18];
        string top;
        long bytes;
        int folders;

        /// <summary>The name below the archive's own folder, checked.</summary>
        string Name(string entry)
        {
            int cut = entry.IndexOf('/');
            if (cut <= 0) throw new InvalidDataException("an entry outside the package's folder");
            if (PackageNames.Problem(entry[..cut]) != null || (top ??= entry[..cut]) != entry[..cut]) throw new InvalidDataException("more than one folder");
            string name = entry[(cut + 1)..];
            if (name != "" && PackageNames.Problem(name) is { } wrong) throw new InvalidDataException("name in a package: " + wrong);
            return name;
        }

        /// <summary>A folder's own entry: only its name is looked at, files bring their folders along.</summary>
        public void Folder(string entry)
        {
            if (++folders > PackageList.MostFiles) throw new InvalidDataException("too many files");
            string name = entry.TrimEnd('/');
            Name(name.Contains('/') ? name : name + "/");
        }

        public void Write(string entry, Stream from, long size)
        {
            stop.ThrowIfCancellationRequested();
            string name = Name(entry);
            if (name == "" || !Names.Add(name)) throw new InvalidDataException("a name twice");
            if (Names.Count > PackageList.MostFiles) throw new InvalidDataException("too many files");
            string path = PackageNames.In(into, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var to = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 0);
            long own = 0;
            for (int n; (n = from.Read(buffer)) > 0; own += n)
            {
                stop.ThrowIfCancellationRequested();
                if ((bytes += n) > PackageList.MostBytes || own + n > size) throw new InvalidDataException("larger than it says");     // before it is written
                to.Write(buffer, 0, n);
                done?.Invoke(bytes);
            }
            if (own != size) throw new InvalidDataException("shorter than it says");
            to.Flush(true);
        }
    }
}

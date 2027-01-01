using System.Buffers.Binary;
using System.Security.Cryptography;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;

namespace Ms2.Ui.Launch;

/// <summary>
/// A server's picture for the list: a PNG a stranger made. Its header and the order of its parts are looked at before any decoder
/// gets it, and a decoder gets only the parts that make the picture.
/// </summary>
public static class ServerPicture
{
    public const int MaxBytes = Ms2.Net.ServerInfoClient.MaxPicture, MaxWidth = 1024, MaxHeight = 512;

    /// <summary>The picture's size and the PNG for the decoder; false when it is not one to show.</summary>
    public static bool Read(byte[] file, out int width, out int height, out byte[] png)
    {
        (width, height, png) = (0, 0, null);
        if (file == null || file.Length > MaxBytes || ServerPackRules.PngFault(file, MaxWidth) != null) return false;
        width = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(16));
        height = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(20));
        if (height > MaxHeight) return false;
        var kept = new MemoryStream(file.Length);
        kept.Write(file, 0, 8);
        for (int at = 8; at < file.Length;)     // the parts are whole: the check above went through them
        {
            int length = 12 + BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(at));
            var type = file.AsSpan(at + 4, 4);
            if (type.SequenceEqual("IHDR"u8) || type.SequenceEqual("PLTE"u8) || type.SequenceEqual("tRNS"u8) || type.SequenceEqual("IDAT"u8) || type.SequenceEqual("IEND"u8)) kept.Write(file, at, length);
            if (type.SequenceEqual("IEND"u8)) break;
            at += length;
        }
        png = kept.ToArray();
        return true;
    }
}

/// <summary>The pictures this client has, as files named by their hash in a folder beside the server list. Safe from any thread.</summary>
public sealed class ServerPictureStore(string folder)
{
    public const string FolderName = "server_pictures";
    const string End = ".png";

    string PathOf(string hash) => Path.Combine(folder, hash + End);

    /// <summary>The picture with this hash as <see cref="ServerPicture.Read"/> gives it; false when it is not here whole.</summary>
    public bool Read(string hash, out int width, out int height, out byte[] png)
    {
        (width, height, png) = (0, 0, null);
        if (!ServerPackStore.IsHash(hash)) return false;
        try
        {
            var file = new FileInfo(PathOf(hash));
            if (!file.Exists || file.Length > ServerPicture.MaxBytes) return false;
            var bytes = File.ReadAllBytes(file.FullName);
            return Convert.ToHexString(SHA256.HashData(bytes)).Equals(hash, StringComparison.OrdinalIgnoreCase) && ServerPicture.Read(bytes, out width, out height, out png);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Keeps a picture whose hash was checked; one that cannot be written is not there the next time.</summary>
    public void Keep(string hash, byte[] bytes)
    {
        if (!ServerPackStore.IsHash(hash)) return;
        try { Directory.CreateDirectory(folder); AtomicFile.Write(PathOf(hash), bytes, flush: false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Removes the pictures no server of the list has any more. A new one stays: another client can have it from a server it just added.</summary>
    public void Clean(IReadOnlySet<string> named)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*" + End))
                if (Path.GetFileNameWithoutExtension(file.Name) is var hash && ServerPackStore.IsHash(hash) && !named.Contains(hash) && DateTime.UtcNow - file.LastWriteTimeUtc > TimeSpan.FromDays(1)) file.Delete();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

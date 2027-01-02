using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace PodcastRecorder.App.Services;

/// <summary>
/// The AES key behind <see cref="Secrets"/> on Linux and macOS: 32 random bytes in a file only the
/// user can read. Kept apart from <see cref="Secrets"/> so the tests can compile it.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal static class SecretKeyFile
{
    public const int KeySize = 32;

    /// <summary>
    /// Reads the key, or creates it once. A new key is written to a temporary file and hard-linked
    /// into place, which fails if the key is already there, so two instances saving at the same time
    /// end up with one key. (File.Move without overwrite is no good here: on Linux and macOS it
    /// checks for the file and then renames over it, so the last of two racing saves wins.)
    /// </summary>
    /// <exception cref="InvalidDataException">
    /// The file is not a key. It is left alone: replacing it would lose every saved secret.
    /// </exception>
    public static byte[] LoadOrCreate(string path)
    {
        if (File.Exists(path)) return Read(path);

        var key = RandomNumberGenerator.GetBytes(KeySize);
        var folder = Path.GetDirectoryName(path) ?? throw new InvalidOperationException("The key path has no folder.");
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, $"{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        using (var file = new FileStream(temp, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        }))
        {
            file.Write(key);
        }

        try
        {
            if (Link(temp, path) == 0) return key;

            int error = Marshal.GetLastPInvokeError();
            if (error == EEXIST) return Read(path); // Another instance created the key first; use theirs.
            if (error is not (EPERM or ENOTSUP or EOPNOTSUPP_MAC or EXDEV or ENOSYS))
            {
                throw new IOException($"Could not save the key: {Marshal.GetPInvokeErrorMessage(error)}");
            }

            // A file system without hard links: fall back to a move, which is racy but works.
            try
            {
                File.Move(temp, path, overwrite: false);
                return key;
            }
            catch (IOException) when (File.Exists(path))
            {
                return Read(path);
            }
        }
        finally
        {
            File.Delete(temp);
        }
    }

    // errno values from link(2). EPERM, EEXIST and EXDEV are the same on Linux and macOS.
    private const int EPERM = 1;
    private const int EEXIST = 17;
    private const int EXDEV = 18;
    private const int ENOSYS = 38;         // Linux
    private const int ENOTSUP = 95;        // Linux (EOPNOTSUPP)
    private const int EOPNOTSUPP_MAC = 45; // macOS

    [DllImport("libc", EntryPoint = "link", SetLastError = true)]
    private static extern int Link([MarshalAs(UnmanagedType.LPUTF8Str)] string existing, [MarshalAs(UnmanagedType.LPUTF8Str)] string newPath);

    private static byte[] Read(string path)
    {
        var key = File.ReadAllBytes(path);
        return key.Length == KeySize ? key : throw new InvalidDataException();
    }
}

using System.Text;

namespace GodotMcp.Core.Project;

internal static class AtomicFile
{
    /// <summary>
    /// Replaces the UTF-8 (no BOM) contents of <paramref name="path"/> via a temp file named <c>path + ".tmp"</c> in the same directory.
    /// The temp file is flushed to disk before it is moved over the destination, so a failure leaves the original file intact.
    /// The temp file is removed if any step fails. Existing Unix permissions of the destination are kept.
    /// </summary>
    public static void WriteAllText(string path, string contents)
    {
        var temp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(contents));
                stream.Flush(flushToDisk: true);
            }

            if (!OperatingSystem.IsWindows() && File.Exists(path))
            {
                File.SetUnixFileMode(temp, File.GetUnixFileMode(path));
            }

            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(temp))
                {
                    File.Delete(temp);
                }
            }
            catch (IOException)
            {
                // Keep the original failure as the reported error.
            }
            catch (UnauthorizedAccessException)
            {
                // Keep the original failure as the reported error.
            }

            throw;
        }
    }
}

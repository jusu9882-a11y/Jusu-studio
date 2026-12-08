using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace JUSU.Studio.Core.Scene;

/// <summary>Crash-safer file replacement for native project files.</summary>
public static class SceneProjectFileService
{
    public static async Task SaveAtomicallyAsync(
        string destinationPath,
        Func<Stream, CancellationToken, Task> writeProject,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(writeProject);

        var fullPath = Path.GetFullPath(destinationPath);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new ArgumentException("The project path has no parent directory.", nameof(destinationPath));
        Directory.CreateDirectory(directory);

        var suffix = Guid.NewGuid().ToString("N");
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{suffix}.tmp");
        var backupPath = fullPath + ".bak";
        var backupTemporaryPath = backupPath + "." + suffix + ".tmp";

        try
        {
            await using (var stream = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await writeProject(stream, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();

            if (File.Exists(fullPath))
            {
                File.Copy(fullPath, backupTemporaryPath, overwrite: false);
                File.Move(backupTemporaryPath, backupPath, overwrite: true);
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            TryDelete(temporaryPath);
            TryDelete(backupTemporaryPath);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

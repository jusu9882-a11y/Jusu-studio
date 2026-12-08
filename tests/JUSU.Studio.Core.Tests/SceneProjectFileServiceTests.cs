using System.Text;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class SceneProjectFileServiceTests
{
    [Fact]
    public async Task SaveAtomicallyAsync_ReplacesFileAndKeepsPreviousVersionAsBackup()
    {
        var directory = Path.Combine(Path.GetTempPath(), "jusu-project-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "design.jusu");
        try
        {
            await SceneProjectFileService.SaveAtomicallyAsync(path, WriteText("version one"));
            await SceneProjectFileService.SaveAtomicallyAsync(path, WriteText("version two"));

            Assert.Equal("version two", await File.ReadAllTextAsync(path));
            Assert.Equal("version one", await File.ReadAllTextAsync(path + ".bak"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAtomicallyAsync_WhenWriterFails_LeavesOriginalFileUntouched()
    {
        var directory = Path.Combine(Path.GetTempPath(), "jusu-project-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "design.jusu");
        try
        {
            await File.WriteAllTextAsync(path, "valid original");
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                SceneProjectFileService.SaveAtomicallyAsync(path, async (stream, token) =>
                {
                    var bytes = Encoding.UTF8.GetBytes("incomplete replacement");
                    await stream.WriteAsync(bytes, token);
                    throw new InvalidDataException("Simulated serialization failure.");
                }));

            Assert.Equal("valid original", await File.ReadAllTextAsync(path));
            Assert.False(File.Exists(path + ".bak"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAtomicallyAsync_WhenCancelledBeforeReplacement_LeavesOriginalFileUntouched()
    {
        var directory = Path.Combine(Path.GetTempPath(), "jusu-project-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "design.jusu");
        try
        {
            await File.WriteAllTextAsync(path, "valid original");
            using var cancellation = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                SceneProjectFileService.SaveAtomicallyAsync(path, async (stream, token) =>
                {
                    await stream.WriteAsync(Encoding.UTF8.GetBytes("replacement"), token);
                    cancellation.Cancel();
                    token.ThrowIfCancellationRequested();
                }, cancellation.Token));

            Assert.Equal("valid original", await File.ReadAllTextAsync(path));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static Func<Stream, CancellationToken, Task> WriteText(string value) =>
        (stream, token) => stream.WriteAsync(Encoding.UTF8.GetBytes(value), token).AsTask();
}

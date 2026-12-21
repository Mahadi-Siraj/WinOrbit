using System.IO;
using WinOrbit.Core;
using Xunit;

namespace WinOrbit.Tests;

// Paths.Root is process-wide. No other collection may use the override, even for log output.
[CollectionDefinition("Local storage", DisableParallelization = true)]
public sealed class LocalStorageCollection { }

internal sealed class LocalStorage : IDisposable
{
    private readonly string _previous = Paths.Root;

    public LocalStorage()
    {
        Assert.True(Paths.Portable, "Build the test project to create its portable.flag first.");
        Paths.OverrideRoot(Directory.CreateTempSubdirectory("winorbit-store-").FullName);
    }

    public void Dispose()
    {
        var scratch = Paths.Root;
        Paths.OverrideRoot(_previous);
        Directory.Delete(scratch, true);
    }
}

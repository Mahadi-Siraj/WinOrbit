using System.IO;
using System.Runtime.CompilerServices;
using WinOrbit.Core;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>Points WinOrbit's data folder at a temp folder before any test runs, so nothing (the log included) lands in the real one.</summary>
internal static class TestDataFolder
{
    internal static readonly string Root = Path.Combine(Path.GetTempPath(), "WinOrbit.Tests");

    [ModuleInitializer]
    internal static void Use() => Paths.OverrideRoot(Root);
}

public class TestDataFolderTests
{
    [Fact]
    public void Tests_never_use_the_real_data_folder() => Assert.NotEqual(Paths.InstallerRoot, Paths.Root);
}

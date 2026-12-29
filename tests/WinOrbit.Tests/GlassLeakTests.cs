using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using WinOrbit.Design;
using Xunit;

namespace WinOrbit.Tests;

/// <summary>
/// WPF lets a shader hold on to every effect that uses it, and with the effect its glass, its window and everything on it.
/// A shader the whole app shares would never let any of them go.
/// </summary>
public class GlassLeakTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Effect, WeakReference Around) Worn(Func<SharedShaderEffect> make)
    {
        var effect = make();
        var inner = new Border { Effect = effect };
        var worn = (new WeakReference(effect), new WeakReference(new Grid { Children = { inner } }));
        inner.Effect = null;
        effect.Release();
        return worn;
    }

    private static void GoesAway(Func<SharedShaderEffect> make) => WpfTest.Run(() =>
    {
        var (effect, around) = Worn(make);
        for (var i = 0; i < 4 && (effect.IsAlive || around.IsAlive); i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.False(around.IsAlive, "what wore the glass is still in memory");
        Assert.False(effect.IsAlive, "the effect is still in memory");
    });

    [Fact]
    public void Glass_with_curved_edges_leaves_nothing_behind() => GoesAway(() => new LiquidGlassEffect());

    [Fact]
    public void Liquid_glass_leaves_nothing_behind() => GoesAway(() => new LiquidLensEffect());
}

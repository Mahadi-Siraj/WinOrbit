using WinOrbit.Launcher;
using WinOrbit.Services;
using Xunit;

namespace WinOrbit.Tests;

[Collection(DataFolderTests.Name)]
public sealed class PowerMovesTests
{
    [Fact]
    public void Nothing_is_closed_by_force()
    {
        foreach (var move in Enum.GetValues<PowerMoves.Move>())
        {
            var arguments = PowerMoves.Arguments(move);
            Assert.DoesNotContain("/f", arguments);
            // Windows forces apps shut when it is told to wait, so the wait is always 0.
            if (move != PowerMoves.Move.SignOut) Assert.EndsWith("/t 0", arguments);
        }
        Assert.Equal(3, Enum.GetValues<PowerMoves.Move>().Select(PowerMoves.Arguments).Distinct().Count());
    }

    [Fact]
    public void A_word_of_your_own_that_ends_the_session_asks_first() => SettingsDesk.Run(() =>
    {
        foreach (var title in new[] { "Restart the PC", "Shut down the PC", "Sign out" }) Assert.Contains(title, LauncherIndex.AsksFirst);
    });
}

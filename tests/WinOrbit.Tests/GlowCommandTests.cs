using WinOrbit.Island;
using WinOrbit.Launcher;
using Xunit;

namespace WinOrbit.Tests;

public class GlowCommandTests
{
    [Fact]
    public void Every_colour_accepts_its_label_and_an_optional_direction()
    {
        Assert.Equal(Enum.GetValues<GlowCue>().Length, GlowCommand.Choices.Select(c => c.Cue).Distinct().Count());
        foreach (var (cue, label, alias) in GlowCommand.Choices)
        {
            var plain = GlowCommand.Parse("glow " + label)!.Value;
            Assert.Null(plain.Edge);
            Assert.Equal(cue, plain.Cue);
            foreach (var side in Enum.GetValues<GlowEdge>())
            {
                var result = GlowCommand.Parse($" GLOW  {alias}   {side} ")!.Value;
                Assert.Equal(side, result.Edge);
                Assert.Equal(cue, result.Cue);
            }
        }
        Assert.Equal(GlowCue.Charging, GlowCommand.Parse("glow")!.Value.Cue);
        Assert.Equal(GlowEdge.Bottom, GlowCommand.Parse("glow bottom")!.Value.Edge);
    }

    [Theory]
    [InlineData("glowing")]
    [InlineData("glow studio")]
    [InlineData("glow music left right")]
    [InlineData("clip glow music")]
    public void Unrelated_searches_are_left_alone(string query) => Assert.Null(GlowCommand.Parse(query));
}

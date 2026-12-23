using System.Text.Json;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Verify.Tests;

public class ConditionTests
{
    sealed class Fake : ISight
    {
        public List<string> Mine = new() { "[match] phase Lobby", "[duel] RESOLVED turn=1 hp0=74 hash=aa", "[duel] RESOLVED turn=2 hp0=70 hash=bb" };
        public List<string> Theirs = new() { "[duel] RESOLVED turn=1 hp0=74 hash=aa", "[duel] RESOLVED turn=2 hp0=70 hash=bb" };
        public IReadOnlyList<ScreenItem> Screen() => new ScreenItem[]
        {
            new("Label", "a", new[] { "Victory!" }, 0, 0, 1, 1, false, true, false), new("Button", "b", new[] { "Ready" }, 0, 0, 1, 1, true, false, false),
            new("Button", "c", new[] { "Rematch" }, 0, 0, 1, 1, true, true, true),
        };
        public IReadOnlyDictionary<string, JsonElement> State() => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>("""{"duel.turn":2,"duel.canPlay":true,"run.relics":"VAJRA, PEAR"}""")!;
        public IReadOnlyList<string> Log() => Mine;
        public IReadOnlyList<IReadOnlyList<string>> AllLogs() => new[] { Mine, Theirs };
        public bool Running() => true;
    }

    static bool Holds(string c, Fake? game = null) => Conditions.Look(game ?? new Fake(), Words.Split(c)).Ok;

    [Theory]
    [InlineData("text Victory!", true)] [InlineData("text Defeat", false)] [InlineData("no-text Defeat", true)] [InlineData("no-text Victory!", false)]
    [InlineData("on Rematch", true)] [InlineData("on Ready", false)] [InlineData("off Ready", true)] [InlineData("off Rematch", false)]
    [InlineData("off Gone", false)] [InlineData("on Gone", false)] // a button that is not there is neither
    [InlineData("focus Rematch", true)] [InlineData("focus Ready", false)]
    [InlineData("state duel.turn=2", true)] [InlineData("state duel.turn>2", false)] [InlineData("state duel.turn<10", true)] [InlineData("state duel.canPlay=true", true)]
    [InlineData("state run.relics~PEAR", true)] [InlineData("state duel.turn!=2", false)] [InlineData("state nothing=1", false)] [InlineData("state nothing!=1", false)]
    [InlineData("log RESOLVED", true)] [InlineData("log RESOLVED =2", true)] [InlineData("log RESOLVED =1", false)] [InlineData("no-log ERROR", true)] [InlineData("no-log RESOLVED", false)]
    [InlineData("same-turns", true)] [InlineData("closed", false)]
    public void Every_condition_can_hold_and_fail(string condition, bool holds) => Assert.Equal(holds, Holds(condition));

    [Fact] public void Turns_differ_when_a_hash_differs_or_one_side_is_behind_or_nobody_played()
    {
        Assert.False(Holds("same-turns", new Fake { Theirs = { [1] = "[duel] RESOLVED turn=2 hash=cc" } }));
        Assert.False(Holds("same-turns", new Fake { Theirs = new() { "[duel] RESOLVED turn=1 hash=aa" } }));
        Assert.False(Holds("same-turns", new Fake { Mine = new(), Theirs = new() }));
    }

    [Theory] [InlineData("txet Victory!")] [InlineData("text")] [InlineData("state duel.turn")] [InlineData("log RESOLVED 2")] [InlineData("")]
    public void A_mistyped_condition_is_an_error_and_never_passes(string condition) => Assert.Throws<VerifyException>(() => Holds(condition));
}

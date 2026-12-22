using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>The "builds don't match" popup reads both versions out of why the match did not start.</summary>
public class VersionMismatchTests
{
    private static (string? Host, string? Guest) Reasons(SessionOptions host, SessionOptions guest)
    {
        var (a, b) = LoopbackTransport.CreatePair();
        var hostMatch = new NetMatchSession(new NetSession(a, true, host));
        var guestMatch = new NetMatchSession(new NetSession(b, false, guest));
        hostMatch.Start(); guestMatch.Start();
        for (int i = 0; i < 12; i++) { hostMatch.Tick(); guestMatch.Tick(); }
        return (hostMatch.Result?.Detail, guestMatch.Result?.Detail);
    }

    [Fact]
    public void Both_players_can_read_the_two_mod_builds()
    {
        var (host, guest) = Reasons(
            new() { GameVersion = "v0.111.1", ModVersion = "0.4.0-aaaaaaa.111111" },
            new() { GameVersion = "v0.111.1", ModVersion = "0.3.0-bbbbbbb.222222" });

        var expected = new VersionMismatch.Sides(true, "0.4.0-aaaaaaa.111111", "0.3.0-bbbbbbb.222222");
        Assert.Equal(expected, VersionMismatch.TryParse(host));
        Assert.Equal(expected, VersionMismatch.TryParse(guest));
    }

    [Fact]
    public void Both_players_can_read_the_two_game_versions()
    {
        var (host, guest) = Reasons(
            new() { GameVersion = "v0.111.1", ModVersion = "1" },
            new() { GameVersion = "v0.110.0", ModVersion = "1" });

        var expected = new VersionMismatch.Sides(false, "v0.111.1", "v0.110.0");
        Assert.Equal(expected, VersionMismatch.TryParse(host));
        Assert.Equal(expected, VersionMismatch.TryParse(guest));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("opponent left: closed")]
    public void Other_reasons_are_not_a_mismatch(string? reason) => Assert.Null(VersionMismatch.TryParse(reason));
}

using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.NetLink.Tests;

public class FriendHostsTests
{
    private static readonly string Ours = FriendHosts.Marker("0.111.1", "0.4.0-abc.123");

    private static FriendPresence Hosting(ulong id, string name, string? build = null) =>
        new(id, name, SteamInvite.Format(id), build ?? Ours);

    [Fact]
    public void Friends_hosting_our_build_are_listed_by_name()
    {
        var list = FriendHosts.From(new[] { Hosting(2, "mossling"), Hosting(1, "Zed"), Hosting(3, "Ada") }, Ours);
        Assert.Equal(new[] { new HostingFriend(3, "Ada"), new HostingFriend(2, "mossling"), new HostingFriend(1, "Zed") }, list);
    }

    [Theory]
    [InlineData("0.111.2", "0.4.0-abc.123")]
    [InlineData("0.111.1", "0.4.0-abc.124")]
    [InlineData("0.111.1", "0.4.0-abc.123-test")]
    public void Another_game_or_mod_build_is_not_listed(string game, string mod) =>
        Assert.Empty(FriendHosts.From(new[] { Hosting(1, "a", FriendHosts.Marker(game, mod)) }, Ours));

    [Theory]
    [InlineData("")]                        // in the game, not hosting
    [InlineData("+connect_lobby 12345")]    // the game's own co-op
    [InlineData("+sts2pvp 0")]
    [InlineData("+sts2pvp 999")]            // someone else's id
    public void A_friend_without_their_own_invite_text_is_not_listed(string connect) =>
        Assert.Empty(FriendHosts.From(new[] { new FriendPresence(1, "a", connect, Ours) }, Ours));

    [Fact]
    public void A_friend_without_the_marker_is_not_listed() =>
        Assert.Empty(FriendHosts.From(new[] { Hosting(1, "a", "") }, Ours));
}

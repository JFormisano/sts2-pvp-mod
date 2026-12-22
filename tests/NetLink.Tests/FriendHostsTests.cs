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

    [Fact]
    public void Friends_with_the_same_name_keep_one_order_so_the_rows_do_not_jump()
    {
        var one = FriendHosts.From(new[] { Hosting(2, "Ada"), Hosting(1, "ada") }, Ours);
        var other = FriendHosts.From(new[] { Hosting(1, "ada"), Hosting(2, "Ada") }, Ours);
        Assert.Equal(new ulong[] { 1, 2 }, one.Select(f => f.Id));
        Assert.Equal(one, other);
    }

    /// <summary>The marker is only worth something if it agrees with the check made at connect.</summary>
    [Theory]
    [InlineData("0.111.1", "0.4.0-a", "0.111.1", "0.4.0-a")]
    [InlineData("0.111.1", "0.4.0-a", "0.111.2", "0.4.0-a")]
    [InlineData("0.111.1", "0.4.0-a", "0.111.1", "0.4.0-b")]
    public void A_friend_is_listed_exactly_when_the_handshake_would_accept_the_two_builds(
        string hostGame, string hostMod, string guestGame, string guestMod)
    {
        var link = new global::NetLink.Tests.Support.Match(hostGame: hostGame, hostMod: hostMod, clientGame: guestGame, clientMod: guestMod).Connect();
        var list = FriendHosts.From(new[] { Hosting(1, "host", FriendHosts.Marker(hostGame, hostMod)) },
            FriendHosts.Marker(guestGame, guestMod));
        Assert.Equal(link.Client.S.HandshakeComplete, list.Count == 1);
    }

    [Theory]
    [InlineData(2, new ulong[] { 1, 2, 3 }, 2)]   // still hosting
    [InlineData(2, new ulong[] { 1, 3 }, 3)]      // gone: the one that moved up into its place
    [InlineData(3, new ulong[] { 1, 2 }, 2)]      // the last row gone: the new last one
    [InlineData(1, new ulong[] { 4 }, 4)]         // everyone replaced
    public void Focus_moves_to_a_listed_friend(ulong focused, ulong[] after, ulong expected) =>
        Assert.Equal(expected, FriendHosts.Refocus(new ulong[] { 1, 2, 3 }, focused, after));

    [Fact]
    public void Focus_has_no_row_to_go_to_when_nobody_is_left() =>
        Assert.Null(FriendHosts.Refocus(new ulong[] { 1 }, 1, Array.Empty<ulong>()));
}

using NetLink.Tests.Support;
using Sts2Pvp.NetLink;
using Xunit;

namespace NetLink.Tests;

public class HandshakeTests
{
    [Fact]
    public void Sessions_start_in_lobby_when_connected()
    {
        var m = new Match();
        Assert.Equal(SessionPhase.Lobby, m.Host.S.Phase);
        Assert.Equal(SessionPhase.Lobby, m.Client.S.Phase);
        Assert.False(m.Host.S.HandshakeComplete);
    }

    [Fact]
    public void Matching_versions_complete_handshake_and_share_seed_and_match_id()
    {
        var m = new Match(seed: "ABC").Connect();
        Assert.True(m.Host.S.HandshakeComplete);
        Assert.True(m.Client.S.HandshakeComplete);
        Assert.Equal(1, m.Host.HandshakeCount);
        Assert.Equal(1, m.Client.HandshakeCount);
        Assert.Equal("ABC", m.Client.S.Seed);
        Assert.Equal("ABC", m.Host.S.Seed);
        Assert.False(string.IsNullOrEmpty(m.Host.S.MatchId));
        Assert.Equal(m.Host.S.MatchId, m.Client.S.MatchId);
    }

    [Fact]
    public void Players_learn_each_others_names()
    {
        var m = new Match().Connect();
        Assert.Equal("Clienty", m.Host.S.OpponentName);
        Assert.Equal("Hosty", m.Client.S.OpponentName);
    }

    [Fact]
    public void Client_does_not_choose_the_seed()
    {
        var m = new Match(seed: "HOSTSEED").Connect();
        Assert.Equal("HOSTSEED", m.Client.S.Seed);
    }

    [Fact]
    public void Match_starts_only_when_both_players_are_ready()
    {
        var m = new Match().Connect();
        m.Host.S.SetReady(); m.Pump();
        Assert.Equal(0, m.Host.MatchStartedCount);
        Assert.Equal(0, m.Client.MatchStartedCount);
        Assert.Equal(SessionPhase.Lobby, m.Host.S.Phase);

        m.Client.S.SetReady(); m.Pump();
        Assert.Equal(1, m.Host.MatchStartedCount);
        Assert.Equal(1, m.Client.MatchStartedCount);
        Assert.Equal(SessionPhase.Running, m.Host.S.Phase);
        Assert.Equal(SessionPhase.Running, m.Client.S.Phase);
    }

    [Fact]
    public void SetReady_twice_does_not_start_match_twice()
    {
        var m = new Match().Connect();
        m.Host.S.SetReady(); m.Host.S.SetReady(); m.Client.S.SetReady(); m.Pump();
        Assert.Equal(1, m.Host.MatchStartedCount);
    }

    [Fact]
    public void SetReady_before_handshake_throws()
    {
        var m = new Match();
        Assert.Throws<InvalidOperationException>(() => m.Client.S.SetReady());
    }

    [Theory]
    [InlineData("1.1", "1.0", "0.1", "0.1", "game versions")]
    [InlineData("1.0", "1.0", "0.2", "0.1", "mod builds")]
    public void Version_mismatch_is_rejected_and_both_disconnect(string hg, string cg, string hm, string cm, string reasonHint)
    {
        var m = new Match(hostGame: hg, clientGame: cg, hostMod: hm, clientMod: cm).Connect();
        Assert.Single(m.Client.Rejections);
        Assert.Contains(reasonHint, m.Client.Rejections[0]);
        // Both sides show the same sentence, naming what each of them has.
        Assert.Equal(m.Client.Rejections[0], m.Host.S.DisconnectReason);
        var (mine, theirs) = hg != cg ? (hg, cg) : (hm, cm);
        Assert.Contains($"host has {(hg != cg ? "" : "build ")}{mine}", m.Client.Rejections[0]);
        Assert.Contains($"guest has {(hg != cg ? "" : "build ")}{theirs}", m.Client.Rejections[0]);
        Assert.False(m.Client.S.HandshakeComplete);
        Assert.Equal(SessionPhase.Disconnected, m.Client.S.Phase);
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase);
        Assert.NotEmpty(m.Host.Disconnects);
        Assert.Equal(0, m.Host.MatchStartedCount);
    }

    [Fact]
    public void Rejected_session_cannot_become_ready()
    {
        var m = new Match(clientGame: "9.9").Connect();
        Assert.ThrowsAny<InvalidOperationException>(() => m.Client.S.SetReady());
    }

    [Fact]
    public void Garbage_frame_disconnects_instead_of_crashing()
    {
        var m = new Match().Connect();
        m.ClientLink.Send(new byte[] { 0xFF, 0x00, 0x13 });
        m.Pump();
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase);
        Assert.Contains("malformed", m.Host.S.DisconnectReason);
    }

    [Fact]
    public void Unknown_message_type_disconnects()
    {
        var m = new Match().Connect();
        m.ClientLink.Send(System.Text.Encoding.UTF8.GetBytes("{\"t\":\"nope\"}"));
        m.Pump();
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase);
    }

    [Fact]
    public void Second_hello_is_refused_after_handshake()
    {
        var m = new Match().Connect();
        m.ClientLink.Send(System.Text.Encoding.UTF8.GetBytes(
            "{\"t\":\"hello\",\"protocolVersion\":1,\"gameVersion\":\"1.0\",\"modVersion\":\"0.1\",\"playerName\":\"X\"}"));
        m.Pump();
        Assert.Equal(SessionPhase.Disconnected, m.Host.S.Phase);
    }
}

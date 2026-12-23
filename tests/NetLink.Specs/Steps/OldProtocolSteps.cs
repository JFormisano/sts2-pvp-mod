using System.Text;
using Reqnroll;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace NetLink.Specs.Steps;

/// <summary>A guest whose hello carries an older protocol number, written as the bytes it would send.</summary>
[Binding]
public sealed class OldProtocolSteps
{
    private NetSession _host = null!;
    private ITransport _guest = null!;
    private (string Game, string Mod) _versions;

    [Given(@"a host waiting on game ""(.*)"" mod ""(.*)""")]
    public void GivenHost(string game, string mod)
    {
        var (a, b) = LoopbackTransport.CreatePair();
        _versions = (game, mod);
        _host = new NetSession(a, true, new SessionOptions { GameVersion = game, ModVersion = mod, Seed = "S" });
        _guest = b;
        _host.Start();
    }

    [When(@"a guest on protocol (\d+) with the same versions says hello")]
    public void WhenOldHello(int protocol)
    {
        _guest.Send(Encoding.UTF8.GetBytes(
            $$"""{"t":"hello","protocolVersion":{{protocol}},"gameVersion":"{{_versions.Game}}","modVersion":"{{_versions.Mod}}","playerName":"old"}"""));
        _host.Pump();
    }

    [Then("the guest is told the mod builds don't match")]
    public void ThenTold()
    {
        Assert.True(_guest.TryReceive(out var frame));
        var text = Encoding.UTF8.GetString(frame);
        Assert.Contains("\"t\":\"reject\"", text);
        Assert.Contains("mod builds", text);
    }

    [Then("the host has disconnected")]
    public void ThenGone() => Assert.Equal(SessionPhase.Disconnected, _host.Phase);
}

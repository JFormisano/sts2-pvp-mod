using System.Text;
using MatchFlow.Tests.Support;
using Reqnroll;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Xunit;

namespace MatchFlow.Tests.Steps;

/// <summary>Two real sessions on a link that holds every frame until "the lobby messages arrive".</summary>
[Binding]
public sealed class LobbySteps
{
    private readonly SteppedLink _link = new();
    private readonly List<string> _started = new();
    private NetMatchSession _alice = null!;
    private NetMatchSession? _bob;

    private NetMatchSession Session(Seat seat, string character)
    {
        var host = seat == Seat.Host;
        var s = new NetMatchSession(new NetSession(_link.Ends[(int)seat], host,
            new SessionOptions { Seed = host ? "SEED" : "", Character = character, Clock = new ManualClock() }));
        s.MatchStarted += seed => _started.Add($"{(host ? "Alice" : "Bob")} {seed} {s.LocalCharacter} {s.OpponentCharacter}");
        return s;
    }

    private NetMatchSession Who(string name) => name == "Alice" ? _alice : _bob!;

    [Given(@"^Alice hosts a lobby as ""(.*)""$")]
    public void Host(string character)
    {
        _alice = Session(Seat.Host, character);
        _alice.Start();
        _link.Auto = false;
    }

    [Given(@"^Bob joins the lobby as ""(.*)""$")]
    [When(@"^Bob joins the lobby as ""(.*)""$")]
    public void Join(string character)
    {
        _bob = Session(Seat.Client, character);
        _bob.Start();
        Arrive();
    }

    [Given(@"^the lobby messages arrive$")]
    [When(@"^the lobby messages arrive$")]
    public void Arrive()
    {
        bool moved;
        do
        {
            moved = false;
            foreach (var from in new[] { Seat.Client, Seat.Host })
                while (_link.CanDeliver(from)) { _link.Deliver(from); moved = true; }
            _alice.Tick(); _bob?.Tick();
        } while (moved);
    }

    [When(@"^(Alice|Bob) picks ""(.*)""$")]
    public void Pick(string who, string character) => Who(who).PickCharacter(character);

    [Given(@"^(Alice|Bob) readies up in the lobby$")]
    [When(@"^(Alice|Bob) readies up in the lobby$")]
    public void Ready(string who) => Who(who).Ready();

    [When(@"^(Alice|Bob) takes Ready back$")]
    public void Unready(string who) => Who(who).Unready();

    [When(@"^Bob leaves the lobby$")]
    public void Leave() => _bob!.Dispose();

    [When(@"^the link is cut$")]
    public void Cut()
    {
        _link.Cut();
        _link.Crash(Seat.Host);
        _bob!.Tick();
    }

    [When(@"^a protocol 2 build joins$")]
    public void OldBuild()
    {
        _link.Ends[1].Send(Encoding.UTF8.GetBytes(
            """{"t":"hello","protocolVersion":2,"gameVersion":"unknown","modVersion":"0.0.0","playerName":"Bob","character":"SILENT"}"""));
        _link.Deliver(Seat.Client);
        _alice.Tick();
    }

    [Then(@"^(Alice|Bob) sees (?:Alice|Bob) as ""(.*)""$")]
    public void Sees(string who, string character) => Assert.Equal(character, Who(who).OpponentCharacter);

    [Then(@"^both games start with ""(.*)"" for Alice and ""(.*)"" for Bob$")]
    public void Started(string alice, string bob) =>
        Assert.Equal(new[] { $"Alice SEED {alice} {bob}", $"Bob SEED {bob} {alice}" }, _started);

    [Then(@"^nobody has started$")]
    public void Nobody() => Assert.Empty(_started);

    [Then(@"^Bob has not started$")]
    public void BobNot() => Assert.DoesNotContain(_started, s => s.StartsWith("Bob"));

    [Then(@"^Alice is told the match did not start$")]
    public void NotStarted() => Assert.Equal(MatchEndReason.NotStarted, _alice.Result?.Reason);
}

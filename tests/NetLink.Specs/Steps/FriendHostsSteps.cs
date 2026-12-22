using Reqnroll;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace NetLink.Specs.Steps;

[Binding]
public sealed class FriendHostsSteps
{
    private readonly List<FriendPresence> _friends = new();
    private IReadOnlyList<HostingFriend> _list = Array.Empty<HostingFriend>();
    private string _ours = "";

    private void Friend(string name, string connect, string build) =>
        _friends.Add(new((ulong)_friends.Count + 1, name, connect, build));

    [Given(@"our game is ""(.*)"" with mod ""(.*)""")]
    public void GivenOurBuild(string game, string mod) => _ours = FriendHosts.Marker(game, mod);

    [Given(@"my friend ""(.*)"" is hosting for a Steam friend on game ""(.*)"" mod ""(.*)""")]
    public void GivenHosting(string name, string game, string mod) =>
        Friend(name, SteamInvite.Format((ulong)_friends.Count + 1), FriendHosts.Marker(game, mod));

    [Given(@"my friend ""(.*)"" is in the game without hosting for a Steam friend")]
    public void GivenPlaying(string name) => Friend(name, "", "");

    [Given(@"my friend ""(.*)"" has a co-op lobby open")]
    public void GivenCoOp(string name) => Friend(name, "+connect_lobby 12345", "");

    [When("I open the Join screen")]
    public void Open() => _list = FriendHosts.From(_friends, _ours);

    [Then(@"the list shows ""(.*)""")]
    public void ThenShows(string names) => Assert.Equal(names, string.Join(", ", _list.Select(f => f.Name)));

    [Then("the list is empty")]
    public void ThenEmpty() => Assert.Empty(_list);
}

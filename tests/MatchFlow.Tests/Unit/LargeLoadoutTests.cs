using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>The biggest loadout the host can allow: 300 cards, 50 relics and 5 potions.</summary>
public class LargeLoadoutTests
{
    private static string Id(string kind, int n) => $"{kind}_WITH_AS_LONG_A_NAME_AS_ANY_{n:000}";

    internal static readonly LoadoutPool Pool = new(
        Cards: Enumerable.Range(0, 300).ToDictionary(n => Id("CARD", n), _ => true),
        StarterDeck: Array.Empty<string>(),
        Basics: new HashSet<string>(),
        StartingRelics: new HashSet<string>(),
        Relics: Enumerable.Range(0, 51).Select(n => Id("RELIC", n)).ToHashSet(),
        Potions: new HashSet<string> { Id("POTION", 0) });

    internal static readonly CustomDuelRules Widest = new(MaxDeck: 300, MinDeck: 300, MaxCopies: CustomDuelRules.Unlimited,
        MaxUpgrades: CustomDuelRules.Unlimited, MaxRelics: 50, MaxPotions: 5, StartingHealth: 5000);

    internal static CustomLoadout Biggest(int cards = 300, int relics = 50) => new(
        Enumerable.Range(0, cards).Select(n => new LoadoutCard(Id("CARD", n % 300), true)).ToList(),
        Enumerable.Range(0, relics).Select(n => Id("RELIC", n)).ToList(),
        Enumerable.Repeat(Id("POTION", 0), 5).ToList());

    /// <summary>Notes the largest message sent.</summary>
    private sealed class Measured(ITransport inner) : ITransport
    {
        public int Largest;
        public bool IsConnected => inner.IsConnected;
        public bool Send(byte[] frame) { Largest = Math.Max(Largest, frame.Length); return inner.Send(frame); }
        public bool TryReceive(out byte[] frame) => inner.TryReceive(out frame);
        public void Close() => inner.Close();
        public void Dispose() => inner.Dispose();
    }

    [Fact]
    public void The_widest_limits_allow_it_and_no_more()
    {
        Assert.Empty(LoadoutCheck.Problems(Biggest(), Pool, Widest));
        Assert.Equal(new[] { "Remove 1 card. The host's limit is 300.", "Remove 1 relic. The host's limit is 50." },
            LoadoutCheck.Problems(Biggest(301, 51), Pool, Widest));
    }

    [Fact]
    public void It_reaches_both_games_in_messages_Steam_can_carry()
    {
        var (h, g) = LoopbackTransport.CreatePair();
        var (hostLink, guestLink) = (new Measured(h), new Measured(g));
        var clock = new ManualClock();
        NetMatchSession Session(ITransport t, bool host) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = MatchMode.CustomDuel, Clock = clock, Rules = host ? Widest.Encode() : null }),
                pools: _ => Pool);
        var (a, b) = (Session(hostLink, true), Session(guestLink, false));
        void Deliver() { for (int i = 0; i < 12; i++) { a.Tick(); b.Tick(); } }
        a.Start(); b.Start(); Deliver();
        a.Ready(); b.Ready(); Deliver();

        a.BossDefeated(1, 1, new DuelLoadout(5000, Build: Biggest()), 5000);
        b.BossDefeated(1, 1, new DuelLoadout(5000, Build: Biggest()), 5000);
        Deliver();

        Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (a.Phase, b.Phase));
        Assert.InRange(Math.Max(hostLink.Largest, guestLink.Largest), 1, SteamTransport.MaxFrameBytes);
    }
}

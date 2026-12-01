using PokerPlatform.Domain.Cards;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;
using PokerPlatform.GameEngine.API.Controllers;
using PokerPlatform.GameEngine.API.Services;

namespace PokerPlatform.GameEngine.Tests;

// ── Card Domain Model ────────────────────────────────────────────────────────

public class CardDomainTests
{
    [Theory]
    [InlineData(0,  Rank.Two,  Suit.Clubs)]
    [InlineData(12, Rank.Ace,  Suit.Clubs)]
    [InlineData(13, Rank.Two,  Suit.Diamonds)]
    [InlineData(51, Rank.Ace,  Suit.Spades)]
    public void Card_FromIndex_ProducesCorrectRankAndSuit(int index, Rank rank, Suit suit)
    {
        var card = Card.FromIndex(index);
        Assert.Equal(rank, card.Rank);
        Assert.Equal(suit, card.Suit);
    }

    [Theory]
    [InlineData(Rank.Two,  Suit.Clubs,    0)]
    [InlineData(Rank.Ace,  Suit.Clubs,    12)]
    [InlineData(Rank.Two,  Suit.Diamonds, 13)]
    [InlineData(Rank.Ace,  Suit.Spades,   51)]
    public void Card_Index_RoundTrips_FromIndex(Rank rank, Suit suit, int expectedIndex)
    {
        var card = new Card(rank, suit);
        Assert.Equal(expectedIndex, card.Index);
    }

    [Fact]
    public void Card_FromIndex_AllValues_AreUnique()
    {
        var cards = Enumerable.Range(0, 52).Select(Card.FromIndex).ToHashSet();
        Assert.Equal(52, cards.Count);
    }

    [Fact]
    public void Card_FromIndex_OutOfRange_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Card.FromIndex(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Card.FromIndex(52));
    }

    [Fact]
    public void Card_ToString_ContainsRankAndSuitSymbol()
    {
        var card = new Card(Rank.Ace, Suit.Spades);
        var str = card.ToString();
        Assert.Contains("Ace", str);
        Assert.Contains("♠", str);
    }

    [Fact]
    public void Card_Equality_SameRankAndSuit_AreEqual()
    {
        var c1 = new Card(Rank.King, Suit.Hearts);
        var c2 = new Card(Rank.King, Suit.Hearts);
        Assert.Equal(c1, c2);
    }

    [Fact]
    public void Card_Inequality_DifferentSuit()
    {
        var c1 = new Card(Rank.King, Suit.Hearts);
        var c2 = new Card(Rank.King, Suit.Spades);
        Assert.NotEqual(c1, c2);
    }
}

// ── GameIntegrityVerifier ────────────────────────────────────────────────────

public class GameIntegrityVerifierTests
{
    private static SeatState MakeSeat(long stack) =>
        new() { SeatNumber = 0, PlayerId = Guid.NewGuid(), Stack = stack };

    // ── Chip conservation ────────────────────────────────────────────────────

    [Fact]
    public void ChipConservation_Passes_WhenChipsBalanceMinusRake()
    {
        var before = new[] { MakeSeat(1000), MakeSeat(1000) };
        var after  = new[] { new SeatState { Stack = 1950 }, new SeatState { Stack = 0 } };
        GameIntegrityVerifier.VerifyChipConservation(before, after, totalRakeCollected: 50);
        // No exception = pass
    }

    [Fact]
    public void ChipConservation_Passes_ZeroRake()
    {
        var before = new[] { MakeSeat(500), MakeSeat(500) };
        var after  = new[] { new SeatState { Stack = 1000 }, new SeatState { Stack = 0 } };
        GameIntegrityVerifier.VerifyChipConservation(before, after, totalRakeCollected: 0);
    }

    [Fact]
    public void ChipConservation_Throws_OnDiscrepancy()
    {
        var before = new[] { MakeSeat(1000), MakeSeat(1000) };
        // After = 1900, rake = 50 → expected = 1950, actual = 1900 → discrepancy of -50
        var after  = new[] { new SeatState { Stack = 1900 }, new SeatState { Stack = 0 } };
        Assert.Throws<InvalidOperationException>(() =>
            GameIntegrityVerifier.VerifyChipConservation(before, after, totalRakeCollected: 50));
    }

    [Fact]
    public void ChipConservation_Throws_WhenChipsCreatedFromNothing()
    {
        var before = new[] { MakeSeat(100), MakeSeat(100) };
        var after  = new[] { new SeatState { Stack = 300 }, new SeatState { Stack = 0 } };
        Assert.Throws<InvalidOperationException>(() =>
            GameIntegrityVerifier.VerifyChipConservation(before, after, totalRakeCollected: 0));
    }

    // ── No duplicate cards ───────────────────────────────────────────────────

    [Fact]
    public void NoDuplicateCards_Passes_WithValidDeal()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var holeCards = new Dictionary<Guid, Card[]>
        {
            [p1] = [new Card(Rank.Ace, Suit.Spades), new Card(Rank.King, Suit.Hearts)],
            [p2] = [new Card(Rank.Queen, Suit.Clubs), new Card(Rank.Jack, Suit.Diamonds)]
        };
        var community = new Card[] { new(Rank.Ten, Suit.Hearts), new(Rank.Nine, Suit.Spades), new(Rank.Eight, Suit.Clubs) };

        GameIntegrityVerifier.VerifyNoDuplicateCards(holeCards, community);
    }

    [Fact]
    public void NoDuplicateCards_Throws_WhenSameCardDealtTwice()
    {
        var p1 = Guid.NewGuid();
        var duplicate = new Card(Rank.Ace, Suit.Spades);
        var holeCards = new Dictionary<Guid, Card[]>
        {
            [p1] = [duplicate, new Card(Rank.King, Suit.Hearts)]
        };
        var community = new Card[] { duplicate }; // Ace of Spades dealt twice

        Assert.Throws<InvalidOperationException>(() =>
            GameIntegrityVerifier.VerifyNoDuplicateCards(holeCards, community));
    }

    // ── Pot balance ──────────────────────────────────────────────────────────

    [Fact]
    public void PotBalance_Passes_WhenBetsMatchClaimedPot()
    {
        var seats = new[]
        {
            new SeatState { CurrentBet = 100 },
            new SeatState { CurrentBet = 100 }
        };
        GameIntegrityVerifier.VerifyPotBalance(seats, claimedPotTotal: 200);
    }

    [Fact]
    public void PotBalance_Throws_WhenClaimedPotDoesNotMatchBets()
    {
        var seats = new[]
        {
            new SeatState { CurrentBet = 100 },
            new SeatState { CurrentBet = 100 }
        };
        Assert.Throws<InvalidOperationException>(() =>
            GameIntegrityVerifier.VerifyPotBalance(seats, claimedPotTotal: 250));
    }

    // ── Winnings cannot exceed pot ───────────────────────────────────────────

    [Fact]
    public void WinningsDoNotExceedPots_Passes_WhenWinnerReceivesExactPot()
    {
        var results = new HandResult[] { new(Guid.NewGuid(), 200, HandRank.OnePair, true) };
        var pots    = new PotResult[]  { new() { Amount = 200, EligiblePlayers = [results[0].PlayerId] } };
        GameIntegrityVerifier.VerifyWinningsDoNotExceedPots(results, pots);
    }

    [Fact]
    public void WinningsDoNotExceedPots_Throws_WhenWinnerReceivesMoreThanPot()
    {
        var results = new HandResult[] { new(Guid.NewGuid(), 300, HandRank.RoyalFlush, true) };
        var pots    = new PotResult[]  { new() { Amount = 200, EligiblePlayers = [results[0].PlayerId] } };
        Assert.Throws<InvalidOperationException>(() =>
            GameIntegrityVerifier.VerifyWinningsDoNotExceedPots(results, pots));
    }

    [Fact]
    public void WinningsDoNotExceedPots_Passes_SplitPotTotalEqualsOnePot()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        // Split pot: each wins 100 from a 200-chip pot
        var results = new HandResult[] { new(p1, 100, HandRank.TwoPair, true), new(p2, 100, HandRank.TwoPair, true) };
        var pots    = new PotResult[]  { new() { Amount = 200, EligiblePlayers = [p1, p2] } };
        GameIntegrityVerifier.VerifyWinningsDoNotExceedPots(results, pots);
    }
}

// ── GameController ───────────────────────────────────────────────────────────

file sealed class FakeHttpMessageHandler(System.Net.HttpStatusCode status) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage _, CancellationToken __)
        => Task.FromResult(new HttpResponseMessage(status));
}
public class GameControllerTests
{
    private static (GameController ctrl, TableOrchestrator orch) Build(Guid userId)
    {
        var mockHub  = new Moq.Mock<Microsoft.AspNetCore.SignalR.IHubContext<PokerPlatform.GameEngine.API.Hubs.TableHub>>();
        mockHub.Setup(h => h.Clients).Returns(Moq.Mock.Of<Microsoft.AspNetCore.SignalR.IHubClients>());
        var mockLogger = Moq.Mock.Of<Microsoft.Extensions.Logging.ILogger<TableOrchestrator>>();
        var orch       = new TableOrchestrator(mockHub.Object, mockLogger);
        var stateCache = new TableStateCache();

        // Simulate simulation worker returning 404 for unknown tables
        var fakeHandler = new FakeHttpMessageHandler(System.Net.HttpStatusCode.NotFound);
        var mockHttp    = new Moq.Mock<IHttpClientFactory>();
        mockHttp.Setup(f => f.CreateClient(Moq.It.IsAny<string>())).Returns(new HttpClient(fakeHandler) { BaseAddress = new Uri("http://localhost") });

        var mockConfig = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var ctrl = new GameController(orch, mockHub.Object, stateCache, mockHttp.Object, mockConfig);

        var claims = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity([
                new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId.ToString())
            ], "test"));
        ctrl.ControllerContext = new Microsoft.AspNetCore.Mvc.ControllerContext
        {
            HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext { User = claims }
        };
        return (ctrl, orch);
    }

    [Fact]
    public async Task GetCurrentGame_ReturnsNotFound_ForUnknownTable()
    {
        var (ctrl, _) = Build(Guid.NewGuid());
        var result    = ctrl.GetCurrentGame(Guid.NewGuid());
        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(result);
    }

    [Fact]
    public async Task PostAction_ReturnsNotFound_ForUnknownTable()
    {
        var (ctrl, _) = Build(Guid.NewGuid());
        var result    = await ctrl.PostAction(Guid.NewGuid(), new ActionRequest(PokerPlatform.Domain.Enums.ActionType.Fold));
        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundObjectResult>(result);
    }

    [Fact]
    public void TableOrchestrator_ActiveCount_IsZeroInitially()
    {
        var mockHub    = new Moq.Mock<Microsoft.AspNetCore.SignalR.IHubContext<PokerPlatform.GameEngine.API.Hubs.TableHub>>();
        mockHub.Setup(h => h.Clients).Returns(Moq.Mock.Of<Microsoft.AspNetCore.SignalR.IHubClients>());
        var mockLogger = Moq.Mock.Of<Microsoft.Extensions.Logging.ILogger<TableOrchestrator>>();
        var orch = new TableOrchestrator(mockHub.Object, mockLogger);
        Assert.Equal(0, orch.ActiveTableCount);
    }

    [Fact]
    public void TableOrchestrator_GetTable_ReturnsNull_ForUnknownId()
    {
        var mockHub    = new Moq.Mock<Microsoft.AspNetCore.SignalR.IHubContext<PokerPlatform.GameEngine.API.Hubs.TableHub>>();
        mockHub.Setup(h => h.Clients).Returns(Moq.Mock.Of<Microsoft.AspNetCore.SignalR.IHubClients>());
        var mockLogger = Moq.Mock.Of<Microsoft.Extensions.Logging.ILogger<TableOrchestrator>>();
        var orch = new TableOrchestrator(mockHub.Object, mockLogger);
        Assert.Null(orch.GetTable(Guid.NewGuid()));
    }
}

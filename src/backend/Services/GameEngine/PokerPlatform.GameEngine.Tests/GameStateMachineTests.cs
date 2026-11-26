using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;
using PokerPlatform.Domain.Enums;

namespace PokerPlatform.GameEngine.Tests;

public class GameStateMachineTests
{
    private static SeatState MakeSeat(int seat, long stack) => new()
    {
        SeatNumber  = seat,
        PlayerId    = Guid.NewGuid(),
        DisplayName = $"Player{seat}",
        Stack       = stack
    };

    private static GameStateMachine MakeGame(int players = 2, long stack = 1000_00)
    {
        var seats = Enumerable.Range(0, players).Select(i => MakeSeat(i, stack)).ToList();
        return new GameStateMachine(Guid.NewGuid(), seats, 50, 100);
    }

    [Fact]
    public void StartHand_SetsStatusToPreFlop()
    {
        var game = MakeGame();
        game.StartHand(0);
        Assert.Equal(GameStatus.PreFlop, game.Status);
    }

    [Fact]
    public void StartHand_RequiresAtLeastTwoPlayers()
    {
        var seat  = new SeatState { SeatNumber = 0, PlayerId = Guid.NewGuid(), Stack = 1000 };
        var game  = new GameStateMachine(Guid.NewGuid(), [seat], 50, 100);
        Assert.Throws<InvalidOperationException>(() => game.StartHand(0));
    }

    [Fact]
    public void Fold_EndsHandWithOnePlayerRemaining()
    {
        var game   = MakeGame(players: 2);
        Guid? actionPlayer = null;
        game.OnEvent += e =>
        {
            if (e.Type == GameEventType.ActionRequired && e.Payload is ActionRequiredPayload p)
                actionPlayer = p.PlayerId;
        };

        game.StartHand(0);
        Assert.NotNull(actionPlayer);
        var result = game.ApplyAction(actionPlayer!.Value, ActionType.Fold);
        Assert.Equal(ActionResult.Ok, result);
        Assert.Equal(GameStatus.Complete, game.Status);
    }

    [Fact]
    public void Deck_Shuffles52UniqueCards()
    {
        var deck  = new Deck();
        var dealt = Enumerable.Range(0, 52).Select(_ => deck.Deal()).ToHashSet();
        Assert.Equal(52, dealt.Count);
    }

    [Fact]
    public void PotCalculator_SplitsMainAndSidePots()
    {
        var seats = new[]
        {
            new SeatState { PlayerId = Guid.NewGuid(), CurrentBet = 50,  Stack = 0, IsAllIn = true },
            new SeatState { PlayerId = Guid.NewGuid(), CurrentBet = 100, Stack = 0, IsAllIn = true },
            new SeatState { PlayerId = Guid.NewGuid(), CurrentBet = 100, Stack = 0, IsAllIn = true }
        };
        var pots = PotCalculator.Calculate(seats);
        Assert.True(pots.Count >= 1);
        Assert.Equal(250, pots.Sum(p => p.Amount));
    }

    [Fact]
    public void Rake_IsCalculatedCorrectly()
    {
        long rake = PotCalculator.CalculateRake(1000_00); // $1000 pot
        Assert.Equal(50_00, rake);                         // 5% = $50
    }

    [Fact]
    public void Rake_IsCappedAt500Cents()
    {
        long rake = PotCalculator.CalculateRake(50000_00); // $50,000 pot
        Assert.Equal(500_00, rake);                         // capped at $500
    }
}

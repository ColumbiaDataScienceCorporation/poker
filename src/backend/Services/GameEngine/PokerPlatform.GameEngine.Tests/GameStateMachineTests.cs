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

    // Regression: BB must get option to raise when everyone limps pre-flop
    [Fact]
    public void BigBlind_GetsOptionToRaise_WhenEveryoneLimps()
    {
        var seats     = Enumerable.Range(0, 3).Select(i => MakeSeat(i, 1000_00)).ToList();
        var game      = new GameStateMachine(Guid.NewGuid(), seats, 50, 100);
        var actorLog  = new List<Guid>();
        game.OnEvent += e =>
        {
            if (e.Payload is ActionRequiredPayload p) actorLog.Add(p.PlayerId);
        };
        game.StartHand(0); // dealer=0, SB=1, BB=2, UTG=0

        // UTG and SB both call — BB has NOT yet acted
        for (int i = 0; i < 2; i++)
        {
            var last = actorLog[^1];
            game.ApplyAction(last, ActionType.Call);
        }

        // BB must be prompted next (the option)
        Assert.Equal(seats[2].PlayerId, actorLog[^1]);
        Assert.Equal(GameStatus.PreFlop, game.Status);
    }

    // Regression: post-flop every player must get a chance to act, not just the first
    [Fact]
    public void PostFlop_SecondPlayer_GetsToAct()
    {
        var seats     = Enumerable.Range(0, 2).Select(i => MakeSeat(i, 1000_00)).ToList();
        var game      = new GameStateMachine(Guid.NewGuid(), seats, 50, 100);
        var actorLog  = new List<Guid>();
        game.OnEvent += e =>
        {
            if (e.Payload is ActionRequiredPayload p) actorLog.Add(p.PlayerId);
        };
        game.StartHand(0);
        // Drive pre-flop to completion
        while (game.Status == GameStatus.PreFlop)
            game.ApplyAction(actorLog[^1], ActionType.Call);

        // Now on flop — first actor checks
        Assert.Equal(GameStatus.Flop, game.Status);
        int flopStart = actorLog.Count;
        game.ApplyAction(actorLog[^1], ActionType.Check);

        // Second player must also be prompted on the flop
        Assert.True(actorLog.Count > flopStart + 0,  "Second player was never prompted on flop");
        Assert.Equal(GameStatus.Flop, game.Status); // still on flop until second player acts
    }

    // Regression: pre-flop action starts at UTG (seat after BB), not at SB
    [Fact]
    public void PreFlop_ActionStartsAtUTG_NotSB()
    {
        // 4 players: dealer=0, SB=1, BB=2, UTG=3
        var seats    = Enumerable.Range(0, 4).Select(i => MakeSeat(i, 1000_00)).ToList();
        var game     = new GameStateMachine(Guid.NewGuid(), seats, 50, 100);
        Guid? first  = null;
        game.OnEvent += e =>
        {
            if (first is null && e.Payload is ActionRequiredPayload p) first = p.PlayerId;
        };
        game.StartHand(0);
        Assert.Equal(seats[3].PlayerId, first); // seat 3 = UTG
    }
}

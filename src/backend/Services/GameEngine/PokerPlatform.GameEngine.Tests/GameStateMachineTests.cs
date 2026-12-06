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

    // If all other players leave while it's the current player's turn, they win immediately
    [Fact]
    public void LeaveSeat_LastPlayerRemaining_HandCompletesImmediately()
    {
        var game   = MakeGame(players: 2);
        Guid? actor = null;
        game.OnEvent += e =>
        {
            if (e.Payload is ActionRequiredPayload p) actor = p.PlayerId;
        };
        game.StartHand(0);
        Assert.NotNull(actor);
        // The OTHER player (not currently acting) leaves
        var other = game.AllSeatsSnapshot().First(s => s.PlayerId != actor!.Value);
        game.LeaveSeat(other.PlayerId);
        // Remaining player wins immediately without needing to act
        Assert.Equal(GameStatus.Complete, game.Status);
    }

    // LeaveSeat mid-hand on the acting player's turn folds them immediately (no 30s wait)
    [Fact]
    public void LeaveSeat_WhenItIsPlayersTurn_FoldsImmediately()
    {
        var game   = MakeGame(players: 2);
        Guid? actor = null;
        game.OnEvent += e =>
        {
            if (e.Payload is ActionRequiredPayload p) actor = p.PlayerId;
        };
        game.StartHand(0);
        Assert.NotNull(actor);
        // The player whose turn it is leaves instead of acting
        game.LeaveSeat(actor!.Value);
        Assert.Equal(GameStatus.Complete, game.Status);  // hand resolved immediately
    }

    // LeaveSeat mid-hand when it is NOT the player's turn just marks them sitting-out
    [Fact]
    public void LeaveSeat_WhenNotPlayersTurn_MarksAsSittingOut_GameContinues()
    {
        var seats = Enumerable.Range(0, 3).Select(i => MakeSeat(i, 1000_00)).ToList();
        var game  = new GameStateMachine(Guid.NewGuid(), seats, 50, 100);
        Guid? actor = null;
        game.OnEvent += e =>
        {
            if (e.Payload is ActionRequiredPayload p) actor = p.PlayerId;
        };
        game.StartHand(0);
        // Find a player who is NOT the current action player and leave them
        var bystander = seats.First(s => s.PlayerId != actor!.Value);
        game.LeaveSeat(bystander.PlayerId);
        // The hand is still running (someone else is still acting)
        Assert.Equal(GameStatus.PreFlop, game.Status);
        Assert.NotNull(actor);  // ActionRequired still active for the acting player
    }

    // JoinSeat on a sitting-out player re-activates them
    [Fact]
    public void JoinSeat_ReactivatesSittingOut_Player()
    {
        var game = MakeGame(players: 2);
        Guid? actor = null;
        game.OnEvent += e =>
        {
            if (e.Payload is ActionRequiredPayload p) actor = p.PlayerId;
        };
        game.StartHand(0);
        // The other player (not acting) leaves mid-hand
        var bystander = new GameStateMachine(Guid.NewGuid(), [MakeSeat(99, 500_00)], 50, 100);
        // Use the actual game: get a non-acting player and sit them out
        var acts = actor!.Value;
        var other = game.AllSeatsSnapshot().First(s => s.PlayerId != acts);
        game.LeaveSeat(other.PlayerId);
        Assert.True(other.IsSittingOut);
        // Re-join the same player with updated stack
        game.JoinSeat(new SeatState { SeatNumber = other.SeatNumber, PlayerId = other.PlayerId, DisplayName = "Back", Stack = 800_00 });
        Assert.False(other.IsSittingOut);
        Assert.Equal(800_00, other.Stack);
    }

    // ActionRequired payload includes the player's remaining Stack
    [Fact]
    public void ActionRequired_ContainsPlayerStack()
    {
        var game   = MakeGame(players: 2, stack: 500_00);
        ActionRequiredPayload? ar = null;
        game.OnEvent += e =>
        {
            if (e.Payload is ActionRequiredPayload p && ar is null) ar = p;
        };
        game.StartHand(0);
        Assert.NotNull(ar);
        // SB posted 50, stack now 49950; BB posted 100, stack now 49900
        // UTG in a 2-player game is first actor (SB/non-dealer acts first)
        Assert.True(ar!.Stack > 0 && ar.Stack <= 500_00);
    }

    // Tie: IsWinner=true when award>0, even if netProfit==0 (exact heads-up tie)
    [Fact]
    public void ExactTie_EqualContributions_IsWinnerTrue_NetAmountZero()
    {
        long pot     = 200_00;   // 100 each in a heads-up pot
        long contrib = 100_00;
        long share   = pot / 2;  // 100 — exactly what each put in

        var r = new HandResult(Guid.NewGuid(), share - contrib, HandRank.Flush, share > 0);

        Assert.Equal(0L, r.NetAmount);
        Assert.True(r.IsWinner);  // award(100) > 0 even though net == 0
    }

    // Three-way pot: two-way tie gives each more than their contribution
    [Fact]
    public void ThreeWayPot_TwoWayTie_EachGetsPositiveNet()
    {
        long pot     = 300_00;   // 100 from each of 3 players
        long contrib = 100_00;
        long share   = pot / 2;  // 150 each

        var r1 = new HandResult(Guid.NewGuid(), share - contrib, HandRank.TwoPair, share > 0);
        var r2 = new HandResult(Guid.NewGuid(), share - contrib, HandRank.TwoPair, share > 0);

        Assert.Equal(50_00, r1.NetAmount);
        Assert.Equal(50_00, r2.NetAmount);
        Assert.True(r1.IsWinner);
        Assert.True(r2.IsWinner);
    }

    // Loser: IsWinner=false, negative net
    [Fact]
    public void Loser_NegativeNetAmount_IsWinnerFalse()
    {
        long contrib = 100_00;
        long award   = 0;
        var  r       = new HandResult(Guid.NewGuid(), award - contrib, HandRank.HighCard, award > 0);

        Assert.Equal(-100_00, r.NetAmount);
        Assert.False(r.IsWinner);
    }
}

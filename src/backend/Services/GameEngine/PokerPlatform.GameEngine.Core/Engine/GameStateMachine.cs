using PokerPlatform.Domain.Cards;
using PokerPlatform.Domain.Enums;
using PokerPlatform.GameEngine.Core.Engine;
using PokerPlatform.GameEngine.Core.Models;

namespace PokerPlatform.GameEngine.Core.Engine;

public sealed class GameStateMachine
{
    private readonly Deck            _deck            = new();
    private readonly HandEvaluator   _evaluator       = new();
    private readonly List<SeatState> _seats;
    private readonly long            _smallBlind;
    private readonly long            _bigBlind;
    private readonly TimeSpan        _actionTimeout;

    private List<Card>  _communityCards = [];
    private Dictionary<Guid, Card[]> _holeCards = [];
    private int         _dealerIndex;
    private int         _actionIndex;
    private int         _bbIndex;          // big blind seat index, set each hand
    private long        _currentBet;
    private long        _lastRaiseIncrement;
    private GameStatus  _status = GameStatus.Waiting;
    private DateTimeOffset _actionDeadline;
    // Tracks which players have voluntarily acted in the current betting round
    private readonly HashSet<Guid> _actedThisRound = [];
    // Accumulates total chips committed across all streets so Showdown sees the full pot
    private readonly Dictionary<Guid, long> _streetBets = [];

    public GameStatus Status    => _status;
    public Guid       TableId   { get; }
    public long       HandNumber { get; private set; }

    // Returns live seats so simulation loop can rebuy bust players between hands
    public IReadOnlyList<SeatState> ActiveSeatsSnapshot() => _seats.AsReadOnly();
    // Includes sitting-out players so the loop can remove them after a hand ends
    public IReadOnlyList<SeatState> AllSeatsSnapshot() => _seats.AsReadOnly();
    // Exposed so ProcessBotActionAsync can detect stale auto-folds across streets
    public DateTimeOffset CurrentActionDeadline => _actionDeadline;

    // Add a player between hands; if they're already seated but sitting-out (left mid-hand), re-activates them
    public void JoinSeat(SeatState seat)
    {
        var existing = _seats.FirstOrDefault(s => s.PlayerId == seat.PlayerId);
        if (existing is not null)
        {
            if (existing.IsSittingOut)
            {
                existing.Stack        = seat.Stack;
                existing.DisplayName  = seat.DisplayName;
                existing.IsSittingOut = false;
            }
            return;
        }
        _seats.Add(seat);
    }

    // Remove a player; folds immediately if it's their turn, otherwise marks sitting-out so action skips them
    public void LeaveSeat(Guid playerId)
    {
        var seat = _seats.FirstOrDefault(s => s.PlayerId == playerId);
        if (seat is null) return;
        if (_status == GameStatus.Waiting || _status == GameStatus.Complete)
        {
            _seats.Remove(seat);
        }
        else
        {
            seat.IsSittingOut = true;
            if (_status != GameStatus.Showdown && _seats[_actionIndex].PlayerId == playerId)
                AutoFold(seat);
            // Last player standing — resolve immediately so they don't sit watching a frozen timer
            else if (_status != GameStatus.Showdown && ActiveSeats().Count() <= 1)
                AdvanceAction();
        }
    }

    public event Action<GameEvent>? OnEvent;

    public GameStateMachine(
        Guid tableId,
        IEnumerable<SeatState> seats,
        long smallBlind,
        long bigBlind,
        TimeSpan? actionTimeout = null)
    {
        TableId        = tableId;
        _seats         = seats.ToList();
        _smallBlind    = smallBlind;
        _bigBlind      = bigBlind;
        _actionTimeout = actionTimeout ?? TimeSpan.FromSeconds(30);
    }

    public void StartHand(int dealerSeatIndex)
    {
        if (_seats.Count(s => !s.IsSittingOut && s.Stack > 0) < 2)
            throw new InvalidOperationException("Need at least 2 active players.");

        HandNumber++;
        _deck.Shuffle();
        _communityCards  = [];
        _holeCards       = [];
        _streetBets.Clear();
        _dealerIndex     = dealerSeatIndex;
        _currentBet      = 0;
        _lastRaiseIncrement = _bigBlind;

        foreach (var s in _seats)
        {
            s.CurrentBet = 0;
            s.IsFolded   = false;
            s.IsAllIn    = false;
        }
        _actedThisRound.Clear();

        PostBlinds();
        DealHoleCards();
        _status = GameStatus.PreFlop;
        // Pre-flop starts at UTG (seat after BB); in heads-up this is the SB/non-dealer
        _actionIndex = GetNextActiveIndex(_bbIndex);

        // Broadcast table state so spectators/new joiners can populate the view
        OnEvent?.Invoke(new GameEvent(GameEventType.GameStarted, TableId, HandNumber,
            new GameStartedPayload(
                HandNumber, _seats[_dealerIndex].SeatNumber, _smallBlind, _bigBlind,
                _seats.Where(s => !s.IsSittingOut)
                      .Select(s => new SeatSnapshot(s.SeatNumber, s.PlayerId, s.DisplayName, s.Stack))
                      .ToList())));

        PublishActionRequired();
    }

    public ActionResult ApplyAction(Guid playerId, ActionType action, long amount = 0)
    {
        // Reject any action on a finished or not-yet-started game
        if (_status == GameStatus.Complete || _status == GameStatus.Showdown || _status == GameStatus.Waiting)
            return ActionResult.InvalidAction;

        var seat = _seats.FirstOrDefault(s => s.PlayerId == playerId)
                   ?? throw new InvalidOperationException("Player not at this table.");

        if (_seats[_actionIndex].PlayerId != playerId)
            return ActionResult.NotYourTurn;

        if (DateTimeOffset.UtcNow > _actionDeadline)
        {
            AutoFold(seat);
            return ActionResult.TimedOut;
        }

        switch (action)
        {
            case ActionType.Fold:
                // No-op if this player is the only one left who could win (all others already folded/left)
                if (!ActiveSeats().Any(s => s.PlayerId != playerId)) break;
                seat.IsFolded = true;
                break;

            case ActionType.Check:
                if (_currentBet > seat.CurrentBet)
                    return ActionResult.InvalidAction;
                _actedThisRound.Add(playerId);
                break;

            case ActionType.Call:
                long callAmount = Math.Min(_currentBet - seat.CurrentBet, seat.Stack);
                seat.Stack      -= callAmount;
                seat.CurrentBet += callAmount;
                if (seat.Stack == 0) seat.IsAllIn = true;
                _actedThisRound.Add(playerId);
                break;

            case ActionType.Raise:
                long minRaise = _currentBet + _lastRaiseIncrement;
                if (amount < minRaise && amount < seat.Stack + seat.CurrentBet)
                    return ActionResult.InvalidAction;
                long raiseTotal = Math.Min(amount, seat.Stack + seat.CurrentBet);
                _lastRaiseIncrement = raiseTotal - _currentBet;
                _currentBet         = raiseTotal;
                seat.Stack         -= raiseTotal - seat.CurrentBet;
                seat.CurrentBet     = raiseTotal;
                if (seat.Stack == 0) seat.IsAllIn = true;
                _actedThisRound.Clear(); // raise reopens action for everyone else
                _actedThisRound.Add(playerId);
                break;

            case ActionType.AllIn:
                long allInTotal = seat.Stack + seat.CurrentBet;
                if (allInTotal > _currentBet)
                {
                    _lastRaiseIncrement = allInTotal - _currentBet;
                    _currentBet         = allInTotal;
                    _actedThisRound.Clear(); // all-in that raises reopens action
                }
                seat.CurrentBet += seat.Stack;
                seat.Stack       = 0;
                seat.IsAllIn     = true;
                _actedThisRound.Add(playerId);
                break;
        }

        OnEvent?.Invoke(new GameEvent(GameEventType.PlayerActed, TableId, HandNumber,
            new PlayerActedPayload(playerId, action, amount, _status)));

        AdvanceAction();
        return ActionResult.Ok;
    }

    private void PostBlinds()
    {
        int sbIndex = GetNextActiveIndex(_dealerIndex);
        int bbIndex = GetNextActiveIndex(sbIndex);
        _bbIndex = bbIndex;

        PostBlind(_seats[sbIndex], _smallBlind);
        PostBlind(_seats[bbIndex], _bigBlind);
        _currentBet         = _bigBlind;
        _lastRaiseIncrement = _bigBlind;
    }

    private void PostBlind(SeatState seat, long amount)
    {
        long post       = Math.Min(amount, seat.Stack);
        seat.Stack     -= post;
        seat.CurrentBet = post;
        if (seat.Stack == 0) seat.IsAllIn = true;
    }

    private void DealHoleCards()
    {
        foreach (var seat in ActiveSeats())
            _holeCards[seat.PlayerId] = [_deck.Deal(), _deck.Deal()];

        OnEvent?.Invoke(new GameEvent(GameEventType.HoleCardsDealt, TableId, HandNumber,
            new HoleCardsDealtPayload(_holeCards.AsReadOnly())));
    }

    private void AdvanceAction()
    {
        // If all but one player has folded, end the hand immediately
        if (ActiveSeats().Count() <= 1)
        {
            AdvanceStreet();
            return;
        }

        int next = GetNextActiveIndex(_actionIndex);

        // Check if betting round is complete (everyone has acted and matched the bet)
        if (IsRoundComplete())
        {
            AdvanceStreet();
            return;
        }

        _actionIndex = next;
        PublishActionRequired();
    }

    private bool IsRoundComplete()
    {
        var active = ActiveSeats().Where(s => !s.IsAllIn).ToList();
        if (active.Count == 0) return true;
        // Every non-all-in player must have both matched the bet and voluntarily acted this round
        return active.All(s => s.CurrentBet == _currentBet && _actedThisRound.Contains(s.PlayerId));
    }

    private void AdvanceStreet()
    {
        _actedThisRound.Clear();
        // Accumulate this street's bets into the running total before resetting
        foreach (var s in _seats)
            if (s.CurrentBet > 0)
                _streetBets[s.PlayerId] = (_streetBets.TryGetValue(s.PlayerId, out var prev) ? prev : 0) + s.CurrentBet;

        foreach (var s in _seats) s.CurrentBet = 0;
        _currentBet         = 0;
        _lastRaiseIncrement = _bigBlind;

        // If only one player left, end immediately
        if (ActiveSeats().Count() <= 1)
        {
            Showdown();
            return;
        }

        switch (_status)
        {
            case GameStatus.PreFlop:
                _deck.Burn();
                _communityCards.AddRange([_deck.Deal(), _deck.Deal(), _deck.Deal()]);
                _status = GameStatus.Flop;
                break;
            case GameStatus.Flop:
                _deck.Burn();
                _communityCards.Add(_deck.Deal());
                _status = GameStatus.Turn;
                break;
            case GameStatus.Turn:
                _deck.Burn();
                _communityCards.Add(_deck.Deal());
                _status = GameStatus.River;
                break;
            case GameStatus.River:
                Showdown();
                return;
        }

        OnEvent?.Invoke(new GameEvent(GameEventType.StreetAdvanced, TableId, HandNumber,
            new StreetAdvancedPayload(_status, _communityCards.ToArray())));

        _actionIndex = GetNextActiveIndex(_dealerIndex);
        PublishActionRequired();
    }

    private void Showdown()
    {
        _status = GameStatus.Showdown;

        // Restore cumulative street bets + any remaining current bets so PotCalculator sees the full pot
        foreach (var s in _seats)
        {
            var accumulated = _streetBets.TryGetValue(s.PlayerId, out var prev) ? prev : 0;
            s.CurrentBet += accumulated;
        }

        var activePlayers = ActiveSeats().ToList();
        var pots          = PotCalculator.Calculate(_seats);
        var results       = new List<HandResult>();

        foreach (var pot in pots)
        {
            var contenders = pot.EligiblePlayers
                .Select(id => activePlayers.FirstOrDefault(s => s.PlayerId == id))
                .Where(s => s != null)
                .ToList();

            if (contenders.Count == 0)
            {
                // All eligible players left — award to the last active player (last player standing wins)
                if (activePlayers.Count > 0)
                {
                    activePlayers[0].Stack += pot.Amount;
                    results.Add(new HandResult(activePlayers[0].PlayerId, pot.Amount, null, true));
                }
                continue;
            }

            if (contenders.Count == 1)
            {
                var winner = contenders[0]!;
                winner.Stack += pot.Amount;
                results.Add(new HandResult(winner.PlayerId, pot.Amount, null, true));
                continue;
            }

            // Find best hand among contenders
            var evaluations = contenders.Select(s => new
            {
                Seat = s!,
                Eval = _evaluator.Evaluate([.._holeCards[s!.PlayerId], .._communityCards])
            }).ToList();

            var best     = evaluations.Max(e => e.Eval);
            var winners  = evaluations.Where(e => e.Eval.CompareTo(best) == 0).ToList();
            long share   = pot.Amount / winners.Count;
            long leftover = pot.Amount % winners.Count;

            for (int i = 0; i < winners.Count; i++)
            {
                long award = share + (i == 0 ? leftover : 0);
                winners[i].Seat.Stack += award;
                results.Add(new HandResult(winners[i].Seat.PlayerId, award, winners[i].Eval.Rank, true));
            }

            // Losers
            foreach (var e in evaluations.Where(e => e.Eval.CompareTo(best) < 0))
                results.Add(new HandResult(e.Seat.PlayerId, 0, e.Eval.Rank, false));
        }

        // Capture each player's total contribution BEFORE chip distribution (CurrentBet = restored total)
        var playerContributions = _seats.ToDictionary(s => s.PlayerId, s => s.CurrentBet);

        // Aggregate per-player awards across all pots, then subtract own contribution for net profit
        var awardsPerPlayer = results.GroupBy(r => r.PlayerId)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.NetAmount));

        var finalResults = _seats.Select(s =>
        {
            var award        = awardsPerPlayer.GetValueOrDefault(s.PlayerId, 0L);
            var contribution = playerContributions.GetValueOrDefault(s.PlayerId, 0L);
            var netProfit    = award - contribution;
            var handRank     = results.FirstOrDefault(r => r.PlayerId == s.PlayerId && r.HandRank.HasValue)?.HandRank;
            return new HandResult(s.PlayerId, netProfit, handRank, award > 0);
        }).ToList();

        _status = GameStatus.Complete;

        // Final stacks after pot distribution — sent so the frontend can display correct totals immediately
        var finalStacks = (IReadOnlyDictionary<Guid, long>)
            _seats.ToDictionary(s => s.PlayerId, s => s.Stack);

        // Build showdown hands: expose hole cards for every player who reached showdown
        var showdownHands = activePlayers.Count > 1
            ? (IReadOnlyDictionary<Guid, Domain.Cards.Card[]>)
              activePlayers.ToDictionary(s => s.PlayerId, s => _holeCards[s.PlayerId])
            : null;

        OnEvent?.Invoke(new GameEvent(GameEventType.HandComplete, TableId, HandNumber,
            new HandCompletePayload(finalResults.AsReadOnly(), _communityCards.ToArray(), _bigBlind, showdownHands, playerContributions, finalStacks)));
    }

    private void AutoFold(SeatState seat)
    {
        seat.IsFolded = true;
        OnEvent?.Invoke(new GameEvent(GameEventType.PlayerActed, TableId, HandNumber,
            new PlayerActedPayload(seat.PlayerId, ActionType.Fold, 0L, _status, AutoFolded: true)));
        AdvanceAction();
    }

    private void PublishActionRequired()
    {
        _actionDeadline = DateTimeOffset.UtcNow.Add(_actionTimeout);
        var seat        = _seats[_actionIndex];
        var validActions = GetValidActions(seat);

        OnEvent?.Invoke(new GameEvent(GameEventType.ActionRequired, TableId, HandNumber,
            new ActionRequiredPayload(
                PlayerId:     seat.PlayerId,
                ValidActions: validActions,
                CallAmount:   Math.Min(_currentBet - seat.CurrentBet, seat.Stack),
                MinRaise:     _currentBet + _lastRaiseIncrement,
                MaxRaise:     seat.Stack + seat.CurrentBet,
                Stack:        seat.Stack,
                TimeoutAt:    _actionDeadline
            )));
    }

    private ActionType[] GetValidActions(SeatState seat)
    {
        var actions = new List<ActionType> { ActionType.Fold, ActionType.AllIn };
        if (_currentBet == seat.CurrentBet) actions.Add(ActionType.Check);
        else                                actions.Add(ActionType.Call);
        if (seat.Stack > _currentBet - seat.CurrentBet + _lastRaiseIncrement)
            actions.Add(ActionType.Raise);
        return [.. actions];
    }

    private IEnumerable<SeatState> ActiveSeats() =>
        _seats.Where(s => !s.IsFolded && !s.IsSittingOut && (s.Stack > 0 || s.IsAllIn));

    private int GetNextActiveIndex(int from)
    {
        int i = (from + 1) % _seats.Count;
        while (i != from)
        {
            if (!_seats[i].IsFolded && !_seats[i].IsSittingOut && (_seats[i].Stack > 0 || _seats[i].IsAllIn))
                return i;
            i = (i + 1) % _seats.Count;
        }
        return from;
    }

}

public enum ActionResult { Ok, NotYourTurn, InvalidAction, TimedOut }

public enum GameEventType
{
    GameStarted, HoleCardsDealt, StreetAdvanced, PlayerActed, ActionRequired, PotUpdated, HandComplete
}

public sealed record GameEvent(GameEventType Type, Guid TableId, long HandNumber, object Payload);
public sealed record HandResult(Guid PlayerId, long NetAmount, Domain.Enums.HandRank? HandRank, bool IsWinner);

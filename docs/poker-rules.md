# Caesars Poker — Game Rules

## Game Format

**Texas Hold'em No-Limit Ring Games** — the only format currently supported.

---

## Table Types

| Type | Description |
|------|-------------|
| **Ring** | A continuous cash game. Players can sit down and leave at any time, buying in for chips they can cash out. There is no fixed start or end — the table runs indefinitely. All current tables are Ring games. |
| **Tournament** | Players pay a fixed entry fee and receive an equal starting chip stack. Play continues until one player holds all the chips. Prize money is distributed to the top finishers. Players cannot rebuy once eliminated. *(Not yet available)* |
| **Sit & Go** | A mini-tournament that starts automatically as soon as all seats at the table are filled. Faster than a full tournament, typically single-table with 6–9 players. *(Not yet available)* |

---

## Lobby Terms

| Term | Meaning |
|------|---------|
| **Blinds (SB/BB)** | The two forced bets posted before cards are dealt. SB = Small Blind (half the big blind), BB = Big Blind. These rotate clockwise each hand to ensure everyone contributes equally. |
| **Buy-in** | The amount of chips you bring to the table. Must be between the table's Min and Max buy-in. Your buy-in converts to a chip stack you play with. |
| **Min / Max Buy-in** | The allowed range for your starting chip stack at that table. The Min is typically 20× the big blind; the Max is 100× the big blind. |
| **Seats Available** | How many of the 6 seats at the table are currently empty and open to join. |
| **Players** | How many seats are currently occupied (by humans or bots). |

---

## Table Configuration

| Tier | Blinds (SB/BB) | Min Buy-in | Max Buy-in | Seats |
|------|---------------|------------|------------|-------|
| Beginner | $0.10 / $0.20 | $4 | $20 | 6 |
| Low Stakes | $0.25 / $0.50 | $10 | $50 | 6 |
| Mid Stakes | $0.50 / $1.00 | $20 | $100 | 6 |
| High Stakes | $1.00 / $2.00 | $40 | $200 | 6 |
| VIP | $2.50 / $5.00 | $100 | $500 | 6 |
| Nosebleed | $5.00 / $10.00 | $200 | $1,000 | 6 |

All amounts are stored in **cents** internally (e.g. BB of `100` = $1.00).

---

## Hand Progression

Each hand goes through these streets in order:

1. **Pre-Flop** — 2 hole cards dealt privately to each player; small blind and big blind posted automatically; action starts left of the big blind
2. **Flop** — 3 community cards revealed; action starts left of the dealer button
3. **Turn** — 1 community card revealed; action starts left of the dealer button
4. **River** — 1 community card revealed; action starts left of the dealer button
5. **Showdown** — all active players reveal their hole cards; best 5-card hand wins

If all players but one fold at any point, the remaining player wins immediately — no showdown, hand stays hidden.

---

## Blinds & Dealer Button

- The **dealer button** rotates one seat clockwise each hand
- The player immediately left of the dealer posts the **small blind** (SB = BigBlind / 2)
- The player immediately left of the SB posts the **big blind** (BB)
- Blinds are posted automatically before cards are dealt; both count toward that player's total bet for the round

---

## Player Actions

| Action | When Available | Rule |
|--------|---------------|------|
| **Fold** | Always | Discard hand; forfeit all chips in pot |
| **Check** | Only when no bet is facing you (`currentBet == yourBet`) | Pass action without betting |
| **Call** | When a bet is facing you | Match the current bet (capped at your stack — goes all-in) |
| **Raise** | When you have chips beyond the call amount + minimum raise increment | Increase the current bet; minimum raise = previous bet + last raise increment |
| **All-In** | Always | Commit your entire stack; triggers side-pot calculation if stack < current bet |

---

## Raise Rules

- **Minimum raise** = current bet + last raise increment (initially = big blind)
- **Maximum raise** = your entire stack (no-limit)
- A sub-minimum raise is only allowed as an all-in
- Each raise resets the action — all previous actors may re-raise

---

## Action Timeout

- Each player has **30 seconds** to act (default)
- At speed multiplier `N×`, the timeout scales to `30 / N` seconds
- If a player does not act within the timeout, they are **automatically folded**

---

## Side Pots

If a player goes all-in for less than the current bet, a **side pot** is created. The all-in player is eligible for the main pot only. Additional callers contest the side pot among themselves. The `PotCalculator` handles this automatically; multiple pots can exist in one hand.

---

## Showdown Rules

- If two or more players are still active when the river betting ends, all of them **must show their hole cards**
- The player with the best 5-card hand (choosing any 5 from their 2 hole cards + 5 community cards) wins the pot
- In case of an exact tie the pot is split equally; any odd chip goes to the first player left of the dealer
- If a player folded at any point before showdown, their cards **are not revealed** (they may muck)

---

## Hand Rankings (highest to lowest)

| Rank | Name | Description |
|------|------|-------------|
| 9 | **Royal Flush** | A K Q J T of the same suit |
| 8 | **Straight Flush** | Five consecutive cards of the same suit |
| 7 | **Four of a Kind** | Four cards of the same rank |
| 6 | **Full House** | Three of a kind + a pair |
| 5 | **Flush** | Any five cards of the same suit |
| 4 | **Straight** | Five consecutive cards (A can be high or low) |
| 3 | **Three of a Kind** | Three cards of the same rank |
| 2 | **Two Pair** | Two different pairs |
| 1 | **One Pair** | Two cards of the same rank |
| 0 | **High Card** | None of the above; highest card plays |

---

## Winning & Chip Distribution

1. Pot(s) are calculated after all streets complete or after everyone but one folds
2. Each pot is awarded to the best hand among its eligible players
3. Chips are added directly to the winner's stack
4. `HandResult` records are broadcast to all clients with: player ID, net amount won/lost, hand rank, and winner flag

---

## Sitting Out & Rebuy

- A player with a stack of **0** after a hand ends is considered bust
- In simulation mode, bust bots are automatically **rebuyed** to `botsPerTable × $10` before the next hand
- Human players must manually rebuy via the Cashier before rejoining

---

## Table Status Lifecycle

```
Waiting → PreFlop → Flop → Turn → River → Showdown → Complete → (next hand) PreFlop
```

A table stays in `Waiting` until at least 2 active players with chips are seated.

---

## Glossary of In-Game Terms

| Term | Meaning |
|------|---------|
| **Dealer Button (D)** | A marker that rotates clockwise after each hand, indicating the nominal dealer. The player with the button acts last post-flop, which is the most advantageous position. |
| **SB (Small Blind)** | The player immediately to the left of the dealer button. Posts half the big blind automatically before cards are dealt. Acts second pre-flop. |
| **BB (Big Blind)** | The player two seats to the left of the dealer button. Posts the full big blind automatically. Acts last pre-flop but first post-flop. |
| **UTG (Under the Gun)** | The first player to act pre-flop, sitting immediately to the left of the big blind. Considered a weak position because you must act with no information. |
| **Pre-Flop** | The first betting round. Each player holds 2 private hole cards. Action starts with UTG. |
| **Flop** | The second betting round. Three community cards are revealed face-up in the centre. |
| **Turn** | The third betting round. A fourth community card is added. |
| **River** | The fourth and final betting round. The fifth and last community card is revealed. |
| **Showdown** | After all river betting is complete (with 2+ active players), remaining players reveal their hole cards to determine the winner. |
| **Hole Cards** | Your two private cards, visible only to you. Other players see them face-down. At showdown they are revealed to everyone. |
| **Community Cards (Board)** | The five cards dealt face-up in the centre of the table, shared by all players. You use any combination of your 2 hole cards and the 5 community cards to make the best 5-card hand. |
| **Pot** | The total chips in play for the current hand, contributed by all players' bets and blinds. |
| **Stack** | Your current chip count at the table. |
| **All-In** | Betting your entire remaining stack. If you can't match a bet fully, you go all-in and can only win a portion of the pot (the main pot). |
| **Fold** | Discard your hand and forfeit any chips already bet. You take no further action in this hand. |
| **Check** | Pass the action to the next player without betting. Only available when no bet is currently facing you. |
| **Call** | Match the current bet to stay in the hand. |
| **Raise** | Increase the current bet. All players who have already called must respond (call the raise, re-raise, or fold). |
| **Side Pot** | When a player goes all-in for less than the full bet, additional chips contested by the other players form a separate side pot that the all-in player cannot win. |
| **BB/100** | Win rate measured in big blinds won per 100 hands. A positive number means profit; a negative number means loss. E.g. BB/100 = 5 means winning 5 big blinds per 100 hands on average. |
| **VPIP** | Voluntarily Put Money In Pot — the % of hands where a player voluntarily called or raised pre-flop (excluding blind posts). A high VPIP (>30%) indicates a loose player; low (<15%) is tight. |
| **PFR** | Pre-Flop Raise — the % of hands where a player raised pre-flop. Combined with VPIP, it describes a player's aggression. PFR close to VPIP = aggressive; much lower = passive caller. |

---

## Bot Player Logic

Each simulation table is populated with two bots selected from five personality profiles. Bots rotate through profiles cyclically (bot 0 → Nit, bot 1 → Tag, bot 2 → Lag, etc.).

### Decision Algorithm

Every time it is a bot's turn, it follows this logic:

```
1. Wait a random "think time" (varies by profile, scaled by speed multiplier)

2. Generate a random hand-strength estimate (0.0–1.0, uniform random)
   — This is intentionally unrealistic; bots do NOT evaluate their actual hole cards.

3. If facing NO bet (can Check or Raise):
     a. If hand-strength > 0.75 AND random < PFR AND Raise is available:
          → Raise to minRaise + 33% of (maxRaise - minRaise)
     b. Else if random < BluffFrequency AND Raise is available:
          → Raise to minRaise  (bluff raise)
     c. Otherwise:
          → Check

4. If facing a BET (must Call, Raise, or Fold):
     a. Compute fold_threshold = max(0, 1 - VPIP - handStrength × 0.4)
        If random < fold_threshold → Fold
     b. Else if hand-strength > 0.80 AND random < AggressionFactor / 10 AND Raise available:
          → Raise to min(minRaise × 3, maxRaise)
     c. Else if Call is available → Call
     d. Else → Fold
```

### Bot Profiles

| Profile | VPIP | PFR | Aggression | Bluff% | Think time (1× speed) | Personality |
|---------|------|-----|-----------|--------|----------------------|-------------|
| **Nit** | 12% | 8% | 1.2 | 2% | 0.5–2.5 s | Extremely tight, rarely enters pots, almost never bluffs |
| **Tag** (Tight-Aggressive) | 22% | 18% | 2.5 | 8% | 0.4–2.0 s | Selective hands, raises often, standard winning style |
| **Lag** (Loose-Aggressive) | 42% | 32% | 3.0 | 20% | 0.3–1.5 s | Plays many hands aggressively, bluffs frequently |
| **CallingStation** | 65% | 5% | 0.5 | 1% | 0.2–1.2 s | Calls almost everything, rarely raises, easy to exploit |
| **Random** | 50% | 50% | 1.0 | 50% | 0.1–0.8 s | Completely random decisions, unpredictable |

### Key Limitations

- **No hand evaluation** — bots use a random number for hand strength rather than evaluating their actual hole cards. A bot with Ace-Ace has the same decision logic as one with 2-7 offsuit.
- **No position awareness** — the same profile parameters apply regardless of whether the bot is in the dealer, blind, or late position.
- **No opponent modelling** — bots do not adapt to other players' tendencies.
- **No bet sizing reads** — bots do not adjust based on the size of the bet they're facing.

These limitations are intentional for a simulation MVP. They produce enough variance to populate the leaderboard and demonstrate the platform, but human players with any real strategy should be able to beat all bot profiles consistently.

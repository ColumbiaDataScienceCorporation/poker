namespace PokerPlatform.Domain.Enums;

public enum TableType   { Ring, Tournament, SitAndGo, Practice }
public enum TableStatus { Waiting, Running, Closed }
public enum GameType    { TexasHoldem }
public enum Street      { PreFlop, Flop, Turn, River }
public enum TransactionType { Deposit, Withdrawal, BuyIn, CashOut, Rake }
public enum TransactionStatus { Pending, Completed, Failed }
public enum BotProfile  { Nit, Tag, Lag, CallingStation, Random }
public enum SimulationMode { Warmup, SteadyState, Spike, Drain, Chaos }

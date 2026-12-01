namespace TrainArena.Game;

/// <summary>Domain scoreboard row for race (mapped to Contracts at Hub edge).</summary>
public sealed record RaceScoreboardEntry(string Nickname, int Score, int AnsweredCount, int Total);

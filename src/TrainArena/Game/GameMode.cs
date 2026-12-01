namespace TrainArena.Game;

/// <summary>Mutually exclusive live-room modes.</summary>
public enum GameMode
{
    Classic = 0,
    Exam = 1,
    AsyncRace = 2,
}

public static class GameModes
{
    /// <summary>Map the two UI switches to a mode; exam and async race cannot be combined.</summary>
    public static GameMode Resolve(bool examMode, bool asyncRaceEnabled) =>
        (examMode, asyncRaceEnabled) switch
        {
            (true, true) => throw new ArgumentException("Exam and AsyncRace are mutually exclusive."),
            (true, false) => GameMode.Exam,
            (false, true) => GameMode.AsyncRace,
            _ => GameMode.Classic,
        };
}

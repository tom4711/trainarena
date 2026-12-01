using TrainArena.Contracts;
using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Application;

/// <summary>Validated room options derived from the host's create-room request.</summary>
public sealed record RoomOptions(
    GameMode Mode,
    PowerUpRoomConfig? PowerUps,
    AutoAdvanceOptions? AutoAdvance,
    IReadOnlyList<string> QuestionTags);

/// <summary>Maps and validates the create-room DTOs (pure, no I/O).</summary>
public static class RoomSetup
{
    public static (RoomOptions? Options, string? Error) FromRequest(
        PowerUpConfigDto? powerUpConfig,
        AutoAdvanceConfigDto? autoAdvance,
        ExamConfigDto? exam,
        AsyncRaceConfigDto? asyncRace)
    {
        var examMode = exam?.Enabled == true;
        var asyncRaceEnabled = asyncRace?.Enabled == true;
        if (asyncRaceEnabled && examMode)
        {
            return (null, GameErrorMessages.For(GameError.RaceExamIncompatible));
        }

        // Exam mode always runs without power-ups, so the power-up settings are ignored there.
        PowerUpRoomConfig? powerUps = null;
        if (!examMode && powerUpConfig is not null)
        {
            var (mapped, mapError) = MapPowerUpConfig(powerUpConfig);
            if (mapError is not null)
            {
                return (null, mapError);
            }

            var validationError = mapped!.Validate();
            if (validationError is not null)
            {
                return (null, validationError);
            }

            powerUps = mapped;
        }

        AutoAdvanceOptions? autoAdvanceOptions = null;
        if (autoAdvance is not null)
        {
            autoAdvanceOptions = new AutoAdvanceOptions
            {
                Enabled = autoAdvance.Enabled,
                DelaySeconds = autoAdvance.DelaySeconds,
            };
            var autoError = autoAdvanceOptions.Validate();
            if (autoError is not null)
            {
                return (null, autoError);
            }
        }

        if (asyncRaceEnabled && autoAdvanceOptions is { Enabled: true })
        {
            return (null, GameErrorMessages.For(GameError.RaceAutoAdvanceIncompatible));
        }

        // The tag filter applies whenever tags are set (also outside exam mode).
        IReadOnlyList<string> tags = exam?.Tags is { Count: > 0 }
            ? exam.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t.Trim()).ToList()
            : [];

        var mode = examMode ? GameMode.Exam : asyncRaceEnabled ? GameMode.Race : GameMode.Classic;
        return (new RoomOptions(mode, powerUps, autoAdvanceOptions, tags), null);
    }

    private static (PowerUpRoomConfig? Config, string? Error) MapPowerUpConfig(PowerUpConfigDto dto)
    {
        var defaults = PowerUpRoomConfig.CreateDefault();
        Dictionary<PowerUpId, int> starter;
        if (dto.Starter is not null)
        {
            starter = new Dictionary<PowerUpId, int>();
            foreach (var (wire, count) in dto.Starter)
            {
                if (!PowerUpIdParser.TryParse(wire, out var id))
                {
                    return (null, $"{GameErrorMessages.For(GameError.UnknownPowerUp)}: {wire}");
                }

                starter[id] = count;
            }
        }
        else
        {
            starter = new Dictionary<PowerUpId, int>(defaults.Starter);
        }

        return (new PowerUpRoomConfig
        {
            Enabled = dto.Enabled,
            Starter = starter,
            StreakRewardEvery = dto.StreakRewardEvery,
            MaxStackPerType = dto.MaxStackPerType,
            HostEventsEnabled = dto.HostEventsEnabled,
            MaxHostEventPerQuestion = dto.MaxHostEventPerQuestion,
            StreakRewardPool = defaults.StreakRewardPool,
        }, null);
    }
}

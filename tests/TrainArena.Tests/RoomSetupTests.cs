using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Game;
using TrainArena.Game.PowerUps;

namespace TrainArena.Tests;

public class RoomSetupTests
{
    [Fact]
    public void Defaults_ClassicWithoutOptions()
    {
        var (options, error) = RoomSetup.FromRequest(null, null, null, null);
        Assert.Null(error);
        Assert.Equal(GameMode.Classic, options!.Mode);
        Assert.Null(options.PowerUps);
        Assert.Null(options.AutoAdvance);
        Assert.Empty(options.QuestionTags);
    }

    [Fact]
    public void ExamAndAsyncRace_Rejected()
    {
        var (_, error) = RoomSetup.FromRequest(null, null, new ExamConfigDto(true), new AsyncRaceConfigDto(true));
        Assert.Equal(GameErrorMessages.For(GameError.RaceExamIncompatible), error);
    }

    [Fact]
    public void AsyncRaceWithAutoAdvance_Rejected()
    {
        var (_, error) = RoomSetup.FromRequest(null, new AutoAdvanceConfigDto(true, 5), null, new AsyncRaceConfigDto(true));
        Assert.Equal(GameErrorMessages.For(GameError.RaceAutoAdvanceIncompatible), error);
    }

    [Fact]
    public void InvalidAutoAdvanceDelay_Rejected()
    {
        var (_, error) = RoomSetup.FromRequest(null, new AutoAdvanceConfigDto(true, 7), null, null);
        Assert.NotNull(error);
    }

    [Fact]
    public void UnknownStarterPowerUp_Rejected()
    {
        var dto = new PowerUpConfigDto(true, new Dictionary<string, int> { ["nope"] = 1 }, 2, 3, true, 1);
        var (_, error) = RoomSetup.FromRequest(dto, null, null, null);
        Assert.StartsWith(GameErrorMessages.For(GameError.UnknownPowerUp), error);
    }

    [Fact]
    public void ExamMode_IgnoresPowerUps_AndTrimsTags()
    {
        var dto = new PowerUpConfigDto(true, null, 2, 3, true, 1);
        var (options, error) = RoomSetup.FromRequest(dto, null, new ExamConfigDto(true, [" sql ", "", "netz"]), null);
        Assert.Null(error);
        Assert.Equal(GameMode.Exam, options!.Mode);
        Assert.Null(options.PowerUps);
        Assert.Equal(new[] { "sql", "netz" }, options.QuestionTags);
    }

    [Fact]
    public void PowerUps_WithoutStarter_UseDefaultStarter()
    {
        var dto = new PowerUpConfigDto(true, null, 2, 3, true, 1);
        var (options, error) = RoomSetup.FromRequest(dto, null, null, null);
        Assert.Null(error);
        var starter = options!.PowerUps!.Starter;
        foreach (var (id, count) in PowerUpRoomConfig.CreateDefault().Starter)
        {
            Assert.Equal(count, starter[id]);
        }
    }
}

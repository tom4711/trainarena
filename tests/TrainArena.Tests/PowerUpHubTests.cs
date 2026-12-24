using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using TrainArena.Application;
using TrainArena.Contracts;
using TrainArena.Data;
using TrainArena.Game;

namespace TrainArena.Tests;

public class PowerUpHubTests : IClassFixture<TrainArenaWebAppFactory>
{
    private readonly TrainArenaWebAppFactory _factory;

    public PowerUpHubTests(TrainArenaWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task UsePowerUp_FiftyFifty_EmitsPowerUpUsedAndDepletesInventory()
    {
        await using var host = await _factory.ConnectAsync();
        await using var player = await _factory.ConnectAsync();

        var hostRoomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", SeedData.AusbildungBasicsQuizId, null, null, null, null);
        var room = await hostRoomCreated;

        var playerInventoryOnJoin = player.WaitFor<InventoryUpdateMessage>("InventoryUpdate");
        await player.InvokeAsync("JoinRoom", room.Code, "Azubi1");
        var inventoryOnJoin = await playerInventoryOnJoin;
        Assert.Equal(1, inventoryOnJoin.Counts["fifty_fifty"]);

        var playerQuestion = player.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");
        await playerQuestion;

        var powerUpUsed = player.WaitFor<PowerUpUsedMessage>("PowerUpUsed");
        var inventoryAfterUse = player.WaitFor<InventoryUpdateMessage>("InventoryUpdate");
        await player.InvokeAsync("UsePowerUp", "fifty_fifty", null);

        var used = await powerUpUsed;
        Assert.True(used.Ok);
        Assert.Equal("fifty_fifty", used.PowerUpId);
        Assert.NotNull(used.MaskedWrongIndexes);
        Assert.Equal(2, used.MaskedWrongIndexes!.Length);

        var inventory = await inventoryAfterUse;
        Assert.Equal(0, inventory.Counts["fifty_fifty"]);
    }

    [Fact]
    public async Task UsePowerUp_AfterAnswer_EmitsPowerUpError()
    {
        await using var host = await _factory.ConnectAsync();
        await using var player1 = await _factory.ConnectAsync();
        await using var player2 = await _factory.ConnectAsync();

        var hostRoomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", SeedData.AusbildungBasicsQuizId, null, null, null, null);
        var room = await hostRoomCreated;

        await player1.InvokeAsync("JoinRoom", room.Code, "Azubi1");
        await player2.InvokeAsync("JoinRoom", room.Code, "Azubi2");

        var q1 = player1.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");
        await q1;

        var answerAccepted = player1.WaitFor<AnswerAcceptedMessage>("AnswerAccepted");
        await player1.InvokeAsync("SubmitAnswer", 0, null);
        await answerAccepted;

        var powerUpError = player1.WaitFor<PowerUpErrorMessage>("PowerUpError");
        await player1.InvokeAsync("UsePowerUp", "double", null);
        var err = await powerUpError;

        Assert.Equal(GameErrorMessages.For(GameError.AlreadyAnswered), err.Error);
    }

    [Fact]
    public async Task UsePowerUp_Disrupt_EmitsHitFxAndBlocksWithShield()
    {
        await using var host = await _factory.ConnectAsync();
        await using var attacker = await _factory.ConnectAsync();
        await using var defender = await _factory.ConnectAsync();

        var hostRoomCreated = host.WaitFor<RoomCreatedMessage>("RoomCreated");
        await host.InvokeAsync("CreateRoom", SeedData.AusbildungBasicsQuizId, null, null, null, null);
        var room = await hostRoomCreated;

        await attacker.InvokeAsync("JoinRoom", room.Code, "Ada");
        await defender.InvokeAsync("JoinRoom", room.Code, "Bob");

        var q = attacker.WaitFor<QuestionStartedMessage>("QuestionStarted");
        await host.InvokeAsync("StartGame");
        await q;

        var shieldFx = host.WaitFor<PowerUpFxMessage>("PowerUpFx");
        await defender.InvokeAsync("UsePowerUp", "shield", null);
        var shieldUp = await shieldFx;
        Assert.Equal("shield_up", shieldUp.Kind);

        var launchFx = host.WaitFor<PowerUpFxMessage>("PowerUpFx");
        var used = attacker.WaitFor<PowerUpUsedMessage>("PowerUpUsed");
        await attacker.InvokeAsync("UsePowerUp", "disrupt", "Bob");
        var launch = await launchFx;
        Assert.Equal("attack_launch", launch.Kind);
        Assert.Equal("Ada", launch.ActorNickname);
        Assert.Equal("Bob", launch.TargetNickname);

        var usedMsg = await used;
        Assert.True(usedMsg.Ok);
        Assert.Equal("disrupt", usedMsg.PowerUpId);
        Assert.True(usedMsg.BlockedByShield);
        Assert.Equal("Bob", usedMsg.TargetNickname);
    }
}

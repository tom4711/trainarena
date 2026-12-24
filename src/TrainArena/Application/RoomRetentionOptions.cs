using System.ComponentModel.DataAnnotations;

namespace TrainArena.Application;

/// <summary>Settings for rooms, also from the section <c>TrainArena</c>.</summary>
public sealed class RoomRetentionOptions
{
    /// <summary>How long finished and abandoned rooms stay available for a reconnect.</summary>
    [Range(1, 1440, ErrorMessage = "RoomRetentionMinutes muss zwischen {1} und {2} liegen.")]
    public int RoomRetentionMinutes { get; set; } = 30;

    public TimeSpan Retention => TimeSpan.FromMinutes(RoomRetentionMinutes);
}

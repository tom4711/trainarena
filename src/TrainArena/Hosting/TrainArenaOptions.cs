using System.ComponentModel.DataAnnotations;

namespace TrainArena.Hosting;

/// <summary>
/// Settings from the section <c>TrainArena</c> (<c>appsettings.json</c>, environment, command line).
/// The short environment variables like <c>TRAINARENA_DB</c> are mapped by <see cref="EnvironmentSettings"/>.
/// All of them are listed in the README.
/// </summary>
public sealed class TrainArenaOptions
{
    public const string SectionName = "TrainArena";

    /// <summary>PIN for the host UI and the editor on other devices; empty means host machine only.</summary>
    [RegularExpression(@"\s*(\S.{2,}\S)?\s*", ErrorMessage = "AdminPin (TRAINARENA_ADMIN_PIN) braucht mindestens 4 Zeichen.")]
    public string? AdminPin { get; set; }

    /// <summary>Without a PIN: leave the host UI open to every device. Default inside containers.</summary>
    public bool AdminOpenWithoutPin { get; set; }

    /// <summary>Path of the SQLite file; by default <c>trainarena.db</c> in the data folder.</summary>
    public string? Database { get; set; }

    /// <summary>Folder for the keys that protect editor forms; empty uses the default of ASP.NET Core.</summary>
    public string? KeyDirectory { get; set; }
}

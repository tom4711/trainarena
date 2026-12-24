using TrainArena.Game;

namespace TrainArena.Tests;

/// <summary>Lets tests look at outcome, error and value in one line. The app itself has to check for the error first.</summary>
internal static class ResultDeconstruction
{
    public static void Deconstruct(this Result result, out bool ok, out GameError? error) =>
        (ok, error) = (result.IsOk, result.Error);

    public static void Deconstruct<T>(this Result<T> result, out bool ok, out GameError? error, out T? value) =>
        (ok, error, value) = (result.IsOk, result.Error, result.IsOk ? result.Value : default);
}

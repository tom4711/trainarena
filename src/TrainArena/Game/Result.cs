namespace TrainArena.Game;

/// <summary>Outcome of a step that can be refused: either it worked or there is a <see cref="GameError"/>, never both.</summary>
public sealed class Result
{
    public static readonly Result Success = new(null);

    private Result(GameError? error) => Error = error;

    public bool IsOk => Error is null;

    /// <summary>Why it was refused; null when it worked.</summary>
    public GameError? Error { get; }

    public static implicit operator Result(GameError error) => new(error);

    /// <summary>For values whose static type is an interface, where C# allows no implicit conversion.</summary>
    public static Result<T> Ok<T>(T value) => value;
}

/// <summary><see cref="Result"/> with a value for the case that it worked.</summary>
public sealed class Result<T>
{
    private readonly T? _value;

    private Result(T? value, GameError? error)
    {
        _value = value;
        Error = error;
    }

    public bool IsOk => Error is null;

    /// <inheritdoc cref="Result.Error"/>
    public GameError? Error { get; }

    /// <summary>Only for the successful case: check <see cref="Error"/> first.</summary>
    public T Value => IsOk ? _value! : throw new InvalidOperationException($"No value: {Error}");

    public static implicit operator Result<T>(T value) => new(value, null);

    public static implicit operator Result<T>(GameError error) => new(default, error);
}

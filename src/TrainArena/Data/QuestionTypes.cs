using TrainArena.Data.Entities;

namespace TrainArena.Data;

/// <summary>Where the right answer of a question type comes from.</summary>
public enum SolutionKind
{
    /// <summary>One option, stored in <see cref="Question.CorrectIndex"/>.</summary>
    OneOption,

    /// <summary>A set of options, stored in <see cref="Question.CorrectIndexes"/>.</summary>
    SeveralOptions,

    /// <summary>The options themselves are the solution: their order, or every accepted answer.</summary>
    AllOptions,

    /// <summary>No right answer, no points.</summary>
    None,

    /// <summary>A target number and a tolerance, stored on the question itself.</summary>
    Number,
}

/// <summary>
/// Everything the editor, the validation, the importers and the export need to know about one question
/// type (#105). How a type plays in a room is described by <c>Game.QuestionKindTraits</c>.
/// </summary>
public sealed record QuestionTypeDefinition
{
    public required QuestionDisplayKind Kind { get; init; }

    /// <summary>Name in the editor's type list.</summary>
    public required string DisplayName { get; init; }

    /// <summary>Label on the question card; null shows none.</summary>
    public string? CardLabel { get; init; }

    /// <summary>Name in JSON quiz packs (<c>displayKind</c>).</summary>
    public required string JsonName { get; init; }

    /// <summary>Further names accepted in JSON packs and in the CSV column <c>Typ</c>, lower case.</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];

    public required SolutionKind Solution { get; init; }

    public int MinOptions { get; init; } = QuizRules.MinOptions;
    public int MaxOptions { get; init; } = QuizRules.MaxOptions;
    public string TooFewOptions { get; init; } = "Mindestens zwei Antwortoptionen sind Pflicht.";
    public string TooManyOptions { get; init; } = "Maximal sechs Antwortoptionen erlaubt.";

    /// <summary>Longest allowed option, and the message for longer ones.</summary>
    public int MaxOptionLength { get; init; } = QuizRules.MaxOptionLength;
    public string OptionTooLong { get; init; } = $"Eine Antwortoption darf höchstens {QuizRules.MaxOptionLength} Zeichen haben.";

    /// <summary>The only options this type allows (true/false); null when they are free.</summary>
    public IReadOnlyList<string>? FixedOptions { get; init; }

    /// <summary>Players type the answer, so <see cref="Question.IgnoreCase"/> can apply.</summary>
    public bool HasIgnoreCase { get; init; }

    public bool HasOptions => MaxOptions > 0;
}

/// <summary>The question types TrainArena knows. A new type starts with an entry here.</summary>
public static class QuestionTypes
{
    public static IReadOnlyList<QuestionTypeDefinition> All { get; } =
    [
        new()
        {
            Kind = QuestionDisplayKind.Mc,
            DisplayName = "Multiple Choice",
            JsonName = "mc",
            Solution = SolutionKind.OneOption,
        },
        new()
        {
            Kind = QuestionDisplayKind.TrueFalse,
            DisplayName = "Wahr/Falsch",
            CardLabel = "Wahr/Falsch",
            JsonName = "trueFalse",
            Aliases = ["true_false", "tf", "wahrfalsch", "wahr_falsch"],
            Solution = SolutionKind.OneOption,
            MaxOptions = 2,
            TooManyOptions = "Wahr/Falsch erlaubt genau zwei Optionen.",
            FixedOptions = [QuizRules.TrueLabel, QuizRules.FalseLabel],
        },
        new()
        {
            Kind = QuestionDisplayKind.MultiSelect,
            DisplayName = "Mehrfachauswahl",
            CardLabel = "Mehrfachauswahl",
            JsonName = "multi",
            Aliases = ["multiselect", "multi_select", "mehrfachauswahl"],
            Solution = SolutionKind.SeveralOptions,
        },
        new()
        {
            Kind = QuestionDisplayKind.Ordering,
            DisplayName = "Sortieren",
            CardLabel = "Sortieren · richtige Reihenfolge",
            JsonName = "order",
            Aliases = ["ordering", "sort", "sortieren", "reihenfolge"],
            Solution = SolutionKind.AllOptions,
            MinOptions = 3,
            TooFewOptions = "Sortieren braucht 3 bis 6 Begriffe.",
            TooManyOptions = "Sortieren braucht 3 bis 6 Begriffe.",
        },
        new()
        {
            Kind = QuestionDisplayKind.Text,
            DisplayName = "Code-Output / Freitext",
            CardLabel = "Code-Output · akzeptierte Antworten",
            JsonName = "text",
            Aliases = ["code", "codeoutput", "code_output", "freitext"],
            Solution = SolutionKind.AllOptions,
            MinOptions = 1,
            TooFewOptions = "Mindestens eine richtige Antwort eintragen.",
            TooManyOptions = "Maximal sechs richtige Antworten erlaubt.",
            MaxOptionLength = QuizRules.MaxTypedAnswerLength,
            OptionTooLong = $"Eine Antwort darf höchstens {QuizRules.MaxTypedAnswerLength} Zeichen haben.",
            HasIgnoreCase = true,
        },
        new()
        {
            Kind = QuestionDisplayKind.Poll,
            DisplayName = "Umfrage (ohne Punkte)",
            CardLabel = "Umfrage · ohne Punkte",
            JsonName = "poll",
            Aliases = ["umfrage"],
            Solution = SolutionKind.None,
        },
        new()
        {
            Kind = QuestionDisplayKind.WordCloud,
            DisplayName = "Wortwolke (ohne Punkte)",
            CardLabel = "Wortwolke · ohne Punkte",
            JsonName = "wordcloud",
            Aliases = ["word_cloud", "wortwolke"],
            Solution = SolutionKind.None,
            MinOptions = 0,
            MaxOptions = 0,
        },
        new()
        {
            Kind = QuestionDisplayKind.Estimate,
            DisplayName = "Schätzen",
            CardLabel = "Schätzen · Zahl mit Toleranz",
            JsonName = "estimate",
            Aliases = ["schaetzen", "schätzen", "schaetzung", "schätzung", "estimation"],
            Solution = SolutionKind.Number,
            MinOptions = 0,
            MaxOptions = 0,
        },
    ];

    private static readonly Dictionary<QuestionDisplayKind, QuestionTypeDefinition> ByKind = All.ToDictionary(t => t.Kind);

    private static readonly Dictionary<string, QuestionTypeDefinition> ByName = All
        .SelectMany(t => t.Aliases.Append(t.JsonName).Select(name => (Name: name, Type: t)))
        .ToDictionary(x => x.Name, x => x.Type, StringComparer.OrdinalIgnoreCase);

    public static QuestionTypeDefinition For(QuestionDisplayKind kind) =>
        ByKind.TryGetValue(kind, out var type)
            ? type
            : throw new ArgumentOutOfRangeException(nameof(kind), kind, "Fragetyp ohne Beschreibung in QuestionTypes.");

    /// <summary>
    /// Type for a name from the editor form, a JSON <c>displayKind</c> or a CSV <c>Typ</c>;
    /// missing or unknown → multiple choice.
    /// </summary>
    public static QuestionTypeDefinition Parse(string? name) =>
        ByName.GetValueOrDefault(name?.Trim() ?? "", For(QuestionDisplayKind.Mc));
}

using System.Text;
using TrainArena.Data;
using TrainArena.Data.Entities;
using TrainArena.Images;
using TrainArena.Import;

namespace TrainArena.Tests;

public class QuizJsonImportTests
{
    [Fact]
    public void ParseJson_MapsMcAndTrueFalse()
    {
        var json = """
            {
              "title": "Demo",
              "questions": [
                {
                  "text": "Was ist 1+1?",
                  "displayKind": "mc",
                  "options": ["1", "2", "3", "4"],
                  "correctIndex": 1,
                  "timeLimitSeconds": 15
                },
                {
                  "text": "C# ist statisch typisiert.",
                  "displayKind": "trueFalse",
                  "correctIndex": 0
                }
              ]
            }
            """;

        var result = QuizJsonImport.Parse(json);

        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Questions.Count);
        Assert.Equal(QuestionDisplayKind.Mc, result.Questions[0].Draft.DisplayKind);
        Assert.Equal(1, result.Questions[0].Draft.CorrectIndex);
        Assert.Equal(15, result.Questions[0].Draft.TimeLimitSeconds);
        Assert.Equal(QuestionDisplayKind.TrueFalse, result.Questions[1].Draft.DisplayKind);
        Assert.Equal(["Wahr", "Falsch"], result.Questions[1].Draft.Options);
    }

    [Fact]
    public void ParseJson_AcceptsBareArrayAndCodeFenceText()
    {
        var json = """
            [
              {
                "text": "Wert von x?\n\n```csharp\nint x = 5;\n```",
                "options": ["5", "0"],
                "correctIndex": 0
              }
            ]
            """;

        var result = QuizJsonImport.Parse(json);

        Assert.Empty(result.Errors);
        Assert.Single(result.Questions);
        Assert.Contains("```csharp", result.Questions[0].Draft.Text);
    }

    [Fact]
    public void ParseJson_DecodesBase64Image()
    {
        // 1x1 PNG
        const string pngBase64 =
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";
        var json = $$"""
            {
              "questions": [
                {
                  "text": "Mit Bild?",
                  "options": ["Ja", "Nein", "Vielleicht", "Weiß nicht"],
                  "correctIndex": 0,
                  "image": {
                    "fileName": "dot.png",
                    "contentType": "image/png",
                    "base64": "{{pngBase64}}"
                  }
                }
              ]
            }
            """;

        var result = QuizJsonImport.Parse(json);

        Assert.Empty(result.Errors);
        Assert.Equal(ImageFormat.Png, ImageFormat.Detect(result.Questions[0].Image!.Bytes));
    }

    [Fact]
    public void ParseJson_SkipsFileThatOnlyClaimsToBeAnImage()
    {
        var html = Convert.ToBase64String("<script>alert(1)</script>"u8);
        var json = $$"""
            [{ "text": "Mit Bild?", "options": ["Ja", "Nein"], "correctIndex": 0,
               "image": { "fileName": "x.html", "contentType": "image/png", "base64": "{{html}}" } }]
            """;

        var result = QuizJsonImport.Parse(json);

        Assert.Empty(result.Questions);
        Assert.Contains("Nur Bilder", Assert.Single(result.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void ParseFile_RoutesJsonByExtension()
    {
        var json = """{"questions":[{"text":"Q?","options":["a","b"],"correctIndex":0}]}""";
        var result = QuizImport.ParseFile("pack.json", json);
        Assert.Empty(result.Errors);
        Assert.Single(result.Questions);
    }

    [Fact]
    public void ParseJson_MapsExplanationTagsAndPoints()
    {
        var json = """
            {
              "questions": [
                {
                  "text": "JOIN?",
                  "options": ["A", "B", "C", "D"],
                  "correctIndex": 0,
                  "explanation": "INNER JOIN verknüpft passende Zeilen.",
                  "tags": [" SQL ", "join"],
                  "points": 10
                }
              ]
            }
            """;

        var result = QuizJsonImport.Parse(json);

        Assert.Empty(result.Errors);
        Assert.Equal("INNER JOIN verknüpft passende Zeilen.", result.Questions[0].Draft.Explanation);
        Assert.Equal(["join", "sql"], result.Questions[0].Draft.Tags);
        Assert.Equal(10, result.Questions[0].Draft.Points);
    }

    [Fact]
    public void ParseJson_SampleCsharpPack_Succeeds()
    {
        var path = FindRepoFile("docs/quizzes/csharp-grundlagen-programmierung.json");
        Assert.True(File.Exists(path), path);

        var result = QuizJsonImport.Parse(File.ReadAllText(path, Encoding.UTF8));

        Assert.Empty(result.Errors);
        Assert.True(result.Questions.Count >= 16);
        Assert.Contains(result.Questions, q => q.Draft.Text.Contains("```csharp"));
        Assert.Contains(result.Questions, q => q.Draft.DisplayKind == QuestionDisplayKind.TrueFalse);
        Assert.Contains(result.Questions, q => q.Draft.Tags is { Count: > 0 });
        Assert.Contains(result.Questions, q => !string.IsNullOrWhiteSpace(q.Draft.Explanation));
    }

    private static string FindRepoFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, relativePath));
    }
}

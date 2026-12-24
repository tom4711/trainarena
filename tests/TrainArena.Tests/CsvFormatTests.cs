using System.Text;
using TrainArena.Data;
using TrainArena.Import;

namespace TrainArena.Tests;

/// <summary>CSV files as German Excel writes them (#102).</summary>
public class CsvFormatTests
{
    static CsvFormatTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    [Theory]
    [InlineData(',')]
    [InlineData(';')]
    [InlineData('\t')]
    public void Parse_DetectsDelimiter(char d)
    {
        var csv = string.Join('\n',
            string.Join(d, "Question", "OptionA", "OptionB", "OptionC", "OptionD", "Correct"),
            string.Join(d, "Frage?", "a", "b", "c", "d", "B"));
        var result = QuizImport.Parse(csv);
        Assert.Empty(result.Errors);
        Assert.Equal(1, Assert.Single(result.Questions).Draft.CorrectIndex);
    }

    [Fact]
    public void Parse_SemicolonFile_KeepsCommasAndQuotedSemicolons()
    {
        var result = QuizImport.Parse("sep=;\r\nQuestion;OptionA;OptionB;OptionC;OptionD;Correct;Typ\r\nA, B oder C?;1,5;2,5;3;4;\"A;C\";multi\r\n");
        Assert.Empty(result.Errors);
        var q = Assert.Single(result.Questions).Draft;
        Assert.Equal("A, B oder C?", q.Text);
        Assert.Equal("1,5", q.Options[0]);
        Assert.Equal([0, 2], q.CorrectIndexes!);
    }

    [Fact]
    public void Parse_LineBreakInQuotedCell_KeepsTextAndLineNumbers()
    {
        var result = QuizImport.Parse("Question,OptionA,OptionB,OptionC,OptionD,Correct\r\n\"Was gibt\r\n\"\"x\"\" aus?\",a,b,c,d,A\r\nKaputt,a,b,c,d,Z\r\n");
        Assert.Equal("Was gibt\n\"x\" aus?", Assert.Single(result.Questions).Draft.Text);
        Assert.StartsWith("Zeile 4:", Assert.Single(result.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_UnclosedQuote_SkipsOnlyThatLine()
    {
        var result = QuizImport.Parse("Question,OptionA,OptionB,OptionC,OptionD,Correct\n\"Offen,a,b,c,d,A\n24\" Monitor?,a,b,c,d,A\n");
        Assert.Equal("24\" Monitor?", Assert.Single(result.Questions).Draft.Text);
        Assert.StartsWith("Zeile 2:", Assert.Single(result.Errors), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("utf-8", false)]
    [InlineData("utf-8", true)]
    [InlineData("utf-16", true)]
    [InlineData("windows-1252", false)]
    public void Decode_KeepsUmlauts(string encodingName, bool withBom)
    {
        const string text = "Größe für Äpfel – 5 €";
        var encoding = Encoding.GetEncoding(encodingName);
        byte[] bytes = [.. withBom ? encoding.GetPreamble() : [], .. encoding.GetBytes(text)];
        Assert.Equal(text, QuizImport.Decode(bytes));
    }
}

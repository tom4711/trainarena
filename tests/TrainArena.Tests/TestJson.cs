using System.Text.Json;

namespace TrainArena.Tests;

/// <summary>JSON options matching what the browser gets from SignalR (camelCase, read case-insensitively).</summary>
internal static class TestJson
{
    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
}

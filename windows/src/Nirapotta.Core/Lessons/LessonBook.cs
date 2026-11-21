using System.Text.Json;
using System.Text.Json.Serialization;
using Nirapotta.Core.Rules;

namespace Nirapotta.Core.Lessons;

public sealed record Lesson(string Id, LocalizedText Title, LocalizedText Body);

/// <summary>Day 20: ten short safety lessons (data/lessons/lessons.json), one a day on the home screen.</summary>
public sealed record LessonBook(IReadOnlyList<Lesson> Lessons)
{
    /// <summary>The same tip all day, the next one tomorrow; <paramref name="offset"/> steps on with "next tip".</summary>
    public Lesson ForDay(DateOnly day, int offset = 0)
    {
        var n = Lessons.Count;
        var i = (int)(((long)day.DayNumber + offset) % n);
        return Lessons[i < 0 ? i + n : i];
    }

    public static LessonBook LoadEmbedded()
    {
        using var stream = typeof(LessonBook).Assembly.GetManifestResourceStream("Nirapotta.Lessons.lessons.json")
            ?? throw new InvalidOperationException("Embedded lessons.json is missing.");
        return JsonSerializer.Deserialize(stream, LessonJson.Default.LessonBook) ?? throw new InvalidDataException("Empty lessons.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LessonBook))]
internal sealed partial class LessonJson : JsonSerializerContext;

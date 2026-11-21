using Nirapotta.Core.Lessons;

namespace Nirapotta.Core.Tests;

public class LessonBookTests
{
    private static readonly LessonBook Book = LessonBook.LoadEmbedded();

    [Fact]
    public void TenLessonsInBothLanguages()
    {
        Assert.Equal(10, Book.Lessons.Count);
        Assert.All(Book.Lessons, l => Assert.False(string.IsNullOrWhiteSpace(l.Title.Bn) || string.IsNullOrWhiteSpace(l.Title.En) || string.IsNullOrWhiteSpace(l.Body.Bn) || string.IsNullOrWhiteSpace(l.Body.En)));
    }

    [Fact]
    public void OneTipADayThenTheNext()
    {
        var day = new DateOnly(2026, 11, 21);
        Assert.Equal(Book.ForDay(day), Book.ForDay(day));
        Assert.NotEqual(Book.ForDay(day), Book.ForDay(day.AddDays(1)));
        Assert.Equal(Book.ForDay(day.AddDays(1)), Book.ForDay(day, offset: 1));
        Assert.Equal(Book.ForDay(day), Book.ForDay(day.AddDays(10)));
    }
}

namespace Nirapotta.Core;

/// <summary>What a badge says; the words beside it say the same.</summary>
public enum Sign
{
    /// <summary>A tick: something is really done or really fine.</summary>
    Fine,

    /// <summary>A lens: looked, and nothing known was found. Not a tick, because that is not proof (decision 051).</summary>
    NothingFound,

    /// <summary>An exclamation mark.</summary>
    Caution,

    /// <summary>A cross.</summary>
    Danger,
}

/// <summary>
/// The signs' lines, in parts of the badge's width and height, and how much of them is drawn so
/// far. The numbers are the same as on Android (core:model Signs).
/// </summary>
public static class Signs
{
    private const int LensCorners = 24;

    /// <summary>The lines of a sign, in the order a pen would draw them.</summary>
    public static IReadOnlyList<IReadOnlyList<(double X, double Y)>> Lines(Sign sign) => sign switch
    {
        Sign.Fine => [[(0.28, 0.52), (0.44, 0.67), (0.73, 0.36)]],
        Sign.Caution => [[(0.5, 0.25), (0.5, 0.56)], [(0.5, 0.74), (0.5, 0.745)]],
        Sign.Danger => [[(0.34, 0.34), (0.66, 0.66)], [(0.66, 0.34), (0.34, 0.66)]],
        _ => [Lens, [(0.558, 0.558), (0.72, 0.72)]],
    };

    // Round, from where the handle joins it.
    private static readonly IReadOnlyList<(double X, double Y)> Lens = Enumerable.Range(0, LensCorners + 1)
        .Select(i => Math.PI / 4 + 2 * Math.PI * i / LensCorners)
        .Select(a => (0.445 + 0.16 * Math.Cos(a), 0.445 + 0.16 * Math.Sin(a))).ToArray();

    /// <summary>The part of the sign a pen has drawn at <paramref name="drawn"/> (0 to 1), as lines to join.</summary>
    public static IReadOnlyList<IReadOnlyList<(double X, double Y)>> Drawn(Sign sign, double drawn)
    {
        var lines = Lines(sign);
        var left = Math.Clamp(drawn, 0, 1) * lines.Sum(Length);
        var done = new List<IReadOnlyList<(double X, double Y)>>();
        foreach (var line in lines)
        {
            if (left <= 0)
            {
                break;
            }
            var length = Length(line);
            // The last line is taken whole, so that rounding cannot leave it a hair short.
            done.Add(left >= length - 1e-9 ? line : Start(line, left));
            left -= length;
        }
        return done;
    }

    private static double Length(IReadOnlyList<(double X, double Y)> line) => line.Zip(line.Skip(1), Distance).Sum();

    private static double Distance((double X, double Y) p, (double X, double Y) q) => Math.Sqrt((q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y));

    private static List<(double X, double Y)> Start(IReadOnlyList<(double X, double Y)> line, double length)
    {
        var part = new List<(double X, double Y)> { line[0] };
        for (var i = 1; i < line.Count; i++)
        {
            var (p, q) = (line[i - 1], line[i]);
            var step = Distance(p, q);
            if (length <= step)
            {
                var t = length / step;
                part.Add((p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t));
                break;
            }
            part.Add(q);
            length -= step;
        }
        return part;
    }
}

/// <summary>
/// "In quarantine" as a picture (decision 051): the file drops into a box, the box closes, and a
/// tick is drawn on it. Shown only when the file really is in quarantine.
/// </summary>
public static class BoxClosing
{
    /// <param name="File">How far the file has dropped: 0 above the box, 1 inside it.</param>
    /// <param name="Lid">How far the two flaps have closed: 0 open, 1 shut.</param>
    /// <param name="Mark">How much of the tick is drawn, 0 to 1.</param>
    public readonly record struct Frame(double File, double Lid, double Mark);

    /// <summary>One after the other: a box never closes over a file that is not in it yet.</summary>
    public static Frame At(double progress)
    {
        var p = Math.Clamp(progress, 0, 1);
        double Part(double from, double to) => Math.Clamp((p - from) / (to - from), 0, 1);
        var drop = Part(0, 0.4);
        return new Frame(drop * drop, Part(0.4, 0.65), Part(0.65, 1)); // squared: falls faster and faster
    }
}

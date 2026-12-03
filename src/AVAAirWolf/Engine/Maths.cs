namespace AVAAirWolf.Engine;

/// <summary>
/// A point or direction in the world, in metres: X east, Y north, Z up.
/// </summary>
public readonly record struct V3(double X, double Y, double Z)
{
    public static readonly V3 Zero = new(0, 0, 0);
    public static readonly V3 Up = new(0, 0, 1);

    public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static V3 operator -(V3 a) => new(-a.X, -a.Y, -a.Z);
    public static V3 operator *(V3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static V3 operator *(double s, V3 a) => new(a.X * s, a.Y * s, a.Z * s);
    public static V3 operator /(V3 a, double s) => new(a.X / s, a.Y / s, a.Z / s);

    public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
    public V3 Cross(V3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public double LengthXY => Math.Sqrt(X * X + Y * Y);
    public V3 Norm => Length is var l && l > 1e-9 ? this / l : Zero;
    public V3 Flat => new(X, Y, 0);
    public V3 WithZ(double z) => new(X, Y, z);

    public override string ToString() => $"({X:0.#}, {Y:0.#}, {Z:0.#})";
}

public static class Angle
{
    public const double Deg = Math.PI / 180;

    /// <summary>An angle brought into (-π, π].</summary>
    public static double Wrap(double a)
    {
        a %= 2 * Math.PI;
        if (a > Math.PI) a -= 2 * Math.PI;
        else if (a <= -Math.PI) a += 2 * Math.PI;
        return a;
    }

    /// <summary>A compass heading (0 north, clockwise) as a unit vector on the map.</summary>
    public static V3 Ahead(double heading) => new(Math.Sin(heading), Math.Cos(heading), 0);

    /// <summary>The map direction a quarter turn right of <paramref name="heading"/>.</summary>
    public static V3 Right(double heading) => new(Math.Cos(heading), -Math.Sin(heading), 0);

    /// <summary>The compass heading from one point toward another.</summary>
    public static double Bearing(V3 from, V3 to) => Math.Atan2(to.X - from.X, to.Y - from.Y);

    /// <summary>The heading shown on a compass, 0 to 359 degrees.</summary>
    public static int Compass(double heading) => ((int)Math.Round(heading / Deg) % 360 + 360) % 360;

    public static double Approach(double value, double target, double step) =>
        value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);
}

/// <summary>The world's seeded dice: every random thing in a mission comes from here, so a seed replays.</summary>
public sealed class Dice(int seed)
{
    private readonly Random _r = new(seed);
    public double Next() => _r.NextDouble();
    public int Next(int n) => _r.Next(n);
    public int Next(int lo, int hi) => _r.Next(lo, hi);
    public double Range(double lo, double hi) => lo + (hi - lo) * _r.NextDouble();
    public bool Chance(double p) => _r.NextDouble() < p;
    public T Pick<T>(IReadOnlyList<T> list) => list[_r.Next(list.Count)];
}

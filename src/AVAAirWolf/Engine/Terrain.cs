namespace AVAAirWolf.Engine;

/// <summary>
/// The land: a square of <see cref="N"/>×<see cref="N"/> cells, each <see cref="Cell"/> metres across, with a
/// height at every corner. Each cell is two flat triangles split along the diagonal from its south-west corner,
/// and <see cref="Height"/> answers from those same triangles, so what's drawn and what's flown into agree.
/// Water lies flat at height 0. Each triangle's colour is worked out once, lit by the sun.
/// </summary>
public sealed class Terrain
{
    public const int N = 128;
    public const double Cell = 125, Size = N * Cell;
    public static readonly V3 Sun = new V3(-0.45, -0.55, 0.70).Norm;

    private readonly float[] _h = new float[(N + 1) * (N + 1)];
    private readonly bool[] _wet = new bool[(N + 1) * (N + 1)];
    /// <summary>Lit colours of each cell's two triangles: [2 * (j * N + i)] the south-east one, +1 the north-west.</summary>
    public readonly uint[] Colour = new uint[2 * N * N];

    public Theatre Theatre { get; }

    public double Corner(int i, int j) => _h[Math.Clamp(j, 0, N) * (N + 1) + Math.Clamp(i, 0, N)];
    public bool Wet(int i, int j) => _wet[Math.Clamp(j, 0, N) * (N + 1) + Math.Clamp(i, 0, N)];

    public Terrain(Theatre theatre, int seed)
    {
        Theatre = theatre;
        for (int j = 0; j <= N; j++)
        for (int i = 0; i <= N; i++)
            _h[j * (N + 1) + i] = (float)Raw(theatre, seed, i * Cell, j * Cell);
    }

    /// <summary>The land's shape before any flattening, from layered value noise.</summary>
    private static double Raw(Theatre t, int seed, double x, double y)
    {
        double n = Fbm(seed, x / 4200, y / 4200, 5);
        switch (t.Land)
        {
            case Land.Delta:
                // Low and flat, the lower third under water: channels and lagoons.
                return t.Amp * (n - 0.40) + 18 * (Fbm(seed + 7, x / 900, y / 900, 2) - 0.5);
            case Land.Mesas:
            {
                double h = t.Amp * Math.Pow(Math.Max(0, n - 0.18) * 1.3, 1.6);
                // Terraces: flat tops and steep sides.
                const double step = 70;
                double k = Math.Floor(h / step), f = h / step - k;
                f = Math.Clamp((f - 0.72) / 0.28, 0, 1);
                return 8 + step * (k + f * f * (3 - 2 * f));
            }
            case Land.Mountains:
            {
                double r = 1 - Math.Abs(2 * Fbm(seed + 3, x / 5200, y / 5200, 5) - 1);
                return 10 + t.Amp * Math.Pow(r, 2.6) + 40 * n;
            }
            default:
                return 20 + t.Amp * n * n;
        }
    }

    private static double Fbm(int seed, double x, double y, int octaves)
    {
        double sum = 0, amp = 0.5, norm = 0;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * Noise(seed + o * 101, x, y);
            norm += amp;
            amp *= 0.5;
            x *= 2.03;
            y *= 2.03;
        }
        return sum / norm;
    }

    private static double Noise(int seed, double x, double y)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        double fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double a = Lattice(seed, ix, iy), b = Lattice(seed, ix + 1, iy), c = Lattice(seed, ix, iy + 1), d = Lattice(seed, ix + 1, iy + 1);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    public static uint Hash(int x, int y, int seed)
    {
        uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(seed * 83492791);
        h ^= h >> 13;
        h *= 0x5bd1e995;
        h ^= h >> 15;
        return h;
    }

    private static double Lattice(int seed, int x, int y) => (Hash(x, y, seed) & 0xFFFF) / 65535.0;

    /// <summary>Levels the ground within <paramref name="radius"/> of a point, blending out over the next 60%.</summary>
    public void Flatten(double x, double y, double radius, double? to = null)
    {
        double target = to ?? Math.Max(4, Height(x, y));
        double outer = radius * 1.6;
        int i0 = (int)((x - outer) / Cell) - 1, i1 = (int)((x + outer) / Cell) + 1;
        int j0 = (int)((y - outer) / Cell) - 1, j1 = (int)((y + outer) / Cell) + 1;
        for (int j = Math.Max(0, j0); j <= Math.Min(N, j1); j++)
        for (int i = Math.Max(0, i0); i <= Math.Min(N, i1); i++)
        {
            double d = Math.Sqrt((i * Cell - x) * (i * Cell - x) + (j * Cell - y) * (j * Cell - y));
            if (d >= outer) continue;
            double t = d <= radius ? 1 : 1 - (d - radius) / (outer - radius);
            t = t * t * (3 - 2 * t);
            ref float h = ref _h[j * (N + 1) + i];
            h = (float)(h + (target - h) * t);
        }
    }

    /// <summary>Puts water at height 0 and works out every triangle's colour. Call once the land is shaped.</summary>
    public void Finish(int seed)
    {
        for (int k = 0; k < _h.Length; k++)
        {
            _wet[k] = _h[k] <= 0;
            if (_h[k] < 0) _h[k] = 0;
        }
        var p = Theatre.Colours;
        double top = Math.Max(1, Theatre.Amp * (Theatre.Land == Land.Mountains ? 1.0 : 0.9));
        for (int j = 0; j < N; j++)
        for (int i = 0; i < N; i++)
        {
            double h00 = Corner(i, j), h10 = Corner(i + 1, j), h01 = Corner(i, j + 1), h11 = Corner(i + 1, j + 1);
            // South-east triangle: (i,j) (i+1,j) (i+1,j+1); north-west: (i,j) (i+1,j+1) (i,j+1).
            var a = new V3(Cell, 0, h10 - h00);
            var b = new V3(Cell, Cell, h11 - h00);
            var c = new V3(0, Cell, h01 - h00);
            var nSe = a.Cross(b).Norm;
            var nNw = b.Cross(c).Norm;
            bool wetSe = Wet(i, j) && Wet(i + 1, j) && Wet(i + 1, j + 1);
            bool wetNw = Wet(i, j) && Wet(i + 1, j + 1) && Wet(i, j + 1);
            Colour[2 * (j * N + i)] = Shade(p, seed, i, j, (h00 + h10 + h11) / 3, nSe, wetSe, Wet(i, j) || Wet(i + 1, j) || Wet(i + 1, j + 1), top, 0);
            Colour[2 * (j * N + i) + 1] = Shade(p, seed, i, j, (h00 + h11 + h01) / 3, nNw, wetNw, Wet(i, j) || Wet(i + 1, j + 1) || Wet(i, j + 1), top, 1);
        }
    }

    private uint Shade(Palette p, int seed, int i, int j, double h, V3 n, bool wet, bool shore, double top, int half)
    {
        if (wet) return Mix(p.Water, 0xFFFFFFFF, ((Hash(i, j, seed) & 7) == 0) ? 0.06 : 0);
        uint c;
        double t = Math.Clamp(h / top, 0, 1);
        if (shore && h < 6) c = p.Shore;
        else if (h > Theatre.PeakAt) c = 0xFFE8ECF0;
        else
        {
            c = Mix(p.Low, p.High, t);
            if (t > 0.55) c = Mix(c, p.Peak, (t - 0.55) / 0.45);
            // Fields: patches of another green (or sand) on gentle low ground, in blocks of four cells.
            uint f = Hash(i / 4, j / 4, seed + 17);
            if (n.Z > 0.97 && t < 0.5 && (f & 3) == 0) c = Mix(c, p.Patch, 0.75);
            if (n.Z < 0.8) c = Mix(c, p.Peak, 0.35);
        }
        // A little grain so flat ground doesn't look like one sheet.
        double grain = ((Hash(i * 2 + half, j, seed + 5) & 15) - 7.5) / 220.0;
        double light = 0.52 + 0.55 * Math.Max(0, n.Dot(Sun)) + grain;
        return Scale(c, light);
    }

    public static uint Mix(uint a, uint b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        double r = ((a >> 16) & 255) * (1 - t) + ((b >> 16) & 255) * t;
        double g = ((a >> 8) & 255) * (1 - t) + ((b >> 8) & 255) * t;
        double bl = (a & 255) * (1 - t) + (b & 255) * t;
        return 0xFF000000u | (uint)r << 16 | (uint)g << 8 | (uint)bl;
    }

    public static uint Scale(uint c, double s)
    {
        uint r = (uint)Math.Clamp(((c >> 16) & 255) * s, 0, 255);
        uint g = (uint)Math.Clamp(((c >> 8) & 255) * s, 0, 255);
        uint b = (uint)Math.Clamp((c & 255) * s, 0, 255);
        return 0xFF000000u | r << 16 | g << 8 | b;
    }

    /// <summary>The ground's height at a point, from the same two triangles per cell that are drawn. Flat 0 off the map.</summary>
    public double Height(double x, double y)
    {
        if (x < 0 || y < 0 || x >= Size || y >= Size) return 0;
        double gx = x / Cell, gy = y / Cell;
        int i = Math.Min(N - 1, (int)gx), j = Math.Min(N - 1, (int)gy);
        double fx = gx - i, fy = gy - j;
        double h00 = Corner(i, j), h10 = Corner(i + 1, j), h01 = Corner(i, j + 1), h11 = Corner(i + 1, j + 1);
        return fx >= fy
            ? h00 + fx * (h10 - h00) + fy * (h11 - h10)
            : h00 + fy * (h01 - h00) + fx * (h11 - h01);
    }

    public double Height(V3 p) => Height(p.X, p.Y);

    /// <summary>Whether the point is over water.</summary>
    public bool Water(double x, double y)
    {
        if (x < 0 || y < 0 || x >= Size || y >= Size) return false;
        int i = (int)(x / Cell + 0.5), j = (int)(y / Cell + 0.5);
        return Wet(i, j) && Height(x, y) < 0.5;
    }

    /// <summary>Whether the land keeps out of the straight line between two points (by <paramref name="clear"/> metres).</summary>
    public bool Clear(V3 a, V3 b, double clear = 1)
    {
        var d = b - a;
        double len = d.LengthXY;
        int steps = Math.Max(2, (int)(len / 40));
        for (int s = 1; s < steps; s++)
        {
            double t = (double)s / steps;
            var p = a + d * t;
            if (Height(p.X, p.Y) + clear > p.Z) return false;
        }
        return true;
    }

    /// <summary>The highest ground along a line on the map, for flying over what's ahead.</summary>
    public double HighestAlong(V3 from, V3 dir, double distance)
    {
        double best = 0;
        for (double d = 0; d <= distance; d += 40)
            best = Math.Max(best, Height(from.X + dir.X * d, from.Y + dir.Y * d));
        return best;
    }
}

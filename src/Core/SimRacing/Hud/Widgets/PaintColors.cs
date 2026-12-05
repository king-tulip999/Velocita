using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Core.SimRacing.IracingFiles;

namespace Core.SimRacing.Hud.Widgets;

internal static partial class PaintColors
{
    public sealed record Choice(string Path, string Label, bool FromGraphica, bool Current);

    [GeneratedRegex(@"^car_(?<id>\d{1,10})\.tga$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PaintName();

    private static readonly Dictionary<string, (long Stamp, List<Color> Colors)> Read = new(StringComparer.OrdinalIgnoreCase);

    public static Color? Parse(string? hex)
    {
        if (hex is null) return null;
        hex = hex.Trim();
        if (hex.StartsWith('#')) hex = hex[1..];
        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)) return null;
        return Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
    }

    public static string Hex(Color c) => string.Create(CultureInfo.InvariantCulture, $"#{c.R:X2}{c.G:X2}{c.B:X2}");

    public static List<Color> Dominant(byte[] bgra, int width, int height, int most = 4)
    {
        var counts = new int[4096];
        var sums = new long[4096 * 3];
        long pixels = (long)width * height;
        int step = (int)Math.Max(1, Math.Sqrt(pixels / 60000.0));
        for (int y = 0; y < height; y += step)
            for (int x = 0; x < width; x += step)
            {
                int o = (y * width + x) * 4;
                if (o + 3 >= bgra.Length || bgra[o + 3] < 128) continue;
                int b = bgra[o], g = bgra[o + 1], r = bgra[o + 2];
                int bin = (r >> 4) << 8 | (g >> 4) << 4 | (b >> 4);
                counts[bin]++;
                sums[bin * 3] += r;
                sums[bin * 3 + 1] += g;
                sums[bin * 3 + 2] += b;
            }
        var bins = new List<(Color Color, double Score)>();
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0) continue;
            var c = Color.FromArgb((int)(sums[i * 3] / counts[i]), (int)(sums[i * 3 + 1] / counts[i]), (int)(sums[i * 3 + 2] / counts[i]));
            bins.Add((c, counts[i] * (0.35 + Saturation(c))));
        }
        bins.Sort((a, b) => b.Score.CompareTo(a.Score));
        var picked = new List<Color>();
        foreach (var (c, _) in bins)
        {
            if (picked.Count >= most) break;
            bool near = false;
            foreach (var p in picked) near |= Distance(p, c) < 70;
            if (!near) picked.Add(c);
        }
        return picked;
    }

    private static double Saturation(Color c)
    {
        int max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
        return max == 0 ? 0 : (max - min) / (double)max;
    }

    private static double Distance(Color a, Color b)
    {
        int dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    public static (int Width, int Height, byte[] Bgra)? ReadTga(byte[] b)
    {
        if (b.Length < 18 || b[1] != 0) return null;
        int type = b[2], width = b[12] | b[13] << 8, height = b[14] | b[15] << 8, bpp = b[16];
        if (type is not (2 or 3 or 10 or 11) || bpp is not (8 or 24 or 32) || width == 0 || height == 0 || (long)width * height > 8192L * 8192) return null;
        bool gray = type is 3 or 11, rle = type >= 9;
        int size = bpp / 8, count = width * height, p = 18 + b[0], i = 0;
        var px = new byte[count * 4];
        void Put(int o)
        {
            int q = i * 4;
            if (gray) px[q] = px[q + 1] = px[q + 2] = b[o];
            else { px[q] = b[o]; px[q + 1] = b[o + 1]; px[q + 2] = b[o + 2]; }
            px[q + 3] = 255;
            i++;
        }
        while (i < count)
        {
            if (!rle)
            {
                if (p + size > b.Length) return null;
                Put(p);
                p += size;
                continue;
            }
            if (p >= b.Length) return null;
            int head = b[p++], run = (head & 127) + 1;
            if ((head & 128) != 0)
            {
                if (p + size > b.Length) return null;
                for (int k = 0; k < run && i < count; k++) Put(p);
                p += size;
            }
            else
                for (int k = 0; k < run && i < count; k++)
                {
                    if (p + size > b.Length) return null;
                    Put(p);
                    p += size;
                }
        }
        return (width, height, px);
    }

    public static List<Color> Of(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) return new();
        long stamp = info.LastWriteTimeUtc.Ticks ^ info.Length;
        lock (Read)
            if (Read.TryGetValue(path, out var hit) && hit.Stamp == stamp) return hit.Colors;
        var colors = ReadTga(File.ReadAllBytes(path)) is { } picture ? Dominant(picture.Bgra, picture.Width, picture.Height) : new List<Color>();
        lock (Read)
        {
            if (Read.Count >= 32) Read.Clear();
            Read[path] = (stamp, colors);
        }
        return colors;
    }

    public static string GraphicaWritten => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Graphica", "livery-shop", "written.json");

    public static List<Choice> Find()
    {
        var found = new Dictionary<string, Choice>(StringComparer.OrdinalIgnoreCase);
        var (member, car) = Recent();
        try
        {
            if (File.Exists(GraphicaWritten) && JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(GraphicaWritten)) is { } written)
                foreach (var path in written.Keys)
                    if (PaintName().IsMatch(Path.GetFileName(path)) && File.Exists(path))
                        found[path] = Make(path, true, car);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        if (member is { } id && IracingPaths.FindDocumentsFolder() is { } documents && Directory.Exists(Path.Combine(documents, "paint")))
        {
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(Path.Combine(documents, "paint")))
                {
                    string path = Path.Combine(dir, $"car_{id.ToString(CultureInfo.InvariantCulture)}.tga");
                    if (!found.ContainsKey(path) && File.Exists(path)) found[path] = Make(path, false, car);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return found.Values.OrderByDescending(c => c.Current).ThenByDescending(c => c.FromGraphica).ThenBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static Choice Make(string path, bool graphica, string? car)
    {
        string dir = Path.GetFileName(Path.GetDirectoryName(path) ?? "");
        return new Choice(path, CarName(dir), graphica, car is not null && string.Equals(car, dir, StringComparison.OrdinalIgnoreCase));
    }

    public static string CarName(string dir)
    {
        if (CarArt.KeyOfDir(dir) is not { } key) return dir;
        var words = key.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Any(char.IsDigit) || w.Length <= 3 ? w.ToUpperInvariant() : CultureInfo.InvariantCulture.TextInfo.ToTitleCase(w));
        return string.Join(' ', words);
    }

    private static (long? Member, string? Car) Recent()
    {
        if (IracingPaths.FindDocumentsFolder() is not { } documents) return (null, null);
        var telemetry = Path.Combine(documents, "telemetry");
        if (!Directory.Exists(telemetry)) return (null, null);
        try
        {
            foreach (var file in new DirectoryInfo(telemetry).EnumerateFiles("*.ibt").OrderByDescending(f => f.LastWriteTimeUtc).Take(3))
                if (LiveryPictures.Session(file.FullName)?.Player is { UserId: > 0 } player)
                    return (player.UserId, player.CarPath.Length > 0 ? player.CarPath : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (null, null);
    }
}

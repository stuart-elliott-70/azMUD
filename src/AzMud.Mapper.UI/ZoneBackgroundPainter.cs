using AzMud.Mapper.Model;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AzMud.Mapper.UI;

/// <summary>
/// Draws a zone's picture (<see cref="ZoneBackground"/>) over the background colour, below the grid, links and rooms. It
/// moves with the map: tiles keep their size at every zoom, a fitted picture covers the zone and zooms with it. A file that
/// is missing or can't be read draws nothing; it is looked at again every few seconds, so a changed picture shows up.
/// </summary>
internal sealed class ZoneBackgroundPainter
{
    /// <summary>Larger pictures are scaled down when loaded.</summary>
    private const int MaxSide = 4096;

    private const long CheckEveryMs = 3000;

    private sealed class Entry
    {
        public Bitmap? Image;
        public DateTime Written;
        public long CheckedAt;
    }

    private static readonly Dictionary<string, Entry> Images = new(StringComparer.OrdinalIgnoreCase);

    public static void Draw(DrawingContext ctx, ZoneBackground background, string? mapFolder, Rect zoneOnScreen, Point origin, Size viewport)
    {
        if (background.FullPath(mapFolder) is not { } path || Load(path) is not { } image) return;
        var size = image.Size;
        if (size.Width < 1 || size.Height < 1) return;
        var opacity = background.Strength / 100.0;
        if (background.Fit)
        {
            if (zoneOnScreen.Width < 1 || zoneOnScreen.Height < 1) return;
            var scale = Math.Max(zoneOnScreen.Width / size.Width, zoneOnScreen.Height / size.Height); // covers the zone, in proportion
            var dest = zoneOnScreen.CenterRect(new Rect(0, 0, size.Width * scale, size.Height * scale));
            // Only the part in view is drawn: zoomed in, the whole picture would be far larger than the window.
            var seen = dest.Intersect(new Rect(viewport));
            if (seen.Width <= 0 || seen.Height <= 0) return;
            var source = new Rect((seen.X - dest.X) / scale, (seen.Y - dest.Y) / scale, seen.Width / scale, seen.Height / scale);
            using (ctx.PushOpacity(opacity))
            using (ctx.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.MediumQuality }))
                ctx.DrawImage(image, source, seen);
            return;
        }
        static double Before(double at, double step) => (at % step + step) % step - step;
        var brush = new ImageBrush(image)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.Fill,
            Opacity = opacity,
            DestinationRect = new RelativeRect(new Rect(Before(origin.X, size.Width), Before(origin.Y, size.Height), size.Width, size.Height), RelativeUnit.Absolute),
        };
        ctx.FillRectangle(brush, new Rect(viewport));
    }

    private static Bitmap? Load(string path)
    {
        if (!Images.TryGetValue(path, out var entry)) Images[path] = entry = new Entry { CheckedAt = long.MinValue };
        var now = Environment.TickCount64;
        if (entry.CheckedAt != long.MinValue && now - entry.CheckedAt < CheckEveryMs) return entry.Image;
        entry.CheckedAt = now;
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) (entry.Image, entry.Written) = (null, default);
            else if (file.LastWriteTimeUtc != entry.Written)
            {
                entry.Written = file.LastWriteTimeUtc;
                entry.Image = null;
                var bytes = File.ReadAllBytes(path); // the file isn't kept open
                var image = new Bitmap(new MemoryStream(bytes));
                var (w, h) = (image.PixelSize.Width, image.PixelSize.Height);
                if (Math.Max(w, h) > MaxSide)
                {
                    image.Dispose();
                    image = w >= h ? Bitmap.DecodeToWidth(new MemoryStream(bytes), MaxSide) : Bitmap.DecodeToHeight(new MemoryStream(bytes), MaxSide);
                }
                entry.Image = image;
            }
        }
        catch (Exception)
        {
            entry.Image = null; // not an image, or not readable: the background colour alone
        }
        return entry.Image;
    }
}

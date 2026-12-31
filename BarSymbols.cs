using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Architect;

/// <summary>
/// Eine Info in der Leiste. Picture ist ein Destiny-Symbol, ohne Bild gilt Icon aus der Symbolschrift.
/// Alarm zeigt sie in der Warnfarbe.
/// </summary>
public record BarInfo(string Icon, string Text, Brush? Picture = null, bool Alarm = false);

/// <summary>
/// Die Symbole der Leiste. Raid und Dungeon sind die Originale von Bungie. Sie werden einmal geladen und im Ordner
/// "Symbole" neben der EXE gespeichert, bis dahin gelten Ersatzsymbole.
/// </summary>
public static class BarSymbols
{
    public const string Clock = "\uE823";
    public const string Post = "\uE715";
    public const string Vault = "\uE7B8";
    public const string Power = "\uE945";
    public const string Reset = "\uE787";
    public const string Notice = "\uE724";
    public const string Best = "\uE735";
    public const string Done = "\uE73E";
    public const string Checkpoint = "\uE7C1";
    private const string RaidSpare = "\uEA18";
    private const string DungeonSpare = "\uE72E";

    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Symbole");
    private static readonly Dictionary<int, Brush> Pictures = [];
    private static bool _loading;

    public static BarInfo Raid(string text) => ForMode(BungieTracker.RaidMode, text);

    public static BarInfo Dungeon(string text) => ForMode(BungieTracker.DungeonMode, text);

    public static BarInfo ForMode(int mode, string text) =>
        new(mode == BungieTracker.RaidMode ? RaidSpare : DungeonSpare, text, Pictures.GetValueOrDefault(mode));

    /// <summary>Die Symbole zu einem Namen aus LeisteInfos.</summary>
    public static List<BarInfo> For(string info) => info switch
    {
        "Uhr" => [new(Clock, "")],
        "Heute" => [Raid(""), Dungeon("")],
        "Reset" => [new(Reset, "")],
        "Post" => [new(Post, "")],
        "Tresor" => [new(Vault, "")],
        "Power" => [new(Power, "")],
        "Loadout" => [new(Notice, "")],
        _ => [],
    };

    /// <summary>Holt fehlende Symbole. Klappt es nicht, bleibt das Ersatzsymbol bis zum nächsten Versuch.</summary>
    public static async Task LoadAsync(BungieTracker tracker, string apiKey)
    {
        if (_loading) return;
        _loading = true;
        try
        {
            foreach (var (mode, name) in new[] { (BungieTracker.RaidMode, "raid.png"), (BungieTracker.DungeonMode, "dungeon.png") })
            {
                if (Pictures.ContainsKey(mode)) continue;
                var file = Path.Combine(Folder, name);
                if (ReadFile(file) is { } saved)
                {
                    Pictures[mode] = saved;
                    continue;
                }
                if (apiKey.Length == 0) continue;
                var data = await tracker.GetModeIconAsync(mode, apiKey);
                if (ToBrush(data) is not { } loaded) continue;
                Pictures[mode] = loaded;
                Directory.CreateDirectory(Folder);
                await File.WriteAllBytesAsync(file, data);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException or IOException or UnauthorizedAccessException)
        {
            // Offline oder nicht speicherbar: Die Leiste geht auch mit den Ersatzsymbolen.
        }
        finally
        {
            _loading = false;
        }
    }

    private static Brush? ReadFile(string file)
    {
        try
        {
            return File.Exists(file) ? ToBrush(File.ReadAllBytes(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Macht aus dem Bild eine Schablone ohne leeren Rand, damit es die Schriftfarbe annimmt. Null, wenn es kein Bild ist.</summary>
    private static Brush? ToBrush(byte[] data)
    {
        try
        {
            var frame = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var bitmap = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var area = VisibleArea(bitmap);
            if (area.IsEmpty) return null;

            var brush = new ImageBrush(Shrink(new CroppedBitmap(bitmap, area))) { Stretch = Stretch.Uniform };
            brush.Freeze();
            return brush;
        }
        catch (Exception ex) when (ex is NotSupportedException or FormatException or IOException or ArgumentException
            or InvalidOperationException or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    /// <summary>Verkleinert auf 48 Pixel. Direkt auf Leistengröße gezeichnet würde das Bild körnig.</summary>
    private static BitmapSource Shrink(BitmapSource bitmap)
    {
        var scale = 48.0 / Math.Max(bitmap.PixelWidth, bitmap.PixelHeight);
        var width = Math.Max(1, (int)Math.Round(bitmap.PixelWidth * scale));
        var height = Math.Max(1, (int)Math.Round(bitmap.PixelHeight * scale));
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var context = visual.RenderOpen()) context.DrawImage(bitmap, new Rect(0, 0, width, height));
        var target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        return target;
    }

    private static Int32Rect VisibleArea(BitmapSource bitmap)
    {
        var stride = bitmap.PixelWidth * 4;
        var pixels = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(pixels, stride, 0);
        int left = bitmap.PixelWidth, top = bitmap.PixelHeight, right = -1, bottom = -1;
        for (var y = 0; y < bitmap.PixelHeight; y++)
        for (var x = 0; x < bitmap.PixelWidth; x++)
        {
            if (pixels[y * stride + x * 4 + 3] < 32) continue;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
        }
        return right < 0 ? Int32Rect.Empty : new Int32Rect(left, top, right - left + 1, bottom - top + 1);
    }
}

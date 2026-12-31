using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;

namespace Architect;

/// <summary>Eine veröffentlichte Version. Sha256 ist leer, wenn GitHub keine Prüfsumme nennt.</summary>
public record Release(Version Version, long Size, string Sha256);

/// <summary>Schaut auf GitHub nach, ob es eine neuere Version gibt. Heruntergeladen wird hier nichts.</summary>
public static class UpdateCheck
{
    /// <summary>Seite mit dem Download. Steht fest im Code und kommt nie aus der Antwort.</summary>
    public const string DownloadPage = "https://github.com/Architect-Lio/Architect-Watch/releases/latest";

    private const string Downloads = "https://github.com/Architect-Lio/Architect-Watch/releases/download/";
    private const string Api = "https://api.github.com/repos/Architect-Lio/Architect-Watch/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>Version der laufenden App, beim Bauen aus Architect.csproj oder -p:Version.</summary>
    public static Version Current { get; } = Normalize(typeof(UpdateCheck).Assembly.GetName().Version ?? new Version(0, 0));

    /// <summary>Die neueste veröffentlichte Version. Null, wenn sie sich gerade nicht abfragen lässt.</summary>
    public static async Task<Release?> GetLatestAsync()
    {
        try
        {
            var release = await Http.GetFromJsonAsync<JsonElement>(Api);
            if (Parse(release.GetProperty("tag_name").GetString()) is not { } version) return null;
            if (release.TryGetProperty("assets", out var assets))
                foreach (var asset in assets.EnumerateArray())
                    if (asset.GetProperty("name").GetString() == "Architect.zip")
                        return new Release(version, asset.GetProperty("size").GetInt64(), Digest(asset));
            return new Release(version, 0, "");
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or NotSupportedException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return null; // offline, zu viele Anfragen oder unlesbar: beim nächsten Mal wieder
        }
    }

    /// <summary>Die Adresse wird aus festen Teilen und der Versionsnummer gebaut.</summary>
    public static string DownloadUrl(Version version) => $"{Downloads}v{version}/Architect.zip";

    private static string Digest(JsonElement asset)
    {
        const string prefix = "sha256:";
        var text = asset.TryGetProperty("digest", out var digest) && digest.ValueKind == JsonValueKind.String ? digest.GetString()! : "";
        return text.StartsWith(prefix) ? text[prefix.Length..] : "";
    }

    /// <summary>Liest "v1.2.3" oder "1.2.3". Null, wenn es keine Versionsnummer ist.</summary>
    public static Version? Parse(string? text) =>
        Version.TryParse(text?.Trim().TrimStart('v', 'V'), out var version) ? Normalize(version) : null;

    /// <summary>Immer drei Stellen, damit 1.1, 1.1.0 und 1.1.0.0 gleich sind.</summary>
    private static Version Normalize(Version version) => new(version.Major, version.Minor, Math.Max(version.Build, 0));

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Architect"); // ohne lehnt GitHub ab
        return client;
    }
}

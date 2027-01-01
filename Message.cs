using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace Architect;

/// <summary>
/// Eine Meldung, die auch nach einem Wechsel der Sprache stimmt, denn der Text entsteht erst beim Anzeigen.
/// Eine Exception als Wert wird in verständlichen Worten beschrieben, eine Uhrzeit passend zur Sprache angezeigt.
/// </summary>
public sealed class Message(string key, params object[] values)
{
    public override string ToString() => Texts.Get(key, values.Select(v => v switch
    {
        Exception ex => Describe(ex),
        DateTime time => Texts.Time(time, seconds: false) + Texts.HalfOfDay(time),
        _ => v,
    }).ToArray());

    /// <summary>Kurzform für Fehlerberichte, ohne Werte wie Pfade oder Namen. Null, wenn es kein Fehler ist.</summary>
    public string? Anonymous => values.OfType<Exception>().FirstOrDefault() is { } error ? $"{key}: {Kind(error)}"
        : key is "KeyTaken" or "KeyInvalid" or "SoundMissing" or "AutostartDenied" or "NoApiKey" or "ClicksNeedKey" or "UpdateFailed" ? key
        : null;

    private static string Kind(Exception ex) => ex switch
    {
        TextException own => own.Message, // der Name des Textes
        BungieException bungie => $"Bungie {bungie.Code}",
        HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
        Win32Exception windows => $"Windows {windows.NativeErrorCode}",
        _ => $"{ex.GetType().Name} 0x{ex.HResult:X8}",
    };

    private static string Describe(Exception ex) => ex switch
    {
        TextException own => own.Text.ToString(),
        BungieException { IsPrivate: true } => Texts.Get("ErrorPrivate"),
        BungieException { IsMaintenance: true } or HttpRequestException { StatusCode: HttpStatusCode.ServiceUnavailable } => Texts.Get("ErrorMaintenance"),
        BungieException bungie => Texts.Get("ErrorBungie", bungie.Code),
        HttpRequestException { StatusCode: { } status } => Texts.Get("ErrorHttp", (int)status),
        HttpRequestException => Texts.Get("ErrorOffline"),
        OperationCanceledException or TimeoutException => Texts.Get("ErrorTimeout"),
        JsonException { LineNumber: { } line } => Texts.Get("ErrorJson", line + 1),

        UnauthorizedAccessException => Texts.Get("ErrorAccess"),
        InvalidDataException => Texts.Get("UpdateUnpack"),
        IOException => Texts.Get("ErrorFile"),
        WebView2RuntimeNotFoundException => Texts.Get("ErrorWebView"),
        Win32Exception windows => Texts.Get("ErrorWindows", windows.NativeErrorCode),
        _ => Texts.Get("ErrorUnexpected", ex.GetType().Name, $"0x{ex.HResult:X8}"),
    };
}

/// <summary>Ein Fehler mit eigenem Text für den Benutzer.</summary>
public class TextException(string key) : Exception(key)
{
    public Message Text { get; } = new(key);
}

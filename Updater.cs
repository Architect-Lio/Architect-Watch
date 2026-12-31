using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace Architect;

/// <summary>Meldung für den Benutzer, warum ein Update nicht geklappt hat.</summary>
public class UpdateException(string message) : Exception(message);

/// <summary>
/// Update per Klick in zwei Schritten: Die laufende App lädt und prüft das ZIP. Danach spielt die neue Version aus dem
/// Temp-Ordner sich selbst in den App-Ordner ein, denn die laufende App kann ihre eigenen Dateien nicht ersetzen.
/// Die Argumente und Signale müssen in allen künftigen Versionen gleich bleiben.
/// </summary>
public static class Updater
{
    public const string InstallArgument = "--einspielen";
    public const string AfterUpdateArgument = "--nach-update";
    public const string FailedArgument = "--update-fehler";
    public const string InstallerReady = "einspielen-bereit";
    public const string AppReady = "app-bereit";

    private const string TempPrefix = "Architect-Update-";
    private const string BackupName = "Update-Sicherung";
    private const string NewName = "Update-Neu";
    private static readonly TimeSpan Stalled = TimeSpan.FromSeconds(30);

    // Gehören dem Benutzer oder entstehen beim Benutzen
    private static readonly string[] Protected = ["settings.json", "Symbole", BackupName, NewName];

    /// <summary>False zum Beispiel unter "Programme", wo Windows Administratorrechte verlangt.</summary>
    public static bool CanWrite()
    {
        try
        {
            var file = Path.Combine(AppContext.BaseDirectory, Path.GetRandomFileName());
            File.WriteAllText(file, "");
            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // ---------- Schritt 1: laden und prüfen ----------

    /// <summary>Lädt das ZIP, prüft es und gibt den entpackten Ordner mit der neuen Architect.exe zurück.</summary>
    public static async Task<string> DownloadAsync(Release release, IProgress<int> progress, CancellationToken cancel)
    {
        if (release.Size <= 0 || release.Sha256.Length != 64)
            throw new UpdateException("GitHub nennt keine Prüfsumme.");

        var folder = Path.Combine(Path.GetTempPath(), TempPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var zip = Path.Combine(folder, "Architect.zip");
            await Load(release, zip, progress, cancel);
            return await Task.Run(() => Unpack(zip, Path.Combine(folder, "neu"), release.Version), cancel);
        }
        catch
        {
            Delete(folder);
            throw;
        }
    }

    private static async Task Load(Release release, string file, IProgress<int> progress, CancellationToken cancel)
    {
        using var http = new HttpClient();
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Architect");
        using var stalled = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        stalled.CancelAfter(Stalled);
        try
        {
            using var response = await http.GetAsync(UpdateCheck.DownloadUrl(release.Version),
                HttpCompletionOption.ResponseHeadersRead, stalled.Token);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(stalled.Token);
            await using var target = File.Create(file);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[128 * 1024];
            long total = 0;
            int count;
            while ((count = await source.ReadAsync(buffer, stalled.Token)) > 0)
            {
                stalled.CancelAfter(Stalled);
                total += count;
                if (total > release.Size) break;
                hash.AppendData(buffer, 0, count);
                await target.WriteAsync(buffer.AsMemory(0, count), stalled.Token);
                progress.Report((int)(total * 100 / release.Size));
            }
            if (total != release.Size) throw new UpdateException("Der Download ist unvollständig.");
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new UpdateException("Die Prüfsumme stimmt nicht.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpIOException && !cancel.IsCancellationRequested)
        {
            throw new UpdateException("Die Verbindung ist abgebrochen.");
        }
    }

    private static string Unpack(string zip, string target, Version version)
    {
        try
        {
            ZipFile.ExtractToDirectory(zip, target); // lehnt Pfade ab, die aus dem Ordner hinausführen
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            throw new UpdateException("Der Download ließ sich nicht entpacken.");
        }
        var app = Path.Combine(target, "Architect");
        var exe = Path.Combine(app, "Architect.exe");
        if (!File.Exists(exe) || !File.Exists(Path.Combine(app, "Architect.dll")))
            throw new UpdateException("Im Download fehlt die App.");
        var found = FileVersionInfo.GetVersionInfo(exe).ProductVersion?.Split('+')[0];
        if (UpdateCheck.Parse(found) != version) throw new UpdateException("Im Download steckt eine andere Version.");
        if (Protected.Any(name => Path.Exists(Path.Combine(app, name))))
            throw new UpdateException("Der Download enthält Dateien, die nicht hineingehören.");
        return app;
    }

    /// <summary>Startet die neue Version zum Einspielen. Danach muss sich die laufende App beenden.</summary>
    public static async Task StartInstallerAsync(string source)
    {
        using var ready = SingleInstance.Signal(InstallerReady);
        ready.Reset();
        using var installer = Start(Path.Combine(source, "Architect.exe"), InstallArgument,
            AppContext.BaseDirectory, Environment.ProcessId.ToString());
        if (await Task.Run(() => WaitFor(ready, installer))) return;
        Stop(installer);
        throw new UpdateException("Die neue Version startet nicht.");
    }

    // ---------- Schritt 2: einspielen (läuft in der neuen Version aus dem Temp-Ordner) ----------

    /// <summary>Ersetzt die App im Ordner und startet sie. Klappt etwas nicht, kommt der alte Stand zurück.</summary>
    public static void Install(string target, int oldProcess, SingleInstance instance)
    {
        using (var ready = SingleInstance.Signal(InstallerReady)) ready.Set();
        if (!WaitForExit(oldProcess) || !instance.TryTake(TimeSpan.FromSeconds(15))) return; // läuft noch, also nichts anfassen

        var exe = Path.Combine(target, "Architect.exe");
        var changes = new Stack<(string File, string? Backup)>();
        var worked = false;
        try
        {
            Replace(AppContext.BaseDirectory, target, changes);
            using var ready = SingleInstance.Signal(AppReady);
            ready.Reset();
            instance.Release();
            using var app = Start(exe, AfterUpdateArgument);
            worked = WaitFor(ready, app);
            if (!worked) Stop(app);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            // Unten kommt der alte Stand zurück
        }
        if (!worked)
        {
            Undo(changes);
            Start(exe, FailedArgument).Dispose();
        }
        Delete(Path.Combine(target, NewName));
        // Ist beim Zurückspielen etwas liegen geblieben, darf die Sicherung nicht weg.
        if (worked || changes.Count == 0) Delete(Path.Combine(target, BackupName));
    }

    private static void Replace(string source, string target, Stack<(string File, string? Backup)> changes)
    {
        var backup = Path.Combine(target, BackupName);
        var fresh = Path.Combine(target, NewName);
        if (Directory.Exists(backup)) Directory.Delete(backup, true);
        if (Directory.Exists(fresh)) Directory.Delete(fresh, true);

        // Erst alles daneben kopieren: Ist die Platte voll, ist noch nichts verändert. Danach wird nur noch umbenannt.
        var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(source, file)).ToList();
        foreach (var file in files) Copy(Path.Combine(source, file), Path.Combine(fresh, file));

        foreach (var file in files)
        {
            var path = Path.Combine(target, file);
            string? old = null;
            if (File.Exists(path))
            {
                old = Path.Combine(backup, file);
                Move(path, old);
            }
            changes.Push((path, old));
            Move(Path.Combine(fresh, file), path);
        }
    }

    private static void Undo(Stack<(string File, string? Backup)> changes)
    {
        var failed = new List<(string, string?)>();
        while (changes.TryPop(out var change))
        {
            try
            {
                if (File.Exists(change.File)) Retry(() => File.Delete(change.File));
                if (change.Backup != null) Move(change.Backup, change.File);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed.Add(change);
            }
        }
        failed.ForEach(changes.Push);
    }

    private static void Copy(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target);
    }

    private static void Move(string source, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Retry(() => File.Move(source, target));
    }

    /// <summary>Virenscanner halten neue Dateien oft einen Moment fest.</summary>
    private static void Retry(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (attempt < 8 && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(250);
            }
        }
    }

    // ---------- Gemeinsames ----------

    /// <summary>Räumt entpackte Updates weg, die nicht mehr gebraucht werden.</summary>
    public static void CleanUp()
    {
        try
        {
            foreach (var folder in Directory.GetDirectories(Path.GetTempPath(), TempPrefix + "*")) Delete(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Temp-Ordner nicht lesbar: dann bleibt es liegen
        }
    }

    private static void Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Wird noch benutzt: beim nächsten Start wieder
        }
    }

    private static Process Start(string exe, params string[] arguments) =>
        Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false })!;

    private static void Stop(Process process)
    {
        if (process.HasExited) return;
        process.Kill(entireProcessTree: true);
        process.WaitForExit(5000);
    }

    /// <summary>True, sobald sich der Prozess meldet. False, wenn er vorher endet oder zu lange braucht.</summary>
    private static bool WaitFor(EventWaitHandle ready, Process process)
    {
        for (var i = 0; i < 150; i++)
        {
            if (ready.WaitOne(200)) return true;
            if (process.HasExited) return ready.WaitOne(0);
        }
        return false;
    }

    private static bool WaitForExit(int id)
    {
        try
        {
            using var process = Process.GetProcessById(id);
            return process.WaitForExit(20000);
        }
        catch (ArgumentException)
        {
            return true; // schon beendet
        }
    }
}

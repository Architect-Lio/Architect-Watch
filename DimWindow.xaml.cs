using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Architect;

/// <summary>Ein Loadout aus DIM, bezogen auf einen Charakter. Icon und Background sind Bildadressen.</summary>
public record DimLoadout(string Id, string Character, int ClassType, string Name, string? Icon, string? Background);

/// <summary>Zahlen, die DIM zum aktuellen Charakter meldet. Null, wenn DIM sie nicht liefert.</summary>
public record DimState(int? Postmaster, int? Vault, string? Power);

/// <summary>Ein Gegenstand in einem Loadout.</summary>
public record DimItem(string Name, string? Icon);

/// <summary>Inhalt eines Loadouts. Missing = Gegenstände, die nicht mehr im Besitz sind.</summary>
public record DimDetails(List<DimItem> Items, int Missing);

/// <summary>
/// Zeigt DIM in der App. Loadouts laufen über die Schnittstelle, die DIM für das Elgato Stream Deck anbietet
/// (src/app/stream-deck im DIM-Quellcode). Statt über einen Netzwerk-Port läuft sie hier innerhalb des Fensters.
/// </summary>
public partial class DimWindow : Window
{
    private const string Root = "https://app.destinyitemmanager.com/";

    // Enthält die DIM-Anmeldung. Liegt bewusst nicht im App-Ordner, damit sie nie mit weitergegeben wird.
    private static readonly string DataFolder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".architect-dim");

    private const string BridgeScript = """
        (() => {
          if (window !== window.top || location.origin !== 'https://app.destinyitemmanager.com') return;
          const token = '%TOKEN%';
          localStorage.setItem('stream-deck-enabled', 'true');
          localStorage.setItem('stream-deck-auth', JSON.stringify({ instance: 'architect', token }));

          let active;
          class Bridge {
            readyState = 0;
            constructor() {
              active = this;
              setTimeout(() => {
                if (this.readyState !== 0) return;
                this.readyState = 1;
                this.onopen?.();
                this.receive({ action: 'connected' });
              });
            }
            send(data) { window.chrome.webview.postMessage(data); }
            receive(message) { this.onmessage?.({ data: JSON.stringify({ ...message, token }) }); }
            close() {
              if (this.readyState === 3) return;
              this.readyState = 3;
              setTimeout(() => this.onclose?.());
            }
          }

          window.WebSocket = new Proxy(window.WebSocket, {
            construct: (target, args) =>
              String(args[0]).startsWith('ws://localhost:9120/') ? new Bridge() : new target(...args),
          });
          window.chrome.webview.addEventListener('message', (e) => {
            if (active?.readyState === 1) active.receive(e.data);
          });
        })();
        """;

    // Liest nur, was DIM selbst im Fenster zwischengespeichert hat: Loadouts, Inventar und Item-Namen.
    private const string DetailsScript = """
        (async () => {
          // Fokus, Kinetik, Energie, Power, Helm, Arme, Brust, Beine, Klassengegenstand
          const buckets = [3284755031, 1498876634, 2465295065, 953998645, 3448274439, 3551918588, 14239492, 20886954, 1585787867];
          const result = {};
          try {
            const run = (request) => new Promise((ok, fail) => {
              request.onsuccess = () => ok(request.result);
              request.onerror = () => fail(request.error);
            });
            const known = await indexedDB.databases();
            if (!known.some((d) => d.name === 'keyval-store')) throw new Error('Kein DIM-Speicher');
            const db = await run(indexedDB.open('keyval-store'));
            const get = (key) => run(db.transaction('keyval').objectStore('keyval').get(key));
            const keys = await run(db.transaction('keyval').objectStore('keyval').getAllKeys());

            const profileKey = keys.find((k) => k === `profile-${location.pathname.split('/')[1]}`) ??
              keys.find((k) => String(k).startsWith('profile-'));
            if (!profileKey) throw new Error('Kein Profil');
            const account = profileKey.slice('profile-'.length);
            const profile = await get(profileKey);
            const synced = await get('dim-api-profile');

            const loadouts = {};
            const missing = {};
            for (const [key, value] of Object.entries(synced?.profiles ?? {}))
              if (key.startsWith(account))
                for (const l of Object.values(value.loadouts ?? {})) loadouts[l.id] = l.equipped.map((i) => i.hash);

            const hashes = {};
            const own = (list) => { for (const i of list ?? []) if (i.itemInstanceId) hashes[i.itemInstanceId] = i.itemHash; };
            own(profile?.profileInventory?.data?.items);
            for (const part of [profile?.characterInventories, profile?.characterEquipment])
              for (const c of Object.values(part?.data ?? {})) own(c.items);
            for (const [character, c] of Object.entries(profile?.characterLoadouts?.data ?? {}))
              c.loadouts.forEach((l, index) => {
                const id = `ingame-${character}-${index}`;
                const used = l.items.filter((i) => i.itemInstanceId !== '0');
                loadouts[id] = used.map((i) => hashes[i.itemInstanceId]).filter(Boolean);
                missing[id] = used.length - loadouts[id].length;
              });

            const needed = new Set(Object.values(loadouts).flat().map(String));
            const items = {};
            for (const key of keys.filter((k) => String(k).startsWith('d2-manifest-InventoryItem-chunk-'))) {
              const chunk = await get(key);
              for (const hash of needed) if (chunk[hash]) items[hash] = chunk[hash];
            }
            db.close();

            for (const [id, list] of Object.entries(loadouts))
              result[id] = { missing: missing[id] ?? 0, items: list.map((h) => items[h])
                .filter((i) => i && buckets.includes(i.inventory?.bucketTypeHash))
                .sort((a, b) => buckets.indexOf(a.inventory.bucketTypeHash) - buckets.indexOf(b.inventory.bucketTypeHash))
                .map((i) => ({ name: i.displayProperties.name, icon: i.displayProperties.icon })) };
          } catch (e) {
            console.warn('Architect: Loadout-Inhalt nicht lesbar', e);
          }
          window.chrome.webview.postMessage(JSON.stringify({ action: 'architectDetails', data: result }));
        })();
        0
        """;

    private Task? _init;
    private bool _openedByUser;
    private bool _unloaded;
    private TaskCompletionSource<List<DimLoadout>>? _loadoutRequest;
    private TaskCompletionSource? _stateRequest;
    private TaskCompletionSource<Dictionary<string, DimDetails>>? _detailsRequest;

    /// <summary>DIM hat neue Zahlen gemeldet.</summary>
    public event Action<DimState>? Reported;

    /// <summary>True, solange der Benutzer das Fenster offen oder minimiert hat.</summary>
    public bool InUse => _openedByUser && IsVisible;

    /// <summary>True, sobald DIM geladen und angemeldet ist.</summary>
    public bool Connected { get; private set; }

    /// <summary>Klasse des zuletzt gespielten Charakters: 0 Titan, 1 Jäger, 2 Warlock.</summary>
    public int? CurrentClass { get; private set; }


    /// <summary>True, wenn DIM in der App schon einmal benutzt wurde.</summary>
    public static bool WasUsed => Directory.Exists(DataFolder);

    /// <summary>True, wenn das Overlay angepinnt ist. DIM liegt dann davor, solange man es benutzt.</summary>
    public bool KeepInFront { get; set; }

    public DimWindow()
    {
        InitializeComponent();
        Activated += (_, _) => Topmost = KeepInFront;
        // Erst wenn feststeht, welches Fenster jetzt vorne ist
        Deactivated += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Background, StepBack);
        // Nur verstecken. Ob DIM noch gebraucht wird, entscheidet das Overlay.
        Closing += (_, e) =>
        {
            if (_unloaded) return;
            e.Cancel = true;
            Hide();
        };
        IsVisibleChanged += (_, _) => SaveMemory();
    }

    /// <summary>Beendet DIM mit allen Browser-Prozessen. Das Fenster ist danach nicht mehr benutzbar.</summary>
    public void Unload()
    {
        _unloaded = true;
        Connected = false;
        Browser.Dispose();
        Close();
    }

    /// <summary>Unsichtbar soll der Browser mit weniger Speicher auskommen. Loadouts ausrüsten geht dabei weiter.</summary>
    private void SaveMemory()
    {
        if (!_unloaded && Browser.CoreWebView2 is { } browser)
            browser.MemoryUsageTargetLevel = InUse ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
    }

    /// <summary>Lässt andere Programme, vor allem das Spiel, wieder vor DIM.</summary>
    private void StepBack()
    {
        if (IsActive || !Topmost) return;
        var front = GetForegroundWindow();
        // Ohne diesen Schritt läge DIM danach vor dem Fenster, zu dem man gerade gewechselt hat.
        if (front != IntPtr.Zero && (GetWindowLong(front, GwlExStyle) & WsExTopmost) == 0)
            SetWindowPos(new WindowInteropHelper(this).Handle, front, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate);
        Topmost = false;
    }

    private const int GwlExStyle = -20;
    private const int WsExTopmost = 0x8;
    private const uint SwpNoSize = 0x1;
    private const uint SwpNoMove = 0x2;
    private const uint SwpNoActivate = 0x10;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int width, int height, uint flags);

    /// <summary>Zeigt eine DIM-Seite an, zum Beispiel "loadouts".</summary>
    public async Task OpenAsync(string page)
    {
        if (!_openedByUser)
        {
            _openedByUser = true;
            var area = SystemParameters.WorkArea;
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
            Left = area.Left + (area.Width - Width) / 2;
            Top = area.Top + (area.Height - Height) / 2;
        }
        ShowInTaskbar = true;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();

        await Initialize();
        var current = Browser.Source?.AbsolutePath ?? "";
        if (!current.EndsWith("/" + page)) Browser.CoreWebView2.Navigate(Root + page);
    }

    /// <summary>Lädt DIM unsichtbar, damit die Loadout-Hotkeys funktionieren.</summary>
    public async Task StartHiddenAsync()
    {
        if (_init != null) return;
        ShowActivated = false;
        ShowInTaskbar = false;
        Left = Top = -32000; // WebView2 braucht zum Starten ein angezeigtes Fenster
        Show();
        try
        {
            await Initialize();
            if (!_openedByUser) Browser.CoreWebView2.Navigate(Root + "inventory");
        }
        finally
        {
            if (!_openedByUser) Hide();
        }
    }

    /// <summary>Lässt DIM die Daten neu laden, damit ein Charakterwechsel erkannt wird.</summary>
    public async Task RefreshAsync()
    {
        var request = new TaskCompletionSource();
        _stateRequest = request;
        Send(new { action = "refresh" });
        await Task.WhenAny(request.Task, Task.Delay(TimeSpan.FromSeconds(6)));
    }

    public async Task<List<DimLoadout>> GetLoadoutsAsync()
    {
        var request = new TaskCompletionSource<List<DimLoadout>>();
        _loadoutRequest = request;
        // Direkt nach dem ersten Laden beantwortet DIM manche Anfragen nicht, deshalb wiederholen.
        for (var attempt = 0; attempt < 10 && !request.Task.IsCompleted; attempt++)
        {
            Send(new { action = "requestLoadouts", device = "architect", requestId = "1" });
            await Task.WhenAny(request.Task, Task.Delay(TimeSpan.FromSeconds(4)));
        }
        return request.Task.IsCompleted ? await request.Task : throw new TimeoutException();
    }

    /// <summary>Fokus, Waffen und Rüstung je Loadout-Id. Fehlt ein Loadout, kennt DIM den Inhalt nicht.</summary>
    public async Task<Dictionary<string, DimDetails>> GetDetailsAsync()
    {
        var request = new TaskCompletionSource<Dictionary<string, DimDetails>>();
        _detailsRequest = request;
        await Browser.CoreWebView2.ExecuteScriptAsync(DetailsScript);
        return await request.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    public void Equip(string loadout, string character) =>
        Send(new { action = "equipLoadout", loadout, character });

    private void Send(object message)
    {
        if (!_unloaded) Browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message));
    }

    private async Task Initialize()
    {
        _init ??= InitializeCore();
        try
        {
            await _init;
        }
        catch
        {
            _init = null; // beim nächsten Mal neu versuchen
            throw;
        }
    }

    private async Task InitializeCore()
    {
        var environment = await CoreWebView2Environment.CreateAsync(null, DataFolder);
        await Browser.EnsureCoreWebView2Async(environment);
        SaveMemory();
        Browser.CoreWebView2.NavigationStarting += (_, _) => Connected = false;
        // Adresse zeigen, damit man vor dem Anmelden sieht, auf welcher Seite man ist.
        Browser.CoreWebView2.SourceChanged += (_, _) =>
            Title = "Architect – " + new Uri(Browser.CoreWebView2.Source).GetLeftPart(UriPartial.Authority);
        Browser.CoreWebView2.WebMessageReceived += OnMessage;
        await Browser.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
            BridgeScript.Replace("%TOKEN%", Guid.NewGuid().ToString()));
    }

    /// <summary>Bilder kommen als Pfad auf bungie.net. Andere Adressen werden nicht geladen.</summary>
    private static string? ImageUrl(JsonElement element, string name) =>
        element.TryGetProperty(name, out var path) && path.ValueKind == JsonValueKind.String &&
        path.GetString()!.StartsWith("/common/") ? "https://www.bungie.net" + path.GetString() : null;

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(Root)) return;
        using var json = JsonDocument.Parse(e.TryGetWebMessageAsString());
        Connected = true;
        var action = json.RootElement.GetProperty("action").GetString();
        if (action == "state")
        {
            if (json.RootElement.TryGetProperty("data", out var data))
            {
                if (data.TryGetProperty("character", out var character))
                    CurrentClass = character.GetProperty("class").GetInt32();
                Reported?.Invoke(new DimState(
                    data.TryGetProperty("postmaster", out var post) ? post.GetProperty("total").GetInt32() : null,
                    data.TryGetProperty("vault", out var vault) ? vault.GetProperty("vault").GetInt32() : null,
                    data.TryGetProperty("maxPower", out var power) ? power.GetProperty("total").GetString() : null));
            }
            _stateRequest?.TrySetResult();
        }
        if (action == "architectDetails")
        {
            _detailsRequest?.TrySetResult(json.RootElement.GetProperty("data").EnumerateObject().ToDictionary(
                l => l.Name,
                l => new DimDetails(
                    l.Value.GetProperty("items").EnumerateArray()
                        .Select(i => new DimItem(i.GetProperty("name").GetString() ?? "", ImageUrl(i, "icon"))).ToList(),
                    l.Value.GetProperty("missing").GetInt32())));
        }
        if (action != "loadouts") return;

        var loadouts = json.RootElement.GetProperty("data").GetProperty("loadouts").EnumerateArray()
            .Select(l =>
            {
                var inGame = l.TryGetProperty("inGameIcon", out var icon);
                return new DimLoadout(
                    l.GetProperty("loadout").GetString()!,
                    l.GetProperty("character").GetString()!,
                    l.GetProperty("classType").GetInt32(),
                    l.GetProperty("label").GetString()!,
                    inGame ? ImageUrl(icon, "icon") : ImageUrl(l, "icon"),
                    inGame ? ImageUrl(icon, "background") : null);
            })
            .ToList();
        _loadoutRequest?.TrySetResult(loadouts);
    }
}

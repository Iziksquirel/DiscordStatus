using System.Diagnostics;
using AddOnsMenuEntry;
using ChaosGate;
using Hud = HudLook.Look;

namespace DiscordStatus;

// Saved to data\pluginConfigs\DiscordStatus\config.json.
public sealed class Config
{
    /// <summary>The player's own Discord app; empty uses the built-in one.</summary>
    public string AppId { get; set; } = "";
    public bool ShowCharacter { get; set; } = true;
    public bool ShowArea { get; set; } = false;
    /// <summary>0 everywhere, 1 only in areas and dungeons, 2 only in root towns.</summary>
    public Share Share { get; set; } = Share.Everywhere;

    internal Options Options
    {
        get => new(Enum.IsDefined(Share) ? Share : Share.Everywhere, ShowArea, ShowCharacter);
        set => (Share, ShowArea, ShowCharacter) = value;
    }
}

// Shows the player's own character and place as a Discord status. The game's Status screen gets a page for the sharing
// options; nothing else in the game changes, and the only thing it talks to is the Discord app on the same PC.
public sealed class Plugin : IChaosPlugin
{
    // Scene updates whose second argument is the scene object (found by AreaMap, github.com/dotChaosGate/AreaMap, MPL-2.0).
    private const string FieldSignature = "55 41 57 41 56 56 57 53 48 81 EC E8 00 00 00 48 8D AC 24 80 00 00 00 48 C7 45 60 FE FF FF FF 48 89 D7 48 FF 82 50 B5 00 00";
    private const string TownSignature = "55 41 57 41 56 56 57 53 48 81 EC E8 00 00 00 48 8D AC 24 80 00 00 00 48 C7 45 60 FE FF FF FF 48 89 D7 48 89 CE 48 FF 82 20 70 00 00";
    // The Discord app everyone uses unless they enter their own. An Application ID is public, not a secret.
    private const string BuiltInAppId = "1586410992990953495";
    // A loading screen has no scene; after this many seconds the player is taken to have left the world.
    private const double LoadingTime = 20;
    private static readonly string[] ShareNames = ["Everywhere", "Only in areas and dungeons", "Only in root towns"];

    private PluginContext _ctx = null!;
    private Config _config = new();
    private DiscordLink? _link;
    private readonly StatusPage _page = new();
    private bool _pageTried;
    private AddOnsEntry? _entry;
    private Scene _field = null!, _town = null!;
    private Place? _place;
    private double _placeAt = -1, _nextRead, _saveDue = -1;
    private long _startedAt;

    public bool HasSettings => true;

    public void Initialize(PluginContext context)
    {
        _ctx = context;
        _config = context.LoadConfig<Config>();
        _config.AppId = (_config.AppId ?? "").Trim();
        _field = new Scene(context, "discordstatus-field", FieldSignature);
        _town = new Scene(context, "discordstatus-town", TownSignature);
        using (var game = Process.GetCurrentProcess()) _startedAt = new DateTimeOffset(game.StartTime).ToUnixTimeSeconds();
        _link = new DiscordLink(context.Log.Info);
        _entry = new AddOnsEntry("DiscordStatus", "Discord Status", () =>
        [
            $"Show where I am\t{ShareNames[(int)_config.Options.Share]}",
            $"Show the area's name\t{AddOnsEntry.OnOff(_config.ShowArea)}",
            $"Show name, level and class\t{AddOnsEntry.OnOff(_config.ShowCharacter)}",
        ], (row, step) => Set(() =>
        {
            if (row == 0) _config.Share = (Share)(((int)_config.Options.Share + step + ShareNames.Length) % ShareNames.Length);
            else if (row == 1) _config.ShowArea = !_config.ShowArea;
            else if (row == 2) _config.ShowCharacter = !_config.ShowCharacter;
        }));
        context.Update += OnUpdate;
    }

    public void Dispose()
    {
        _entry?.Dispose();
        _ctx.Update -= OnUpdate;
        _link?.Dispose();
        _field.Dispose();
        _town.Dispose();
        _page.Dispose();
        if (_saveDue >= 0) Save();
    }

    /// <summary>The options box and its hint in Custom HUD's look, only while Custom HUD draws the Status screen. Without it the game draws both.</summary>
    public void Draw()
    {
        if (!_page.Added || !Hud.Shared || _page.Own(_ctx.Game.Time) is not { } own) return;
        if (Hud.Begin("discordstatus-options", own.Wide, own.Scale, _ctx.Game.Time))
        {
            Hud.Over = true;                                         // Custom HUD's page fills the screen
            if (!own.Open) Hud.Label(Hud.At(4, 86) - new System.Numerics.Vector2(0, 22 * Hud.S), "Square: Discord sharing", own.Alpha);
            else Hud.Page("Discord Status", 160, 4, Lines(own.Row), true);
            Hud.Over = false;
        }
        Hud.End();
    }

    private List<(float X, float Y, uint Color, string Text)> Lines(int row)
    {
        var o = _page.Options;
        (string Name, string Value)[] rows =
        [
            ("Show where I am", ShareNames[(int)o.Share]),
            ("Show the area's name", AddOnsEntry.OnOff(o.ShowArea)),
            ("Show name, level and class", AddOnsEntry.OnOff(o.ShowCharacter)),
        ];
        var lines = new List<(float, float, uint, string)>();
        for (var i = 0; i < rows.Length; i++)
        {
            var (y, color) = (184 + 20 * i, i == row ? 0x20A0A0u : 0x808080u);
            if (i == row) lines.Add((53, y, color, ">"));
            lines.Add((67, y, color, rows[i].Name));
            lines.Add((270, y, color, rows[i].Value));
        }
        return lines;
    }

    private void OnUpdate()
    {
        var now = _ctx.Game.Time;
        if (_saveDue >= 0 && now >= _saveDue) Save();
        if (!_pageTried && _ctx.Memory.Available)
        {
            _pageTried = true;
            _ctx.Log.Info("status screen page: " + _page.Add(_ctx.Memory, _config.Options));
        }
        if (_page.Added) _page.Match(Hud.Shared);
        if (_page.Added && _page.Options is var chosen && chosen != _config.Options) Set(() => _config.Options = chosen);
        // The scene object is only safe to read right after the game used it, so the watches are looked at every frame.
        _field.Poll(now);
        _town.Poll(now);
        if (now < _nextRead) return;
        _nextRead = now + 1;
        var place = _town.Fresh(now) ? Place.FromTown(Read, _town.Object) : _field.Fresh(now) ? Place.FromField(Read, _field.Object) : null;
        if (place != null) { _place = place; _placeAt = now; }
        else if (_place != null && now - _placeAt > LoadingTime) _place = null;
        Publish();
    }

    private int Read(nint address, Span<byte> into) => _ctx.Memory.ReadBytes(address, into);

    private void Publish()
    {
        var id = AppId;
        if (!ValidId(id)) id = "";
        _link?.Set(id, _place == null ? null : new Activity(_config.ShowCharacter ? _place.Character() : "", _config.Options.Where(_place), _startedAt));
    }

    private string AppId => _config.AppId != "" ? _config.AppId : BuiltInAppId;

    // An ID is 17 to 20 digits.
    private static bool ValidId(string id) => id.Length is >= 17 and <= 20 && id.All(char.IsAsciiDigit);

    public void DrawSettings()
    {
        if (_page.Added) Ui.TextWrapped("These options are also in the game: press square on the Status screen.");
        var share = (int)_config.Options.Share;
        if (Ui.Combo("Show where I am", ref share, ShareNames)) Set(() => _config.Share = (Share)share);
        var character = _config.ShowCharacter;
        if (Ui.Checkbox("Show my name, level and class", ref character)) Set(() => _config.ShowCharacter = character);
        var area = _config.ShowArea;
        if (Ui.Checkbox("Show the area's name", ref area)) Set(() => _config.ShowArea = area);
        var id = _config.AppId;
        if (Ui.InputText("Own Discord app ID (optional)", ref id, 32)) Set(() => _config.AppId = id.Trim());
        if (!ValidId(AppId)) Ui.TextWrapped("An Application ID is a number of 17 to 20 digits.");
        Ui.Separator();
        if (_link != null && ValidId(AppId)) Ui.TextWrapped(_link.Status);
        var problem = _field.Problem ?? _town.Problem;
        if (problem != null) Ui.TextWrapped(problem);
        Ui.TextWrapped("Your status now:");
        if (_place == null) Ui.TextColored(Colors.Dim, "nothing (not in a town, area or dungeon)");
        else
        {
            if (_config.ShowCharacter && _place.Character() != "") Ui.TextWrapped(_place.Character());
            Ui.TextWrapped(_config.Options.Where(_place));
        }
    }

    private void Set(Action change)
    {
        change();
        if (_page.Added) _page.Options = _config.Options;
        _saveDue = _ctx.Game.Time + 0.6;
        _nextRead = 0;
    }

    private void Save()
    {
        _saveDue = -1;
        try { _ctx.SaveConfig(_config); }
        catch (Exception ex) { _ctx.Log.Error(ex, "settings could not be saved"); }
    }

    /// <summary>Watches one of the game's scene updates to learn where the scene object is. Changes no game code.</summary>
    private sealed class Scene : IDisposable
    {
        private readonly PluginContext _ctx;
        private readonly string _id, _signature;
        private nint _address;
        private RootWatch? _watch;
        private bool _failed;
        private double _nextTry, _hitAt = -1;
        private ulong _hits;

        public nint Object { get; private set; }
        public string? Problem { get; private set; }

        public Scene(PluginContext ctx, string id, string signature) { _ctx = ctx; _id = id; _signature = signature; }

        public bool Fresh(double now) => Object != 0 && _hitAt >= 0 && now - _hitAt < 0.15;

        public void Dispose() { _watch?.Dispose(); _watch = null; }

        public void Poll(double now)
        {
            if (_watch == null) { if (!_failed && now >= _nextTry) Arm(now); return; }
            if (!_watch.Latest(out var args, out var hits) || hits == _hits) return;
            _hits = hits;
            _hitAt = now;
            Object = (nint)args.Arg2;
        }

        private void Arm(double now)
        {
            _nextTry = now + 5;
            if (!_ctx.Memory.Available) { Problem = "ChaosGate can't read the game right now."; return; }
            if (_address == 0) _address = _ctx.Memory.Resolve(_id, _signature);
            if (_address == 0) { Fail("This game version isn't supported yet, so your place can't be read."); return; }
            foreach (var slot in new[] { 2, 3, 0, 1 })
            {
                _watch = _ctx.Memory.ArmRoot(slot, _address, out var why);
                if (_watch != null) { Problem = null; return; }
                if (why == RootArmFailure.SlotBusy) continue;
                if (why.IsPermanent()) { Fail($"This PC can't watch the game's scenes ({why})."); return; }
                Problem = "Getting ready...";
                return;
            }
            Problem = "Other plugins are using all of ChaosGate's scene watches.";
        }

        private void Fail(string text) { _failed = true; Problem = text; _ctx.Log.Info(_id + ": " + text); }
    }
}

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Game.Core;

namespace Game.Server
{
    /// <summary>Loads and saves editable world content. The files are the source of truth.</summary>
    public sealed class ContentFolderStore : IContentStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };

        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        public ContentFolderStore(string dir, string? privateDir = null)
        {
            Dir = dir;
            PrivateDir = string.IsNullOrWhiteSpace(privateDir) ? "" : privateDir;
            Directory.CreateDirectory(dir);
        }

        public string Dir { get; }
        public string PrivateDir { get; }

        private string? ReadMergedJson(string name)
        {
            var pubPath = Path.Combine(Dir, name);
            var privPath = !string.IsNullOrWhiteSpace(PrivateDir) ? Path.Combine(PrivateDir, name) : "";
            var hasPub = File.Exists(pubPath);
            var hasPriv = !string.IsNullOrWhiteSpace(privPath) && File.Exists(privPath);
            if (!hasPub && !hasPriv) return null;
            if (!hasPriv) return File.ReadAllText(pubPath, Utf8);
            if (!hasPub) return File.ReadAllText(privPath, Utf8);

            var pubNode = JsonNode.Parse(File.ReadAllText(pubPath, Utf8));
            var privNode = JsonNode.Parse(File.ReadAllText(privPath, Utf8));
            if (pubNode is JsonObject pubObj && privNode is JsonObject privObj)
            {
                // Normalize both sides first so a private override wins whichever alias it uses.
                if (name == "classes.json")
                {
                    NormalizeClassAttributes(pubObj);
                    NormalizeClassAttributes(privObj);
                }

                MergeJsonObject(pubObj, privObj);
                return pubObj.ToJsonString(JsonOptions);
            }
            return File.ReadAllText(privPath, Utf8);
        }

        private static JsonNode? JsonField(JsonObject obj, string name)
        {
            JsonNode? result = null;
            foreach (var pair in obj)
            {
                if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
                {
                    result = pair.Value;
                }
            }

            return result;
        }

        private static void NormalizeClassAttributes(JsonObject catalog)
        {
            if (JsonField(catalog, "attributes") is JsonArray attributes)
            {
                foreach (var node in attributes)
                {
                    if (node is JsonObject attr && JsonField(attr, "id") is JsonValue id &&
                        id.TryGetValue<string>(out var text) &&
                        CharacterStats.NormalizeId(text) == CharacterStats.IntelligenceId)
                    {
                        foreach (var key in attr.Select(p => p.Key).ToList())
                        {
                            if (string.Equals(key, "id", StringComparison.OrdinalIgnoreCase))
                            {
                                attr[key] = CharacterStats.IntelligenceId;
                            }
                        }
                    }
                }
            }

            if (JsonField(catalog, "classes") is JsonArray classes)
            {
                foreach (var node in classes)
                {
                    if (node is JsonObject cls)
                    {
                        foreach (var pair in cls)
                        {
                            if ((string.Equals(pair.Key, "start", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(pair.Key, "growth", StringComparison.OrdinalIgnoreCase)) &&
                                pair.Value is JsonObject values)
                            {
                                NormalizeAttributeFields(values);
                            }
                        }
                    }
                }
            }
        }

        private static void NormalizeAttributeFields(JsonObject values)
        {
            foreach (var key in values.Select(p => p.Key).ToList())
            {
                var id = CharacterStats.NormalizeId(key);
                if (Array.IndexOf(CharacterStats.AttrIds, id) < 0 || key == id)
                {
                    continue;
                }

                var hasCanonical = values.Select(p => p.Key).Any(k =>
                    k != key && string.Equals(k, id, StringComparison.OrdinalIgnoreCase));
                var value = values[key];
                values.Remove(key);
                if (!hasCanonical)
                {
                    values[id] = value;
                }
            }
        }

        private static void MergeJsonObject(JsonObject target, JsonObject overlay)
        {
            foreach (var kv in overlay)
            {
                if (kv.Value == null)
                {
                    target[kv.Key] = null;
                }
                else if (kv.Value is JsonObject overObj && target[kv.Key] is JsonObject targObj)
                {
                    MergeJsonObject(targObj, overObj);
                }
                else
                {
                    target[kv.Key] = kv.Value.DeepClone();
                }
            }
        }

        public ContentPack Load()
        {
            var pack = new ContentPack();
            pack.Templates = ReadList<NpcTemplateFile>("monsters.json").Templates ?? new List<NpcTemplate>();
            pack.Placements = ReadList<PlacementFile>("placements.json").Placements ?? new List<NpcPlacement>();
            pack.Items = ReadList<ItemFile>("items.json").Items ?? new List<ItemTemplate>();
            pack.Rooms = ReadList<RoomFile>("rooms.json").Rooms ?? new List<RoomOverride>();
            pack.Shop = ReadList<ShopFile>("shop.json").Shop ?? new List<ShopEntry>();
            pack.Help = ReadHelp();
            pack.Colors = ReadColors();
            pack.World = ReadWorld();
            pack.TownGrid = ReadCatalog("town-grid.json", TownGridData.CreateDefault);
            pack.Modifiers = ReadCatalog("modifiers.json", ModifierCatalog.CreateDefault);
            pack.Enchantments = ReadCatalog("enchantments.json", EnchantmentCatalog.CreateDefault);
            pack.Gems = ReadCatalog("gems.json", GemCatalog.CreateDefault);
            pack.Quality = ReadCatalog("quality.json", QualityCatalog.CreateDefault);
            pack.Upgrades = ReadCatalog("upgrades.json", UpgradeCatalog.CreateDefault);
            pack.Skills = ReadCatalog("skills.json", SkillCatalog.CreateDefault);
            pack.Classes = ReadCatalog("classes.json", ClassCatalog.CreateDefault);
            pack.Classes?.Normalize();
            pack.Affinities = ReadCatalog("affinities.json", AffinityCatalog.CreateDefault);
            pack.Foods = ReadCatalog("foods.json", FoodCatalog.CreateDefault);
            pack.SpatialSkills = ReadCatalog("spatial_skills.json", SpatialSkillCatalog.CreateDefault);
            pack.ClassSkills = ReadCatalog("class_skills.json", ClassSkillCatalog.CreateDefault);
            pack.QuirkyStatuses = ReadCatalog("quirky_statuses.json", QuirkyStatusCatalog.CreateDefault);
            return pack;
        }

        public void SavePlacements(IList<NpcPlacement> placements)
        {
            Write("placements.json", new PlacementFile { Placements = placements.ToList() });
        }

        public void SaveRooms(IList<RoomOverride> rooms)
        {
            Write("rooms.json", new RoomFile { Rooms = rooms.ToList() });
        }

        public void SeedIfMissing(ContentPack pack)
        {
            if (!File.Exists(Path.Combine(Dir, "monsters.json")))
            {
                Write("monsters.json", new NpcTemplateFile { Templates = pack.Templates });
            }

            if (!File.Exists(Path.Combine(Dir, "placements.json")))
            {
                Write("placements.json", new PlacementFile { Placements = pack.Placements });
            }

            if (!File.Exists(Path.Combine(Dir, "items.json")))
            {
                Write("items.json", new ItemFile { Items = pack.Items });
            }

            if (!File.Exists(Path.Combine(Dir, "rooms.json")))
            {
                Write("rooms.json", new RoomFile { Rooms = pack.Rooms });
            }

            if (!File.Exists(Path.Combine(Dir, "shop.json")))
            {
                Write("shop.json", new ShopFile { Shop = pack.Shop });
            }

            if (!File.Exists(Path.Combine(Dir, "colors.json")))
            {
                Write("colors.json", ColorScheme.CreateDefault());
            }

            if (!File.Exists(Path.Combine(Dir, "world.json")))
            {
                Write("world.json", pack.World ?? new WorldSettings());
            }

            SeedCatalog("modifiers.json", pack.Modifiers ?? ModifierCatalog.CreateDefault());
            SeedCatalog("enchantments.json", pack.Enchantments ?? EnchantmentCatalog.CreateDefault());
            SeedCatalog("gems.json", pack.Gems ?? GemCatalog.CreateDefault());
            SeedCatalog("quality.json", pack.Quality ?? QualityCatalog.CreateDefault());
            SeedCatalog("upgrades.json", pack.Upgrades ?? UpgradeCatalog.CreateDefault());
            SeedCatalog("skills.json", pack.Skills ?? SkillCatalog.CreateDefault());
            SeedCatalog("classes.json", pack.Classes ?? ClassCatalog.CreateDefault());
            SeedCatalog("affinities.json", pack.Affinities ?? AffinityCatalog.CreateDefault());
            SeedCatalog("foods.json", pack.Foods ?? FoodCatalog.CreateDefault());
            SeedCatalog("spatial_skills.json", pack.SpatialSkills ?? SpatialSkillCatalog.CreateDefault());

            if (!File.Exists(Path.Combine(Dir, "help.json")))
            {
                Write("help.json", new HelpFile
                {
                    En = new Dictionary<string, string>
                    {
                        ["help"] = Loc.T("en", "help"),
                        ["help.look"] = Loc.T("en", "help.look")
                    },
                    ZhTw = new Dictionary<string, string>
                    {
                        ["help"] = Loc.T("zh-TW", "help"),
                        ["help.look"] = Loc.T("zh-TW", "help.look")
                    }
                });
            }
        }

        public string Stamp()
        {
            if (!Directory.Exists(Dir))
            {
                return "";
            }

            var parts = Directory.GetFiles(Dir, "*.json")
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .Select(f => Path.GetFileName(f) + ":" + File.GetLastWriteTimeUtc(f).Ticks + ":" + new FileInfo(f).Length)
                .ToList();
            if (!string.IsNullOrWhiteSpace(PrivateDir) && Directory.Exists(PrivateDir))
            {
                parts.AddRange(Directory.GetFiles(PrivateDir, "*.json")
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .Select(f => "priv/" + Path.GetFileName(f) + ":" + File.GetLastWriteTimeUtc(f).Ticks + ":" + new FileInfo(f).Length));
            }
            return string.Join("|", parts);
        }

        private T ReadCatalog<T>(string name, Func<T> fallback)
        {
            var json = ReadMergedJson(name);
            if (json == null)
            {
                return fallback();
            }

            var value = JsonSerializer.Deserialize<T>(json, JsonOptions);
            if (value == null)
            {
                throw new InvalidOperationException(name + " is empty or invalid.");
            }

            return value;
        }

        private void SeedCatalog(string name, object value)
        {
            if (!File.Exists(Path.Combine(Dir, name)))
            {
                Write(name, value);
            }
        }

        private T ReadList<T>(string name) where T : new()
        {
            var json = ReadMergedJson(name);
            if (json == null)
            {
                return new T();
            }
            var value = JsonSerializer.Deserialize<T>(json, JsonOptions);
            if (value == null)
            {
                throw new InvalidOperationException(name + " is empty or invalid.");
            }

            return value;
        }

        private WorldSettings ReadWorld()
        {
            var json = ReadMergedJson("world.json");
            if (json == null)
            {
                return new WorldSettings();
            }

            var settings = JsonSerializer.Deserialize<WorldSettings>(json, JsonOptions);
            if (settings == null)
            {
                throw new InvalidOperationException("world.json is empty or invalid.");
            }

            return settings;
        }

        private ColorScheme ReadColors()
        {
            var path = Path.Combine(Dir, "colors.json");
            if (!File.Exists(path))
            {
                return ColorScheme.CreateDefault();
            }

            var scheme = JsonSerializer.Deserialize<ColorScheme>(File.ReadAllText(path, Utf8), JsonOptions);
            if (scheme == null || scheme.Codes == null || scheme.Codes.Count == 0)
            {
                throw new InvalidOperationException("colors.json is empty or invalid.");
            }

            return scheme;
        }

        private Dictionary<string, Dictionary<string, string>> ReadHelp()
        {
            var path = Path.Combine(Dir, "help.json");
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path))
            {
                return result;
            }

            var file = JsonSerializer.Deserialize<HelpFile>(File.ReadAllText(path, Utf8), JsonOptions) ?? new HelpFile();
            if (file.En != null)
            {
                result["en"] = file.En;
            }

            if (file.ZhTw != null)
            {
                result["zh-TW"] = file.ZhTw;
            }

            return result;
        }

        private void Write(string name, object value)
        {
            var path = Path.Combine(Dir, name);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(value, JsonOptions), Utf8);
            File.Copy(tmp, path, true);
            File.Delete(tmp);
        }

        private sealed class NpcTemplateFile
        {
            public List<NpcTemplate>? Templates { get; set; }
        }

        private sealed class PlacementFile
        {
            public List<NpcPlacement>? Placements { get; set; }
        }

        private sealed class ItemFile
        {
            public List<ItemTemplate>? Items { get; set; }
        }

        private sealed class RoomFile
        {
            public List<RoomOverride>? Rooms { get; set; }
        }

        private sealed class ShopFile
        {
            public List<ShopEntry>? Shop { get; set; }
        }

        private sealed class HelpFile
        {
            public Dictionary<string, string>? En { get; set; }
            [System.Text.Json.Serialization.JsonPropertyName("zh-TW")]
            public Dictionary<string, string>? ZhTw { get; set; }
        }
    }

    /// <summary>Watches the content folder and reloads valid changes into the running world.</summary>
    public sealed class ContentWatcher : IDisposable
    {
        private readonly ContentFolderStore _store;
        private readonly Func<IGameWorld> _world;
        private readonly Action<string> _log;
        private readonly FileSystemWatcher _watcher;
        private readonly Timer _debounce;
        private readonly Timer _fallback;
        private readonly object _sync = new object();
        private string _stamp;
        private bool _disposed;

        public ContentWatcher(ContentFolderStore store, IGameWorld world, Action<string> log)
            : this(store, () => world, log)
        {
        }

        public ContentWatcher(ContentFolderStore store, Func<IGameWorld> world, Action<string> log)
        {
            _store = store;
            _world = world;
            _log = log;
            _stamp = store.Stamp();
            _debounce = new Timer(_ => ReloadNow("file change"), null, Timeout.Infinite, Timeout.Infinite);
            _fallback = new Timer(_ => CheckStamp(), null, 5000, 5000);
            _watcher = new FileSystemWatcher(store.Dir)
            {
                Filter = "*.json",
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                EnableRaisingEvents = true
            };
            _watcher.Changed += OnChanged;
            _watcher.Created += OnChanged;
            _watcher.Deleted += OnChanged;
            _watcher.Renamed += OnChanged;
        }

        public string? LastError { get; private set; }

        public bool ReloadNow(string reason)
        {
            lock (_sync)
            {
                try
                {
                    var pack = _store.Load();
                    var error = pack.Validate() ?? _world().ApplyContent(pack);
                    _stamp = _store.Stamp();
                    if (error != null)
                    {
                        LastError = error;
                        var message = "Content reload failed (" + reason + "): " + error + ". Keeping the last good content.";
                        _log(message);
                        _world().AdminNotice?.Invoke(message);
                        return false;
                    }

                    LastError = null;
                    _log("Content reloaded (" + reason + ").");
                    return true;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    var message = "Content reload failed (" + reason + "): " + ex.Message + ". Keeping the last good content.";
                    _log(message);
                    _world().AdminNotice?.Invoke(message);
                    return false;
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _watcher.Dispose();
            _debounce.Dispose();
            _fallback.Dispose();
        }

        private void OnChanged(object sender, FileSystemEventArgs e)
        {
            _debounce.Change(400, Timeout.Infinite);
        }

        private void CheckStamp()
        {
            var stamp = _store.Stamp();
            if (!string.Equals(stamp, _stamp, StringComparison.Ordinal))
            {
                ReloadNow("periodic check");
            }
        }
    }
}

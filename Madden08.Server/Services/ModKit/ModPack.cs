using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Madden08.Server.Services.ModKit;

public record PackMeta(string Name, string Author, string Version, string Description);

/// <summary>A shareable mod pack (.m08pack zip): pack.json + entries/gamedata_NNN.db + files/&lt;name&gt;.</summary>
public class ModPack
{
    public const int Format = 1;
    public PackMeta Meta { get; set; } = new("", "", "", "");
    public Dictionary<string, string> Base { get; set; } = [];
    public List<FieldChange> RosterChanges { get; set; } = [];
    /// <summary>Which workspace roster the changes came from: "DB_TEMPLATES.dat" (entry 5) or a .ros file name.</summary>
    public string? RosterTarget { get; set; }
    public Dictionary<int, byte[]> GamedataEntries { get; set; } = [];
    public Dictionary<string, byte[]> Files { get; set; } = [];

    static JsonNode? ToNode(object? v) => v switch
    {
        null => null,
        JsonElement e => JsonNode.Parse(e.GetRawText()),
        int or long or short or byte or uint => JsonValue.Create(Convert.ToInt64(v)),
        _ => JsonValue.Create(v.ToString())
    };

    static object? FromNode(JsonNode? n) => n == null ? null
        : n.GetValueKind() == JsonValueKind.Number ? n.GetValue<long>() is var l && l is >= int.MinValue and <= int.MaxValue ? (object)(int)l : l
        : n.ToString();

    public static void Write(ModPack p, string path)
    {
        var json = new JsonObject
        {
            ["format"] = Format, ["name"] = p.Meta.Name, ["author"] = p.Meta.Author, ["version"] = p.Meta.Version,
            ["description"] = p.Meta.Description, ["created"] = DateTime.UtcNow.ToString("o"),
            ["base"] = new JsonObject(p.Base.Select(kv => KeyValuePair.Create(kv.Key, (JsonNode?)kv.Value))),
            ["roster"] = new JsonObject { ["changes"] = new JsonArray(p.RosterChanges.Select(c => (JsonNode?)new JsonObject
            {
                ["table"] = c.Table,
                ["key"] = new JsonObject(c.Key.Select(kv => KeyValuePair.Create(kv.Key, ToNode(kv.Value)))),
                ["field"] = c.Field, ["old"] = ToNode(c.Old), ["new"] = ToNode(c.New)
            }).ToArray()) },
            ["gamedataEntries"] = new JsonArray(p.GamedataEntries.Keys.Order().Select(k => (JsonNode?)k).ToArray()),
            ["rosterTarget"] = p.RosterTarget,
            ["files"] = new JsonArray(p.Files.Keys.Order().Select(k => (JsonNode?)k).ToArray()),
        };
        var tmp = path + ".writing";
        if (File.Exists(tmp)) File.Delete(tmp);
        using (var z = ZipFile.Open(tmp, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("pack.json").Open()))
                w.Write(json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            foreach (var (i, b) in p.GamedataEntries) { using var s = z.CreateEntry($"entries/gamedata_{i:D3}.db").Open(); s.Write(b); }
            foreach (var (n, b) in p.Files)
            {
                if (n != Path.GetFileName(n)) throw new ArgumentException($"Pack file names can't contain folders: '{n}'.");
                using var s = z.CreateEntry($"files/{n}").Open(); s.Write(b);
            }
        }
        File.Move(tmp, path, true);
    }

    public static ModPack Read(string path)
    {
        ZipArchive z;
        try { z = ZipFile.OpenRead(path); }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { throw new InvalidDataException($"{Path.GetFileName(path)} is not a mod pack (not a zip file).", ex); }
        using (z)
        {
            var pj = z.GetEntry("pack.json") ?? throw new InvalidDataException("This is not a mod pack: pack.json is missing.");
            JsonNode root;
            using (var r = new StreamReader(pj.Open()))
                try { root = JsonNode.Parse(r.ReadToEnd()) ?? throw new InvalidDataException("pack.json is empty."); }
                catch (JsonException ex) { throw new InvalidDataException("pack.json is damaged.", ex); }
            try { return Parse(root, z); }
            catch (Exception ex) when (ex is not InvalidDataException)
            { throw new InvalidDataException($"pack.json is damaged: {ex.Message}", ex); }
        }
    }

    static ModPack Parse(JsonNode root, ZipArchive z)
    {
        {
            int fmt = root["format"]?.GetValue<int>() ?? 0;
            if (fmt > Format) throw new InvalidDataException($"This pack was made by a newer version of the editor (format {fmt}); update the editor.");
            if (fmt < 1) throw new InvalidDataException("pack.json has no valid format number.");
            byte[] Bytes(string name)
            {
                var e = z.GetEntry(name) ?? throw new InvalidDataException($"Pack is missing {name}.");
                using var s = e.Open(); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray();
            }
            return new ModPack
            {
                Meta = new(root["name"]?.ToString() ?? "", root["author"]?.ToString() ?? "", root["version"]?.ToString() ?? "", root["description"]?.ToString() ?? ""),
                Base = root["base"]?.AsObject().ToDictionary(kv => kv.Key, kv => kv.Value?.ToString() ?? "") ?? [],
                RosterChanges = root["roster"]?["changes"]?.AsArray().Select(c => new FieldChange(
                    c!["table"]!.ToString(),
                    c["key"]!.AsObject().ToDictionary(kv => kv.Key, kv => FromNode(kv.Value)!),
                    c["field"]!.ToString(), FromNode(c["old"]), FromNode(c["new"]))).ToList() ?? [],
                GamedataEntries = root["gamedataEntries"]?.AsArray().Select(n => n!.GetValue<int>()).ToDictionary(i => i, i => Bytes($"entries/gamedata_{i:D3}.db")) ?? [],
                RosterTarget = root["rosterTarget"]?.ToString(),
                Files = root["files"]?.AsArray().Select(n => n!.ToString()).ToDictionary(n => n, n => Bytes($"files/{n}")) ?? [],
            };
        }
    }
}

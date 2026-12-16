using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

var rt = args is ["--game", "rt", ..];
if (rt || args is ["--game", "wotr", ..]) args = args[2..];
var module = rt ? "Code" : "Assembly-CSharp";
if (args is ["--assembly", var name, ..])
{
    if (!Regex.IsMatch(name, @"\A[A-Za-z0-9_][A-Za-z0-9_.-]*\z")) return 2;
    module = name;
    args = args[2..];
}
if (args.Length is < 2 or > 3 ||
    (args[0] == "patches" && (rt || module != "Assembly-CSharp")) ||
    args[0] is not ("types" or "shape" or "methods" or "callers" or "callees" or "patches") ||
    string.IsNullOrWhiteSpace(args[1]) ||
    !int.TryParse(args.Length == 3 ? args[2] : "20", out var limit) || limit is < 1 or > 200)
{
    Console.Error.WriteLine("From repo root: dotnet run -c Release --project tools/engine -- [--game wotr|rt] [--assembly NAME] types|shape|methods|callers|callees|patches TEXT [1-200] (patches is WotR only)");
    return 2;
}

if (!File.Exists(Path.Combine("tools", "engine", "Engine.csproj")))
{
    Console.Error.WriteLine("Run from the repository root.");
    return 2;
}

var query = args[1];
bool Match(string text) => text.Contains(query, StringComparison.OrdinalIgnoreCase);

void Print(IEnumerable<string> rows)
{
    var count = 0;
    foreach (var row in rows)
    {
        if (++count > limit)
        {
            Console.WriteLine($"... more matches (limit {limit})");
            return;
        }
        Console.WriteLine(row);
    }
    if (count == 0)
        Console.WriteLine("No matches.");
}

if (args[0] == "patches")
{
    // Search current sources on every invocation to include uncommitted patches.
    var root = Path.Combine("src", "WOTRMultiplayer", "HarmonyPatches");
    var pattern = new Regex(@"\[HarmonyPatch\(typeof\(([\w.]+)\),\s*(?:nameof\((?:[\w.]+\.)?(\w+)\)|""([^""]+)"")");
    IEnumerable<string> Patches()
    {
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var number = 0;
            foreach (var line in File.ReadLines(file))
            {
                number++;
                var m = pattern.Match(line);
                if (!m.Success) continue;
                var target = $"{m.Groups[1]}::{m.Groups[2]}{m.Groups[3]}";
                if (Match(target))
                    yield return $"{file}:{number} {target}";
            }
        }
    }
    Print(Patches());
    return 0;
}

var variable = rt ? "RT_PATH" : "WOTR_PATH";
var game = Environment.GetEnvironmentVariable(variable) ?? (rt ? "" : Path.Combine("bin", "live", "Host"));
var data = Path.Combine(game, rt ? "WH40KRT_Data" : "Wrath_Data");
var assembly = Path.Combine(data, "Managed", module + ".dll");
if (string.IsNullOrWhiteSpace(game) || !File.Exists(assembly))
{
    Console.Error.WriteLine($"Cannot find {module}.dll. Set {variable} to the game directory and check the assembly name.");
    return 2;
}

var versionFile = Path.Combine(data, "StreamingAssets", "Version.info");
var version = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : "unknown build";
using var dll = File.OpenRead(assembly);
var identity = Convert.ToHexString(SHA256.HashData(dll)) + " " + version;
var cache = Directory.CreateDirectory(Path.Combine("bin", "engine")).FullName;
var path = Path.Combine(cache, $"metadata-v1-{(rt ? "rt" : "wotr")}-{module}.bin");
BinaryReader OpenIndex() => new(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete));
Console.Error.WriteLine(module + " SHA256 " + identity);

// Read only matching definitions. Signatures include constructed generic types
// that the compact call index intentionally erases.
if (args[0] == "shape")
{
    dll.Position = 0;
    using var pe = new PEReader(dll);
    Print(new MetadataIndex(pe.GetMetadataReader()).Shape(Match));
    return 0;
}

bool ValidCache()
{
    if (!File.Exists(path)) return false;
    using var input = OpenIndex();
    return input.ReadString() == identity;
}

if (!ValidCache())
{
    Console.Error.WriteLine("Indexing game metadata...");
    dll.Position = 0;
    using var pe = new PEReader(dll);
    var temporary = Path.Combine(cache, Path.GetRandomFileName());
    try
    {
        using (var output = new BinaryWriter(File.Create(temporary)))
        {
            output.Write(identity);
            new MetadataIndex(pe.GetMetadataReader()).Write(pe, output);
        }
        File.Move(temporary, path, true);
    }
    finally { File.Delete(temporary); }
}

using var reader = OpenIndex();
if (reader.ReadString() != identity) throw new IOException("Game index changed. Retry.");
var types = Enumerable.Range(0, reader.ReadInt32()).Select(_ => reader.ReadString()).ToList();
if (args[0] == "types")
{
    Print(types.Where(Match));
    return 0;
}
var symbols = new Dictionary<int, string>();
for (var count = reader.ReadInt32(); count > 0; count--)
    symbols.Add(reader.ReadInt32(), reader.ReadString());
string Label(int token) => $"0x{token:X8} {symbols[token]}";
var matches = symbols.Where(p => Match(p.Value) || query.Equals($"0x{p.Key:X8}", StringComparison.OrdinalIgnoreCase))
    .Select(p => p.Key).ToHashSet();
if (args[0] == "methods")
{
    Print(matches.Where(t => (t >> 24) == 6).Order().Select(Label));
    return 0;
}

IEnumerable<string> Calls()
{
    for (var count = reader.ReadInt32(); count > 0; count--)
    {
        var edge = MetadataIndex.Call.Read(reader);
        if (matches.Contains(args[0] == "callers" ? edge.Callee : edge.Caller))
            yield return $"{Label(edge.Caller)} IL_{edge.Offset:X4} {edge.Opcode} -> {Label(edge.Callee)}";
    }
}
Print(Calls());
return 0;

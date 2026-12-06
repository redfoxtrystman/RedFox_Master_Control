using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using PKVault.Core.Cobblemon;

namespace PKVault.Core;

public record CobblemonSnapshotRequest(int Port, string Token);
public record CobblemonWorldRequest(string WorldPath);
public record CobblemonIconRequest(string WorldPath,string FileKey);
public record CobblemonBankRequest(string WorldPath, Guid Player, Guid Pokemon, string Direction, int Box, int Slot, string? SharedBoxId=null, int? SharedSlot=null);
public record CobblemonLiveMoveRequest(string WorldPath, Guid Session, Guid Player, Guid Pokemon, int SourceBox, int SourceSlot, int TargetBox, int TargetSlot);
public record CobblemonOfflineMoveRequest(string WorldPath, Guid Player, Guid Pokemon, int SourceBox, int SourceSlot, int TargetBox, int TargetSlot);

public record CobblemonTransferRequest(int Port, string Token, Guid Transaction, string Direction, Guid Pokemon, int Box, int Slot);

[Route("api/cobblemon")]
public sealed class CobblemonSnapshotController(ISettingsService settingsService, ISessionService sessionService, IBoxLoader boxLoader, IPkmVariantLoader pkmVariantLoader, IBankLoader bankLoader)
{
    // Only the desktop host opts in. No remote/backend hosting by default.
    public static bool DesktopEnabled { get; set; }
    private static readonly Lazy<Task<StaticSpeciesData>> CanonicalSpecies =
        new(() => StaticSpeciesLoader.LoadData("en"));

    [HttpPost("transfer")]
    public async Task<string> Transfer(CobblemonTransferRequest request)
    {
        if (!DesktopEnabled || request.Port < 1024 || request.Port > 65535 ||
            request.Token is null || request.Token.Length != 43 ||
            request.Token.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')))
            throw new InvalidOperationException("Invalid local desktop connection");
        using var client = new LocalPcClient(new Uri($"http://127.0.0.1:{request.Port}/v1/pc"), request.Token);
        return await client.TransferAsync(request.Transaction, request.Direction, request.Pokemon, request.Box, request.Slot);
    }

    [HttpPost("snapshot")]
    public async Task<string> Snapshot(CobblemonSnapshotRequest request)
    {
        if (!DesktopEnabled)
            throw new InvalidOperationException("The local Minecraft connection requires PKVault Desktop.");
        if (request.Port < 1024 || request.Port > 65535 ||
            request.Token is null || request.Token.Length != 43 ||
            request.Token.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_')))
            throw new ArgumentException("Invalid local Minecraft link.");
        using var client = new LocalPcClient(new Uri($"http://127.0.0.1:{request.Port}/v1/pc"), request.Token);
        var payload = await client.ReadPcAsync();
        return await AddCanonical(JsonNode.Parse(payload.GetRawText())!.AsObject());
    }

    [HttpPost("live-move")]
    public async Task<string> LiveMove(CobblemonLiveMoveRequest request)
    {
        if (!DesktopEnabled) throw new InvalidOperationException("World editing requires PKVault Desktop.");
        var snapshot=await CobblemonWorldReader.Read(request.WorldPath);
        if(snapshot["worldLive"]?.GetValue<bool>()!=true||snapshot["worldSession"]?.GetValue<string>()!=request.Session.ToString("D")||snapshot["playerId"]?.GetValue<string>()!=request.Player.ToString("D"))throw new InvalidOperationException("World session changed.");
        var source=CobblemonEditSession.Source(snapshot,request.SourceBox,request.SourceSlot,request.Pokemon);
        CobblemonEditSession.Empty(snapshot,request.TargetBox,request.TargetSlot);
        await CobblemonEditSession.Stage(sessionService,new(request.WorldPath,request.Player,request.Pokemon,"MOVE",request.SourceBox,request.SourceSlot,request.TargetBox,request.TargetSlot,null,null,source,()=>CobblemonLiveMove.Move(request.WorldPath,request.Session,request.Player,request.Pokemon,request.SourceBox,request.SourceSlot,request.TargetBox,request.TargetSlot)));
        return await ReadWorld(request.WorldPath);
    }

    [HttpPost("offline-move")]
    public async Task<string> OfflineMove(CobblemonOfflineMoveRequest request)
    {
        if (!DesktopEnabled) throw new InvalidOperationException("World editing requires PKVault Desktop.");
        var snapshot=await CobblemonWorldReader.Read(request.WorldPath);
        if(snapshot["worldLive"]?.GetValue<bool>()==true||snapshot["playerId"]?.GetValue<string>()!=request.Player.ToString("D"))throw new InvalidOperationException("Close Minecraft or select the correct player.");
        if(request.SourceBox<0||request.TargetBox<0)throw new InvalidOperationException("Offline direct party moves are not supported yet.");
        var source=CobblemonEditSession.Source(snapshot,request.SourceBox,request.SourceSlot,request.Pokemon);
        CobblemonEditSession.Empty(snapshot,request.TargetBox,request.TargetSlot);
        await CobblemonEditSession.Stage(sessionService,new(request.WorldPath,request.Player,request.Pokemon,"MOVE",request.SourceBox,request.SourceSlot,request.TargetBox,request.TargetSlot,null,null,source,()=>CobblemonOfflineMove.Move(request.WorldPath,request.Player,request.Pokemon,request.SourceBox,request.SourceSlot,request.TargetBox,request.TargetSlot)));
        return await ReadWorld(request.WorldPath);
    }

    // World directories are discovered from existing SAVE_GLOBS, not another settings store.
    [HttpGet("worlds")]
    public string Worlds()
    {
        if (!DesktopEnabled) return "[]";
        return CobblemonWorldReader.Serialize(DiscoverWorlds(settingsService.GetSettings().SettingsMutable.SAVE_GLOBS));
    }

    public static JsonArray DiscoverWorlds(IEnumerable<string> globs)
    {
        var worlds=new JsonArray();
        var seen=new HashSet<string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
        foreach(var glob in globs)
        {
            if(string.IsNullOrWhiteSpace(glob)||glob.StartsWith("!")||glob.IndexOfAny(new[]{'*','?'})>=0)continue;
            try
            {
                var dir=Path.TrimEndingDirectorySeparator(Path.GetFullPath(glob));
                if(File.Exists(dir)&&string.Equals(Path.GetFileName(dir),"level.dat",StringComparison.OrdinalIgnoreCase))dir=Path.GetDirectoryName(dir)!;
                if(!Directory.Exists(dir))continue;
                var candidates=File.Exists(Path.Combine(dir,"level.dat"))?new[]{dir}:Directory.EnumerateDirectories(dir).Take(512);
                foreach(var candidate in candidates)
                {
                    if((File.GetAttributes(candidate)&FileAttributes.ReparsePoint)!=0||!File.Exists(Path.Combine(candidate,"level.dat"))||!seen.Add(candidate))continue;
                    worlds.Add(JsonValue.Create(candidate));
                    if(worlds.Count>=512)return worlds;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
        }
        return worlds;
    }

    [HttpPost("icon")]
    public async Task<string> Icon(CobblemonIconRequest request)
    {
        if(!DesktopEnabled||!Path.IsPathFullyQualified(request.WorldPath)||request.FileKey.Length!=64||request.FileKey.Any(c=>!(c is >= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new ArgumentException("Invalid native icon reference.");
        var world=Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.WorldPath));
        if(string.Equals(Path.GetFileName(world),"level.dat",StringComparison.OrdinalIgnoreCase))world=Path.GetDirectoryName(world)!;
        if(!File.Exists(Path.Combine(world,"level.dat")))throw new ArgumentException("Select a Minecraft world.");
        var root=Path.Combine(world,"pkvault","icons");
        if(!Directory.Exists(root))return "";
        for(var dir=new DirectoryInfo(root);dir!=null&&dir.FullName!=world;dir=dir.Parent)
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)return "";
        var path=Path.Combine(root,request.FileKey+".png");
        if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return "";
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        if(stream.Length<24||stream.Length>250000)return "";
        byte[] png=new byte[(int)stream.Length];await stream.ReadExactlyAsync(png);
        if(!png.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16,4))!=96||
            System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20,4))!=96)return "";
        return "data:image/png;base64,"+Convert.ToBase64String(png);
    }

    [HttpPost("world")]
    public async Task<string> World(CobblemonWorldRequest request)
    {
        if (!DesktopEnabled) throw new InvalidOperationException("World folders require PKVault Desktop.");
        return await ReadWorld(request.WorldPath);
    }

    [HttpGet("shared-bank")]
    public async Task<string> SharedBank()
    {
        if(!DesktopEnabled)return "[]";
        return CobblemonWorldReader.Serialize(CobblemonEditSession.ProjectBank(await CobblemonOfflineBank.SharedSlots(settingsService.GetSettings().GetStoragePath())));
    }

    [HttpPost("bank")]
    public async Task<string> Bank(CobblemonBankRequest request)
    {
        if (!DesktopEnabled) throw new InvalidOperationException("World editing requires PKVault Desktop.");
        if(!sessionService.HasEmptyActionList())throw new InvalidOperationException("Save or cancel ordinary PKVault changes before moving native Pokémon.");
        if(request.Direction=="DEPOSIT"&&request.SharedBoxId!=null)
        {
            var box=await boxLoader.GetDto(request.SharedBoxId)??throw new ArgumentException("PKVault box no longer exists.");
            if(box.Type!=BoxType.Box||!request.SharedSlot.HasValue||request.SharedSlot.Value<0||request.SharedSlot.Value>=box.SlotCount||box.BankId==null)
                throw new ArgumentException("Select an empty Pokémon slot in a normal PKVault box.");
            var bank=await bankLoader.GetEntityRequired(box.BankId);
            if(bank.IsExternal)throw new ArgumentException("External banks cannot contain native Pokémon.");
            if((await pkmVariantLoader.GetEntitiesByBox(box.Id,request.SharedSlot.Value)).Count>0)
                throw new InvalidOperationException("This PKVault slot is occupied by a standard Pokémon.");
        }
        var storage=settingsService.GetSettings().GetStoragePath();
        if(request.Direction=="RECOVER")
        {
            await CobblemonOfflineBank.Transfer(request.WorldPath,storage,request.Player,request.Pokemon,request.Direction,request.Box,request.Slot,request.SharedBoxId,request.SharedSlot);
            return await ReadWorld(request.WorldPath,true);
        }
        var snapshot=await CobblemonWorldReader.Read(request.WorldPath);
        await CobblemonOfflineBank.Attach(snapshot,request.WorldPath,storage);
        if(snapshot["offlineBankEnabled"]?.GetValue<bool>()!=true||snapshot["playerId"]?.GetValue<string>()!=request.Player.ToString("D"))throw new InvalidOperationException("Native bank is unavailable. Close Minecraft and check the selected player.");
        JsonObject source;
        if(request.Direction=="DEPOSIT")source=CobblemonEditSession.Source(snapshot,request.Box,request.Slot,request.Pokemon);
        else if(request.Direction=="WITHDRAW")
        {
            CobblemonEditSession.Empty(snapshot,request.Box,request.Slot);
            source=(snapshot["nativeBank"] as JsonArray)?.SingleOrDefault(n=>n?["id"]?.GetValue<string>()==request.Pokemon.ToString("D"))?.AsObject()??throw new InvalidOperationException("Pokémon is not in the native bank.");
        }
        else throw new ArgumentException("Invalid native bank action.");
        await CobblemonEditSession.Stage(sessionService,new(request.WorldPath,request.Player,request.Pokemon,request.Direction,request.Box,request.Slot,request.Box,request.Slot,request.SharedBoxId,request.SharedSlot,source,()=>CobblemonOfflineBank.Transfer(request.WorldPath,storage,request.Player,request.Pokemon,request.Direction,request.Box,request.Slot,request.SharedBoxId,request.SharedSlot)));
        return await ReadWorld(request.WorldPath);
    }

    private async Task<string> ReadWorld(string path,bool forceOffline=false)
    {
        var snapshot=await CobblemonWorldReader.Read(path,forceOffline);
        if(!forceOffline&&snapshot["worldLive"]?.GetValue<bool>()!=true&&snapshot["pcAvailable"]?.GetValue<bool>()==false&&Guid.TryParse(snapshot["playerId"]?.GetValue<string>(),out var owner))
        {
            if(await CobblemonOfflineMove.InitializePc(path,owner)!=null)snapshot=await CobblemonWorldReader.Read(path,true);
        }
        await CobblemonOfflineBank.Attach(snapshot,path,settingsService.GetSettings().GetStoragePath());
        CobblemonEditSession.ProjectWorld(path,snapshot);
        return await AddCanonical(snapshot);
    }

    private static async Task<string> AddCanonical(JsonObject json)
    {
        // Use PKVault's official English species data, not modded Dex numbers
        // alone. Match only the native canonical identifier AND number.
        var species = await CanonicalSpecies.Value;
        var canonical = new JsonArray();
        foreach (var entry in species.Values)
        {
            var enumName = Enum.GetName(typeof(PKHeX.Core.Species), (PKHeX.Core.Species)entry.Id);
            if (entry.Id == 0 || entry.Generation == 0 || string.IsNullOrEmpty(enumName))
                continue;
            canonical.Add(new JsonObject {
                ["id"] = "cobblemon:" + (entry.Id == 669 ? "flabebe" : enumName.ToLowerInvariant()),
                ["name"] = entry.Id.ToString(),
                ["nationalPokedexNumber"] = (int)entry.Id,
                ["generation"] = (int)entry.Generation,
            });
        }
        json["canonicalSpecies"] = canonical;
        if (json["speciesRegistry"] is JsonArray registry && registry.Count == 0)
        {
            // Before the mod has ever exported a registry, retain the canonical
            // dex and any actual species identifiers found in the native PC.
            foreach (var node in canonical)
            {
                var item = node!.AsObject();
                var id = item["id"]!.GetValue<string>();
                registry.Add(new JsonObject { ["id"] = id, ["name"] = id.Split(':')[1],
                    ["nationalPokedexNumber"] = item["nationalPokedexNumber"]!.DeepClone(),
                    ["implemented"] = true, ["labels"] = new JsonArray(), ["forms"] = new JsonArray() });
            }
        }
        if (json["speciesRegistry"] is JsonArray current && json["boxes"] is JsonArray boxes)
        {
            var known = current.Select(n => n!["id"]!.GetValue<string>()).ToHashSet();
            foreach (var slot in boxes.SelectMany(box=>box!["slots"]!.AsArray()).Concat(json["party"] as JsonArray ?? new JsonArray()))
            {
                var id = slot!["speciesId"]!.GetValue<string>();
                if (known.Add(id)) current.Add(new JsonObject { ["id"] = id, ["name"] = id.Split(':').Last(),
                    ["implemented"] = true, ["labels"] = new JsonArray(), ["forms"] = new JsonArray() });
            }
        }
        // The original native snapshot is not converted to PKHeX or mutated.
        return CobblemonWorldReader.Serialize(json);
    }
}

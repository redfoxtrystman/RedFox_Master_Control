using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using PKVault.Core.Cobblemon;

namespace PKVault.Core;

public record CobblemonSnapshotRequest(int Port, string Token);

public record CobblemonTransferRequest(int Port, string Token, Guid Transaction, string Direction, Guid Pokemon, int Box, int Slot);

[Route("api/cobblemon")]
public sealed class CobblemonSnapshotController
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
        var json = JsonNode.Parse(payload.GetRawText())!.AsObject();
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
                ["id"] = "cobblemon:" + enumName.ToLowerInvariant(),
                ["nationalPokedexNumber"] = (int)entry.Id,
                ["generation"] = (int)entry.Generation,
            });
        }
        json["canonicalSpecies"] = canonical;
        // The original native snapshot is not converted to PKHeX or mutated.
        return json.ToJsonString();
    }
}

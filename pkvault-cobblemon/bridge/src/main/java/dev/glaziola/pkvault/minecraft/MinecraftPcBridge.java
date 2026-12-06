package dev.glaziola.pkvault.minecraft;

import com.cobblemon.mod.common.Cobblemon;
import com.cobblemon.mod.common.api.pokemon.PokemonSpecies;
import com.mojang.brigadier.CommandDispatcher;
import net.minecraft.commands.CommandSourceStack;
import com.cobblemon.mod.common.api.storage.pc.PCPosition;
import com.google.gson.JsonArray;
import com.google.gson.JsonObject;
import dev.glaziola.pkvault.bridge.SnapshotEndpoint;
import dev.glaziola.pkvault.bridge.NativeIconExchange;
import net.minecraft.commands.Commands;
import net.minecraft.network.chat.Component;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.level.ServerPlayer;
import java.io.IOException;
import java.util.UUID;

/** First integration pass: local integrated server, PC snapshots only. */
public final class MinecraftPcBridge {
    public static final NativeIconExchange ICONS = new NativeIconExchange();
    private SnapshotEndpoint endpoint;
    private UUID worldSession;
    private int ticks;
    public void stop(MinecraftServer server) { if(endpoint!=null) endpoint.close(); endpoint=null; worldSession=null; ticks=0; ICONS.stop(); }
    public void registerCommands(CommandDispatcher<CommandSourceStack> dispatcher) {
        dispatcher.register(
            Commands.literal("pkvault").then(Commands.literal("link").executes(context -> {
                ServerPlayer player = context.getSource().getPlayerOrException();
                MinecraftServer server = context.getSource().getServer();
                if(server.isDedicatedServer() || !server.isSingleplayerOwner(player.getGameProfile())) {
                    player.sendSystemMessage(Component.literal("This development bridge permits only the local single-player world owner.")); return 0;
                }
                try { if(endpoint==null) { endpoint=new SnapshotEndpoint(); worldSession=UUID.randomUUID(); } }
                catch(IOException error) { player.sendSystemMessage(Component.literal("PKVault local connection could not start.")); return 0; }
                String token=endpoint.link(player.getUUID());
                worldSession=UUID.randomUUID(); ICONS.start(worldSession);
                refresh(server);
                player.sendSystemMessage(Component.literal("PKVault read-only link: http://127.0.0.1:"+endpoint.port()+"/v1/pc"));
                player.sendSystemMessage(Component.literal("Private session token: "+token+" — do not share your chat log."));
                return 1;
            })).then(Commands.literal("unlink").executes(context -> {
                ServerPlayer player=context.getSource().getPlayerOrException();
                if(endpoint!=null && player.getUUID().equals(endpoint.linkedPlayer())) { endpoint.unlink(); ICONS.stop(); player.sendSystemMessage(Component.literal("PKVault unlinked.")); }
                return 1;
            })));
    }
    public void tick(MinecraftServer server) { if(endpoint!=null && ++ticks % 40==0) refresh(server); }
    private JsonArray exportSpeciesRegistry(ServerPlayer player) {
        var dex = Cobblemon.INSTANCE.getPlayerDataManager().getPokedexData(player);
        JsonArray entries = new JsonArray();
        for (var species : PokemonSpecies.getSpecies()) {
            JsonObject entry = new JsonObject();
            entry.addProperty("id", species.getResourceIdentifier().toString());
            entry.addProperty("name", species.getName());
            entry.addProperty("nationalPokedexNumber", species.getNationalPokedexNumber());
            entry.addProperty("implemented", species.getImplemented());
            entry.addProperty("knowledge", dex.getHighestKnowledgeForSpecies(species.getResourceIdentifier()).name());
            JsonArray labels = new JsonArray();
            species.getLabels().stream().sorted().forEach(labels::add);
            entry.add("labels", labels);
            JsonArray forms = new JsonArray();
            var allForms = new java.util.ArrayList<>(species.getForms());
            if (!allForms.contains(species.getStandardForm())) allForms.add(0, species.getStandardForm());
            if(species.getImplemented()) ICONS.request(worldSession,species.getResourceIdentifier().toString(),species.getResourceIdentifier().toString(),java.util.Set.copyOf(species.getStandardForm().getAspects()));
            int formIndex=0;
            for (var form : allForms) {
                if(species.getImplemented()) ICONS.request(worldSession,species.getResourceIdentifier()+":"+formIndex+":",species.getResourceIdentifier().toString(),java.util.Set.copyOf(form.getAspects()));
                formIndex++;
                JsonObject f = new JsonObject();
                f.addProperty("name", form.getName());
                var record=dex.getSpeciesRecord(species.getResourceIdentifier());
                var formRecord=record==null ? null : record.getFormRecord(form.getName());
                f.addProperty("knowledge", formRecord==null ? "UNREGISTERED" : formRecord.getKnowledge().name());
                JsonArray aspects = new JsonArray();
                form.getAspects().stream().sorted().forEach(aspects::add);
                f.add("aspects", aspects);
                JsonArray genders = new JsonArray();
                form.getPossibleGenders().stream().map(Enum::name).sorted().forEach(genders::add);
                f.add("genders", genders);
                forms.add(f);
            }
            entry.add("forms", forms);
            entries.add(entry);
        }
        return entries;
    }
    private void refresh(MinecraftServer server) {
        if(endpoint==null) return;
        UUID playerId=endpoint.linkedPlayer();
        if(playerId==null) return;
        ServerPlayer player=server.getPlayerList().getPlayer(playerId);
        if(player==null) { endpoint.unlink(); ICONS.stop(); return; }
        try {
            var pc=Cobblemon.INSTANCE.getStorage().getPC(player);
            JsonObject snapshot=new JsonObject();
            snapshot.addProperty("schema",1); snapshot.addProperty("mode","read-only");
            snapshot.addProperty("worldSession",worldSession.toString()); snapshot.addProperty("playerId",playerId.toString());
            snapshot.addProperty("capturedAtUnixMs",System.currentTimeMillis());
            JsonArray boxes=new JsonArray();
            for(int b=0;b<pc.getBoxes().size();b++) {
                var box=pc.getBoxes().get(b); JsonObject entry=new JsonObject();
                entry.addProperty("index",b); entry.addProperty("name",box.getName());
                JsonArray slots=new JsonArray();
                for(int s=0;s<30;s++) {
                    var position=new PCPosition(b,s); if(!pc.isValidPosition(position)) continue;
                    var pokemon=pc.get(position); if(pokemon==null) continue;
                    JsonObject slot=new JsonObject(); slot.addProperty("index",s); slot.addProperty("id",pokemon.getUuid().toString());
                    slot.addProperty("speciesId",pokemon.getSpecies().getResourceIdentifier().toString());
                    slot.addProperty("form",pokemon.getForm().getName());
                    slot.addProperty("gender",pokemon.getGender().name());
                    slot.addProperty("shiny",pokemon.getShiny());
                    slot.addProperty("level",pokemon.getLevel());
                    slot.addProperty("iconKey","owned:"+pokemon.getUuid());
                    ICONS.request(worldSession,"owned:"+pokemon.getUuid(),pokemon.getSpecies().getResourceIdentifier().toString(),java.util.Set.copyOf(pokemon.getAspects()));
                    slot.add("native",pokemon.saveToJSON(player.registryAccess(),new JsonObject())); slots.add(slot);
                }
                entry.add("slots",slots); boxes.add(entry);
            }
            snapshot.add("boxes",boxes);
            snapshot.add("speciesRegistry", exportSpeciesRegistry(player));
            JsonArray icons=new JsonArray();
            for(var icon:ICONS.snapshot(worldSession)) {
                if(icon.key().equals(NativeIconExchange.GRASS)) snapshot.addProperty("grassBlockIconUrl",icon.dataUrl());
                else {
                    JsonObject item=new JsonObject();
                    item.addProperty("id",icon.key());
                    item.addProperty("url",icon.dataUrl());
                    item.addProperty("pixels",NativeIconExchange.PIXELS);
                    icons.add(item);
                }
            }
            snapshot.add("icons",icons);
            endpoint.publish(playerId,snapshot.toString());
        } catch(RuntimeException failure) { endpoint.invalidate(playerId); }
    }
}

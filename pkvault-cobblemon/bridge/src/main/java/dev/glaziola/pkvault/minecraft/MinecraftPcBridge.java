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
import java.nio.file.*;
import net.minecraft.world.level.storage.LevelResource;
import dev.glaziola.pkvault.bridge.VaultCustody;
import dev.glaziola.pkvault.bridge.TransferJournal;

/** First integration pass: local integrated server, PC snapshots only. */
public final class MinecraftPcBridge {
    public static final NativeIconExchange ICONS = new NativeIconExchange();
    private SnapshotEndpoint endpoint;
    private UUID worldSession;
    private int ticks;
    private Path worldSnapshot;
    private boolean manuallyUnlinked;
    private static final org.slf4j.Logger LOG=org.slf4j.LoggerFactory.getLogger("PKVaultBridge");
    private VaultCustody custody;
    private UUID worldId;
    private String transferProblem = "Read-only mode";
    public void stop(MinecraftServer server) { if(endpoint!=null) endpoint.close(); endpoint=null; worldSession=null; ticks=0; ICONS.stop(); closeCustody(); worldSnapshot=null; manuallyUnlinked=false; }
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
                manuallyUnlinked=false;
                worldSnapshot=server.getWorldPath(LevelResource.ROOT).resolve("pkvault/snapshot.json");
                closeCustody(); openCustody(server,player);
                refresh(server);
                player.sendSystemMessage(Component.literal("PKVault local link: http://127.0.0.1:"+endpoint.port()+"/v1/pc"));
                player.sendSystemMessage(Component.literal("Private session token: "+token+" — do not share your chat log."));
                return 1;
            })).then(Commands.literal("unlink").executes(context -> {
                ServerPlayer player=context.getSource().getPlayerOrException();
                if(endpoint!=null && player.getUUID().equals(endpoint.linkedPlayer())) { endpoint.unlink(); ICONS.stop(); closeCustody(); manuallyUnlinked=true; player.sendSystemMessage(Component.literal("PKVault unlinked.")); }
                return 1;
            })));
    }
    public void tick(MinecraftServer server) {
        if(server.isDedicatedServer())return;
        if(!manuallyUnlinked && (endpoint==null || endpoint.linkedPlayer()==null)) {
            var owner=server.getPlayerList().getPlayers().stream().filter(p->server.isSingleplayerOwner(p.getGameProfile())).findFirst().orElse(null);
            if(owner!=null)try {
                if(endpoint==null)endpoint=new SnapshotEndpoint();
                endpoint.link(owner.getUUID());
                worldSession=UUID.randomUUID(); ICONS.start(worldSession);
                worldSnapshot=server.getWorldPath(LevelResource.ROOT).resolve("pkvault/snapshot.json");
                closeCustody(); openCustody(server,owner);
                refresh(server);
            } catch(IOException|RuntimeException e){LOG.warn("Unable to initialize PKVault world snapshot",e);}
        }
        if(endpoint==null)return;
        var job=endpoint.transfers().poll();
        if(job!=null) {
            String result="UNAVAILABLE";
            try {
                var player=server.getPlayerList().getPlayer(job.player());
                if(player!=null && custody!=null && player.getUUID().equals(endpoint.linkedPlayer())) {
                    var req=job.request();
                    var backend=new NativePcReceiptBackend(player,worldId);
                    if(req.direction()==TransferJournal.Direction.DEPOSIT) {
                        var pc=Cobblemon.INSTANCE.getStorage().getPC(player);
                        var pos=new PCPosition(req.box(),req.slot());
                        var pokemon=pc.isValidPosition(pos)?pc.get(pos):null;
                        if(pokemon==null||!pokemon.getUuid().equals(req.pokemon()))result="REJECTED";
                        else result=custody.deposit(req.transaction(),worldId,player.getUUID(),req.pokemon(),req.box(),req.slot(),pokemon.saveToJSON(player.registryAccess(),new JsonObject()).toString(),backend).phase().name();
                    } else result=custody.withdraw(req.transaction(),worldId,player.getUUID(),req.pokemon(),req.box(),req.slot(),backend).phase().name();
                }
            } catch(IllegalArgumentException|IllegalStateException e) {result="REJECTED";}
              catch(IOException|RuntimeException e) {result="UNKNOWN";}
            endpoint.transfers().finish(job,result);
            refresh(server);
        }
        ++ticks;
        if(ticks%10==0&&worldSnapshot!=null&&worldSession!=null){
            var player=server.getPlayerList().getPlayer(endpoint.linkedPlayer());
            if(player!=null)try{
                if(WorldPcMove.tick(worldSnapshot.getParent(),worldSession,player))refresh(server);
            }catch(IOException|RuntimeException e){LOG.warn("Could not process local PC move",e);}
        }
        if(ticks%40==0)refresh(server);
    }
    private void closeCustody() {
        if(custody!=null)try{custody.close();}catch(IOException ignored){}
        custody=null;worldId=null;transferProblem="Read-only mode";
    }
    private void openCustody(MinecraftServer server,ServerPlayer player) {
        // Experimental mode only. Stock NBT, same world, no custom storage.
        if(!Boolean.getBoolean("pkvault.experimentalTransfers"))return;
        try {
            Path folder=server.getWorldPath(LevelResource.ROOT).resolve("pkvault-custody");
            Files.createDirectories(folder);
            AtomicNativePcSave.requireDirectoryDurability(folder);
            Path id=folder.resolve("world-id");
            if(!Files.exists(id)) {
                Path tmp=Files.createTempFile(folder,"world-",".tmp");
                try {
                    Files.writeString(tmp,UUID.randomUUID().toString());
                    try(var c=java.nio.channels.FileChannel.open(tmp,StandardOpenOption.WRITE)){c.force(true);}
                    Files.move(tmp,id,StandardCopyOption.ATOMIC_MOVE);
                    AtomicNativePcSave.requireDirectoryDurability(folder);
                } finally{Files.deleteIfExists(tmp);}
            }
            worldId=UUID.fromString(Files.readString(id).trim());
            var backend=new NativePcReceiptBackend(player,worldId);
            custody=new VaultCustody(folder.resolve(player.getUUID().toString()));
            custody.recover(worldId,player.getUUID(),backend);
            endpoint.transfers().enable(player.getUUID());
            transferProblem="";
        } catch(IOException|RuntimeException e) {
            closeCustody();
            transferProblem="Experimental transfers unavailable for this storage backend or filesystem.";
        }
    }
    private JsonArray exportSpeciesRegistry(ServerPlayer player) {
        var dex = Cobblemon.INSTANCE.getPlayerDataManager().getPokedexData(player);
        JsonArray entries = new JsonArray();
        for (var species : PokemonSpecies.getSpecies()) {
            JsonObject entry = new JsonObject();
            entry.addProperty("id", species.getResourceIdentifier().toString());
            entry.addProperty("name", species.getName());
            entry.addProperty("nationalPokedexNumber", species.getNationalPokedexNumber());
            entry.addProperty("implemented", species.getImplemented());
            JsonArray speciesTypes=new JsonArray();speciesTypes.add(species.getPrimaryType().getName());if(species.getSecondaryType()!=null)speciesTypes.add(species.getSecondaryType().getName());entry.add("types",speciesTypes);
            entry.addProperty("knowledge", dex.getHighestKnowledgeForSpecies(species.getResourceIdentifier()).name());
            JsonArray labels = new JsonArray();
            species.getLabels().stream().sorted().forEach(labels::add);
            entry.add("labels", labels);
            JsonArray forms = new JsonArray();
            var allForms = new java.util.ArrayList<>(species.getForms());
            if (!allForms.contains(species.getStandardForm())) allForms.add(0, species.getStandardForm());
            if(species.getImplemented()) {
                var id=species.getResourceIdentifier().toString();
                ICONS.request(worldSession,id,id,java.util.Set.copyOf(species.getStandardForm().getAspects()));
            }
            int formIndex=0;
            for (var form : allForms) {
                if(species.getImplemented()){
                    String id=species.getResourceIdentifier().toString(),key=id+":"+formIndex+":";
                    var aspects=new java.util.HashSet<String>(form.getAspects());
                    ICONS.request(worldSession,key,id,aspects);
                    var shiny=new java.util.HashSet<>(aspects);shiny.add("shiny");
                    ICONS.request(worldSession,key+":shiny",id,shiny);
                    for(var gender:form.getPossibleGenders()){
                        var variant=new java.util.HashSet<>(aspects);variant.add(gender.name().toLowerCase(java.util.Locale.ROOT));
                        ICONS.request(worldSession,key+gender.name(),id,variant);
                        variant.add("shiny");ICONS.request(worldSession,key+gender.name()+":shiny",id,variant);
                    }
                }
                formIndex++;
                JsonObject f = new JsonObject();
                f.addProperty("name", form.getName());
                JsonArray types=new JsonArray();types.add(form.getPrimaryType().getName());if(form.getSecondaryType()!=null)types.add(form.getSecondaryType().getName());f.add("types",types);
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
    private JsonObject exportSlot(ServerPlayer player,com.cobblemon.mod.common.pokemon.Pokemon pokemon,int s) {
        JsonObject slot=new JsonObject(); slot.addProperty("index",s); slot.addProperty("id",pokemon.getUuid().toString());
                    slot.addProperty("speciesId",pokemon.getSpecies().getResourceIdentifier().toString());
                    slot.addProperty("form",pokemon.getForm().getName());
                    slot.addProperty("gender",pokemon.getGender().name());
                    slot.addProperty("shiny",pokemon.getShiny());
                    slot.addProperty("level",pokemon.getLevel());
                    JsonArray nativeAspects=new JsonArray();pokemon.getAspects().stream().sorted().forEach(nativeAspects::add);slot.add("aspects",nativeAspects);
                    slot.addProperty("iconKey","owned:"+pokemon.getUuid());
                    ICONS.request(worldSession,"owned:"+pokemon.getUuid(),pokemon.getSpecies().getResourceIdentifier().toString(),java.util.Set.copyOf(pokemon.getAspects()));
                    slot.add("native",pokemon.saveToJSON(player.registryAccess(),new JsonObject()));
        return slot;
    }
    private void refresh(MinecraftServer server) {
        if(endpoint==null) return;
        UUID playerId=endpoint.linkedPlayer();
        if(playerId==null) return;
        ServerPlayer player=server.getPlayerList().getPlayer(playerId);
        if(player==null) { endpoint.unlink(); ICONS.stop(); closeCustody(); return; }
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
                    slots.add(exportSlot(player,pokemon,s));
                }
                entry.add("slots",slots); boxes.add(entry);
            }
            snapshot.add("boxes",boxes);
            JsonArray partySlots=new JsonArray();var party=Cobblemon.INSTANCE.getStorage().getParty(player);
            for(int i=0;i<6;i++){var mon=party.get(i);if(mon!=null)partySlots.add(exportSlot(player,mon,i));}
            snapshot.add("party",partySlots);snapshot.addProperty("pcAvailable",true);snapshot.addProperty("partyAvailable",true);
            snapshot.addProperty("transfersEnabled",custody!=null);
            snapshot.addProperty("transferProblem",transferProblem);
            JsonArray vault=new JsonArray();
            if(custody!=null) {
                try {
                    for(var e:custody.available(worldId,playerId)) {
                        JsonObject item=new JsonObject();
                        item.addProperty("id",e.pokemon().toString());
                        item.addProperty("sourceBox",e.box());
                        item.addProperty("sourceSlot",e.slot());
                        item.add("native",com.google.gson.JsonParser.parseString(e.nativePayload()));
                        vault.add(item);
                    }
                } catch(IOException e) {snapshot.addProperty("transfersEnabled",false);}
            }
            snapshot.add("vault",vault);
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
            JsonObject iconFiles=new JsonObject();
            for(var icon:ICONS.fileSnapshot(worldSession))iconFiles.addProperty(icon.key(),icon.file());
            snapshot.add("iconFiles",iconFiles);
            String data=snapshot.toString();
            if(worldSnapshot!=null) {
                Files.createDirectories(worldSnapshot.getParent());
                Path tmp=Files.createTempFile(worldSnapshot.getParent(),"snapshot-",".tmp");
                try {
                    Files.writeString(tmp,data);
                    Files.move(tmp,worldSnapshot,StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
                } finally {Files.deleteIfExists(tmp);}
            }
            endpoint.publish(playerId,data);
        } catch(IOException|RuntimeException failure) { endpoint.invalidate(playerId); LOG.warn("Could not export PKVault world snapshot",failure); }
    }
}

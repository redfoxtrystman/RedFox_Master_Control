package dev.glaziola.pkvault.client;

import com.cobblemon.mod.common.client.gui.PokemonGuiUtilsKt;
import com.cobblemon.mod.common.client.gui.ProfileTransformType;
import com.cobblemon.mod.common.client.render.models.blockbench.FloatingState;
import com.cobblemon.mod.common.entity.PoseType;
import com.mojang.blaze3d.pipeline.TextureTarget;
import com.mojang.blaze3d.platform.Lighting;
import com.mojang.blaze3d.platform.NativeImage;
import com.mojang.blaze3d.systems.RenderSystem;
import com.mojang.blaze3d.vertex.PoseStack;
import com.mojang.blaze3d.vertex.VertexSorting;
import dev.glaziola.pkvault.bridge.NativeIconExchange;
import dev.glaziola.pkvault.bridge.NativeIconCache;
import com.cobblemon.mod.common.api.pokemon.PokemonSpecies;
import net.minecraft.world.level.storage.LevelResource;
import java.nio.file.Path;
import java.util.*;
import dev.glaziola.pkvault.minecraft.MinecraftPcBridge;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.resources.ResourceLocation;
import net.minecraft.world.item.ItemStack;
import net.minecraft.world.item.Items;
import org.joml.Matrix4f;
import org.joml.Quaternionf;
import java.io.IOException;
import org.slf4j.LoggerFactory;

/** Experimental native client capture, never a replacement sprite or headless renderer. */
public final class NativeIconRenderer {
    private static long nextFrame,nextScan;
    private static boolean failed,enteredWorld;
    private static final NativeIconExchange STARTUP=new NativeIconExchange();
    private static final UUID STARTUP_SESSION=UUID.randomUUID();
    private static Path previousWorld;
    private static Object previousResources;
    private static String fingerprint;
    private static UUID previousSession;
    private static int previousSpeciesCount=-1;
    private NativeIconRenderer(){}
    private static void prepare(Minecraft mc,long now)throws IOException{
        Path world=mc.getSingleplayerServer()==null?null:mc.getSingleplayerServer().getWorldPath(LevelResource.ROOT);
        var resources=mc.getResourceManager();
        UUID currentSession=MinecraftPcBridge.ICONS.activeSession();
        int speciesCount=PokemonSpecies.getSpecies().size();
        boolean changed=!Objects.equals(world,previousWorld)||resources!=previousResources||!Objects.equals(currentSession,previousSession)||speciesCount!=previousSpeciesCount;
        previousSession=currentSession;previousSpeciesCount=speciesCount;
        if(!changed&&now<nextScan)return;
        nextScan=now+30_000_000_000L;
        previousWorld=world;previousResources=resources;
        if(world!=null)enteredWorld=true;
        var packs=resources.listPacks().map(p->p.packId()).toList();
        var data=world==null?List.<String>of():new ArrayList<String>(mc.getSingleplayerServer().getPackRepository().getSelectedIds());
        var root=mc.gameDirectory.toPath().resolve("pkvault/icon-cache");
        fingerprint=NativeIconCache.fingerprint(mc.gameDirectory.toPath(),world,packs,data);
        if(world==null){
            if(!STARTUP.active())STARTUP.start(STARTUP_SESSION);
            STARTUP.configure(root,null,fingerprint);
            // Cobblemon may not have synchronized its registry at the title
            // screen. Never use a previous world's registry as base data.
            if(!enteredWorld)for(var species:PokemonSpecies.getSpecies()){
                if(!species.getImplemented())continue;
                queueSpecies(STARTUP,STARTUP_SESSION,species);
            }
            if(!enteredWorld)queueResolvers(resources,STARTUP,STARTUP_SESSION);
        }else{
            MinecraftPcBridge.ICONS.configure(root,world.resolve("pkvault/icons"),fingerprint);
            if(currentSession!=null)queueResolvers(resources,MinecraftPcBridge.ICONS,currentSession);
        }
    }
    // Read the same active resolver resources Cobblemon consumes, including
    // addon skins and arbitrary aspect sets not represented by gender/forms.
    // Unregistered species cannot be passed to drawProfilePokemon safely.
    private static void queueResolvers(net.minecraft.server.packs.resources.ResourceManager resources,NativeIconExchange exchange,UUID session){
        var known=new HashSet<String>();
        for(var species:PokemonSpecies.getSpecies())if(species.getImplemented())known.add(species.getResourceIdentifier().toString());
        if(known.isEmpty())return;
        for(String directory:List.of("bedrock/species","bedrock/pokemon/resolvers")){
            for(var resource:resources.listResources(directory,id->id.getPath().endsWith(".json")).values()){
                try(var input=resource.open()){
                    var bytes=input.readNBytes(2_000_001);if(bytes.length>2_000_000)continue;
                    var root=com.google.gson.JsonParser.parseString(new String(bytes,java.nio.charset.StandardCharsets.UTF_8));
                    if(!root.isJsonObject())continue;
                    var obj=root.getAsJsonObject();
                    if(!obj.has("name")||!obj.get("name").isJsonPrimitive()||!obj.has("variations")||!obj.get("variations").isJsonArray())continue;
                    String id=obj.get("name").getAsString();if(!known.contains(id))continue;
                    for(var item:obj.getAsJsonArray("variations")){
                        if(!item.isJsonObject())continue;var v=item.getAsJsonObject();
                        if(!v.has("aspects")||!v.get("aspects").isJsonArray())continue;
                        var aspects=new TreeSet<String>();for(var aspect:v.getAsJsonArray("aspects"))
                            if(aspect.isJsonPrimitive()&&aspect.getAsJsonPrimitive().isString())aspects.add(aspect.getAsString());
                        String key=id+":aspects:"+NativeIconCache.hash(String.join("\n",aspects));
                        exchange.request(session,key,id,aspects);
                    }
                }catch(IOException|RuntimeException ignored){/* non-Pokemon resolver or incompatible pack */}
            }
        }
    }
    public static void queueSpecies(NativeIconExchange exchange,UUID session,com.cobblemon.mod.common.pokemon.Species species){
        String id=species.getResourceIdentifier().toString();
        var forms=new ArrayList<>(species.getForms());
        if(!forms.contains(species.getStandardForm()))forms.add(0,species.getStandardForm());
        exchange.request(session,id,id,Set.copyOf(species.getStandardForm().getAspects()));
        for(int i=0;i<forms.size();i++){
            var form=forms.get(i);var aspects=new HashSet<String>(form.getAspects());
            String key=id+":"+i+":";
            exchange.request(session,key,id,aspects);
            var shiny=new HashSet<>(aspects);shiny.add("shiny");
            exchange.request(session,key+":shiny",id,shiny);
            for(var gender:form.getPossibleGenders()){
                var variant=new HashSet<>(aspects);variant.add(gender.name().toLowerCase(Locale.ROOT));
                exchange.request(session,key+gender.name(),id,variant);
                variant.add("shiny");exchange.request(session,key+gender.name()+":shiny",id,variant);
            }
        }
    }
    public static void frame(){
        if(!Boolean.parseBoolean(System.getProperty("pkvault.nativeIcons","true"))||failed||!RenderSystem.isOnRenderThread())return;
        Minecraft mc=Minecraft.getInstance();
        if(mc.level!=null&&!mc.hasSingleplayerServer())return;
        long now=System.nanoTime();
        if(now<nextFrame)return;
        nextFrame=now+40_000_000L;
        try{prepare(mc,now);}catch(IOException|RuntimeException e){
            nextScan=now+30_000_000_000L;
            LoggerFactory.getLogger("PKVault").warn("Unable to prepare native icon cache",e);return;
        }
        var exchange=mc.getSingleplayerServer()==null?STARTUP:MinecraftPcBridge.ICONS;
        var job=exchange.poll();
        if(job==null)return;
        try{exchange.complete(job,render(mc,job));}
        catch(Exception e){
            // A single unsupported model must not stop every other icon.
            LoggerFactory.getLogger("PKVault").warn("Native icon failed for {}",job.key(),e);
        }catch(LinkageError e){failed=true;LoggerFactory.getLogger("PKVault").warn("Native icon renderer unavailable",e);}
    }
    private static byte[] render(Minecraft mc,NativeIconExchange.Job job) throws IOException {
        int n=NativeIconExchange.PIXELS;
        var originalProjection=new Matrix4f(RenderSystem.getProjectionMatrix());
        var originalSorting=RenderSystem.getVertexSorting();
        var modelView=RenderSystem.getModelViewStack();
        var buffers=mc.renderBuffers().bufferSource();
        buffers.endBatch();
        modelView.pushMatrix();
        TextureTarget target=null;
        try {
            target=new TextureTarget(n,n,true,Minecraft.ON_OSX);
            target.setClearColor(0f,0f,0f,0f);
            target.clear(Minecraft.ON_OSX);
            target.bindWrite(true);
            RenderSystem.setProjectionMatrix(new Matrix4f().setOrtho(0,n,n,0,1000,3000),VertexSorting.ORTHOGRAPHIC_Z);
            modelView.identity().translate(0,0,-2000);
            RenderSystem.applyModelViewMatrix();
            RenderSystem.enableDepthTest();
            RenderSystem.depthMask(true);
            if(NativeIconExchange.GRASS.equals(job.key())) {
                var gui=new GuiGraphics(mc,buffers);
                gui.pose().scale(5f,5f,1f);
                gui.renderItem(new ItemStack(Items.GRASS_BLOCK),1,1);
                gui.flush();
            } else {
                var state=new FloatingState();
                state.setCurrentAspects(job.aspects());
                var pose=new PoseStack();
                // Match the native PC StorageSlot profile transform: its
                // 25px slot is centered horizontally, anchored at y+1,
                // with a 2.5x matrix scale and 4.5x model scale.
                pose.translate(n/2f,n/25f,0f);
                var rotation=new Quaternionf().rotateX((float)Math.toRadians(13)).rotateY((float)Math.toRadians(35));
                PokemonGuiUtilsKt.drawProfilePokemon(ResourceLocation.parse(job.species()),pose,rotation,
                    PoseType.PROFILE,state,0f,4.5f*2.5f*n/25f,ProfileTransformType.PROFILE,false,false,
                    1f,1f,1f,1f,0f,0f,13);
            }
            buffers.endBatch();
            target.bindRead();
            try(var image=new NativeImage(n,n,true)) {
                image.downloadTexture(0,false);
                image.flipY();
                boolean visible=false;
                for(int y=0;y<n&&!visible;y++)for(int x=0;x<n;x++)
                    if((image.getPixelRGBA(x,y)>>>24)!=0){visible=true;break;}
                if(!visible)throw new IOException("Native framebuffer returned a fully transparent image");
                return image.asByteArray();
            } finally { target.unbindRead(); }
        } finally {
            try { buffers.endBatch(); } finally {
                if(target!=null) target.destroyBuffers();
                mc.getMainRenderTarget().bindWrite(true);
                modelView.popMatrix();
                RenderSystem.setProjectionMatrix(originalProjection,originalSorting);
                RenderSystem.applyModelViewMatrix();
                Lighting.setupFor3DItems();
                RenderSystem.disableDepthTest();
            }
        }
    }
}

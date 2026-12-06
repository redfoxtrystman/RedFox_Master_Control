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
    private static long nextFrame;
    private static boolean failed;
    private NativeIconRenderer() {}
    public static void frame() {
        // Native icons are a core desktop requirement. Allow the user to
        // explicitly disable capture for incompatible renderer/shader mods.
        if(!Boolean.parseBoolean(System.getProperty("pkvault.nativeIcons","true")) || failed || !RenderSystem.isOnRenderThread()) return;
        Minecraft mc=Minecraft.getInstance();
        if(mc.level==null || !mc.hasSingleplayerServer()) return;
        long now=System.nanoTime();
        if(now<nextFrame) return;
        nextFrame=now+150_000_000L;
        var job=MinecraftPcBridge.ICONS.poll();
        if(job==null) return;
        try {
            var png=render(mc,job);
            MinecraftPcBridge.ICONS.complete(job,png);
        } catch(Exception | LinkageError e) {
            // Stop this experimental renderer after a failure rather than
            // repeatedly modifying the render state on every frame.
            failed=true;
            LoggerFactory.getLogger("PKVault").warn("Native icon capture disabled after failure: {}",job.key(),e);
        }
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

package dev.glaziola.pkvault.fabric;
import dev.glaziola.pkvault.client.NativeIconRenderer;
import net.fabricmc.api.ClientModInitializer;
import net.fabricmc.fabric.api.client.rendering.v1.HudRenderCallback;
import net.fabricmc.fabric.api.client.screen.v1.ScreenEvents;
public final class NativeIconEntrypoint implements ClientModInitializer {
    @Override public void onInitializeClient() { HudRenderCallback.EVENT.register((gui,tick)->NativeIconRenderer.frame()); ScreenEvents.AFTER_INIT.register((client,screen,w,h)->ScreenEvents.afterRender(screen).register((s,g,x,y,t)->NativeIconRenderer.frame())); }
}

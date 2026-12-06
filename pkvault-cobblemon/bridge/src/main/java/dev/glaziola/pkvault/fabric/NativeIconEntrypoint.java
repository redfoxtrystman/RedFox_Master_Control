package dev.glaziola.pkvault.fabric;
import dev.glaziola.pkvault.client.NativeIconRenderer;
import net.fabricmc.api.ClientModInitializer;
import net.fabricmc.fabric.api.client.rendering.v1.HudRenderCallback;
public final class NativeIconEntrypoint implements ClientModInitializer {
    @Override public void onInitializeClient() { HudRenderCallback.EVENT.register((gui,tick)->NativeIconRenderer.frame()); }
}

package dev.glaziola.pkvault.fabric;

import dev.glaziola.pkvault.minecraft.MinecraftPcBridge;
import net.fabricmc.api.ModInitializer;
import net.fabricmc.fabric.api.command.v2.CommandRegistrationCallback;
import net.fabricmc.fabric.api.event.lifecycle.v1.ServerLifecycleEvents;
import net.fabricmc.fabric.api.event.lifecycle.v1.ServerTickEvents;

public final class PKVaultBridge implements ModInitializer {
    private final MinecraftPcBridge bridge = new MinecraftPcBridge();
    @Override public void onInitialize() {
        ServerLifecycleEvents.SERVER_STOPPING.register(bridge::stop);
        CommandRegistrationCallback.EVENT.register((dispatcher, registryAccess, environment) -> bridge.registerCommands(dispatcher));
        ServerTickEvents.END_SERVER_TICK.register(bridge::tick);
    }
}

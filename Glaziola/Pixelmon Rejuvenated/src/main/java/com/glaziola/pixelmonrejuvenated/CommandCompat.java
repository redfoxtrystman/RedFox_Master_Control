package com.glaziola.pixelmonrejuvenated;
import net.minecraft.commands.CommandResultCallback;
import net.minecraft.commands.CommandSourceStack;
import net.minecraft.commands.Commands;
/** Minecraft 1.21.1 executes commands with a void method and a result callback. */
final class CommandCompat implements CommandResultCallback {
    private int result;
    private CommandCompat() {}
    @Override public void onResult(boolean success, int value) { result = success ? value : 0; }
    static int run(Commands commands, CommandSourceStack source, String command) {
        CommandCompat callback = new CommandCompat();
        commands.performPrefixedCommand(source.withCallback(callback), command);
        return callback.result;
    }
}

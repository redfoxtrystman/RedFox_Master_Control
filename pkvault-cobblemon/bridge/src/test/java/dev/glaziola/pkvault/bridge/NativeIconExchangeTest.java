package dev.glaziola.pkvault.bridge;
import java.nio.ByteBuffer;
import java.util.*;
public final class NativeIconExchangeTest {
    private static int tests;
    private static void check(boolean v) { if(!v) throw new AssertionError("icon exchange assertion "+tests); tests++; }
    public static void main(String[] args) {
        var e=new NativeIconExchange();
        UUID a=UUID.randomUUID(), b=UUID.randomUUID();
        check(e.poll()==null);
        e.start(a);
        var grass=e.poll(); check(grass.key().equals(NativeIconExchange.GRASS));
        e.request(a,"mod:foo","mod:foo",Set.of("custom"));
        e.request(a,"mod:foo","mod:foo",Set.of("custom"));
        e.request(b,"mod:bar","mod:bar",Set.of());
        var job=e.poll(); check(job.key().equals("mod:foo") && job.aspects().contains("custom"));
        check(e.poll()==null);
        check(!e.complete(job,new byte[23]));
        // Header-only fixture for the exchange validation, not a real render.
        byte[] png=ByteBuffer.allocate(24).put(new byte[]{(byte)137,80,78,71,13,10,26,10})
            .putInt(13).putInt(0x49484452).putInt(96).putInt(96).array();
        check(e.complete(job,png)); check(!e.complete(job,png));
        check(e.snapshot(a).size()==1); check(e.snapshot(b).isEmpty());
        e.start(b); check(!e.complete(grass,png)); check(e.snapshot(a).isEmpty());
        check(e.poll().key().equals(NativeIconExchange.GRASS));
        e.request(b,"mod:foo","mod:foo",Set.of());
        e.request(b,"owned:eevee","cobblemon:eevee",Set.of());
        check(e.poll().key().equals("owned:eevee"));
        check(e.poll().key().equals("mod:foo"));
        e.stop(); check(e.poll()==null); check(e.snapshot(b).isEmpty());
        System.out.println("NativeIconExchange: "+tests+" assertions passed");
    }
}

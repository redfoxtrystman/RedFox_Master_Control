package dev.glaziola.pkvault.bridge;
import java.nio.ByteBuffer;
import java.util.*;
public final class NativeIconExchangeTest {
    private static int tests;
    private static void check(boolean v) { if(!v) throw new AssertionError("icon exchange assertion "+tests); tests++; }
    public static void main(String[] args) throws Exception {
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
        var temp=java.nio.file.Files.createTempDirectory("native-icons");
        try{
            var global=temp.resolve("global");var local=temp.resolve("world");
            var pack=temp.resolve("mods");java.nio.file.Files.createDirectories(pack);
            var jar=pack.resolve("test.jar");java.nio.file.Files.writeString(jar,"a");
            var scope=NativeIconCache.fingerprint(temp,null,List.of("pack"),List.of());
            var next=NativeIconCache.fingerprint(temp,null,List.of("other-pack"),List.of());
            check(!scope.equals(next));
            e.start(a);e.configure(global,local,scope);var g=e.poll();check(e.complete(g,png));
            e.request(a,"mod:foo","mod:foo",Set.of("shiny"));var first=e.poll();check(e.complete(first,png));
            var file=e.fileSnapshot(a).stream().filter(x->x.key().equals("mod:foo")).findFirst().orElseThrow().file();
            check(java.nio.file.Files.exists(local.resolve(file+".png")));
            e.stop();e.start(b);e.configure(global,temp.resolve("second-world"),scope);
            e.request(b,"owned:foo","mod:foo",Set.of("shiny"));
            check(e.poll()==null);
            check(e.fileSnapshot(b).stream().anyMatch(x->x.key().equals("owned:foo")&&x.file().equals(file)));
            e.configure(global,local,next);check(e.poll()!=null);
            java.nio.file.Files.writeString(jar,"changed");
            check(!scope.equals(NativeIconCache.fingerprint(temp,null,List.of("pack"),List.of())));
        }finally{
            try(var paths=java.nio.file.Files.walk(temp)){for(var p:paths.sorted(Comparator.reverseOrder()).toList())java.nio.file.Files.deleteIfExists(p);}
        }
        System.out.println("NativeIconExchange: "+tests+" assertions passed");
    }
}

package dev.glaziola.pkvault.bridge;

import java.util.*;

/** Integrated-server/client handoff: no Minecraft or OpenGL classes on the server thread. */
public final class NativeIconExchange {
    public static final int PIXELS = 96;
    public static final int MAX_ENCODED_CHARS = 12_000_000;
    public static final String GRASS = "minecraft:grass_block";
    public record Job(UUID session, String key, String species, Set<String> aspects) {
        public Job { Objects.requireNonNull(session); Objects.requireNonNull(key);
            Objects.requireNonNull(species); aspects=Set.copyOf(aspects); }
    }
    public record Icon(String key, String dataUrl) {}
    private UUID session;
    private final LinkedHashMap<String,Job> pending = new LinkedHashMap<>();
    private final LinkedHashMap<String,String> images = new LinkedHashMap<>();
    private final Set<String> attempted = new HashSet<>();
    private int encodedChars;
    public synchronized void start(UUID session) {
        this.session=Objects.requireNonNull(session); pending.clear(); images.clear();
        attempted.clear(); encodedChars=0;
        request(session,GRASS,GRASS,Set.of());
    }
    public synchronized void stop() {
        session=null; pending.clear(); images.clear(); attempted.clear(); encodedChars=0;
    }
    public synchronized void request(UUID session,String key,String species,Set<String> aspects) {
        if (!Objects.equals(this.session,session) || session==null || attempted.size()+pending.size()>=8192 ||
            attempted.contains(key) || images.containsKey(key)) return;
        pending.putIfAbsent(key,new Job(session,key,species,aspects));
    }
    public synchronized Job poll() {
        if (session==null || pending.isEmpty() || encodedChars>=MAX_ENCODED_CHARS) return null;
        // Render the grass tab and the user's Pokémon first, even if the dex
        // queued hundreds of entries before a later capture of a new Pokémon.
        var job=pending.get(GRASS);
        if(job==null)job=pending.values().stream().filter(j->j.key().startsWith("owned:")).findFirst().orElse(null);
        if(job==null) {
            // Reserve two MB for later party/PC icons.
            if(encodedChars>=MAX_ENCODED_CHARS-2_000_000)return null;
            job=pending.values().iterator().next();
        }
        pending.remove(job.key());
        attempted.add(job.key()); return job;
    }
    public synchronized boolean complete(Job job, byte[] png) {
        if (!Objects.equals(session,job.session()) || !attempted.contains(job.key()) ||
            images.containsKey(job.key()) || png==null || png.length<24 || png.length>250_000) return false;
        // Signature and IHDR dimensions. The renderer is the only producer.
        byte[] signature={(byte)137,80,78,71,13,10,26,10};
        for(int i=0;i<signature.length;i++) if(png[i]!=signature[i]) return false;
        var b=java.nio.ByteBuffer.wrap(png);
        if(b.getInt(8)!=13 || b.getInt(12)!=0x49484452 || b.getInt(16)!=PIXELS || b.getInt(20)!=PIXELS) return false;
        String url="data:image/png;base64,"+Base64.getEncoder().encodeToString(png);
        if(encodedChars+url.length()>MAX_ENCODED_CHARS) return false;
        images.put(job.key(),url); encodedChars+=url.length(); return true;
    }
    public synchronized List<Icon> snapshot(UUID session) {
        if(!Objects.equals(this.session,session)||session==null) return List.of();
        return images.entrySet().stream().map(e->new Icon(e.getKey(),e.getValue())).toList();
    }
}

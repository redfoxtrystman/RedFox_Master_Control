package dev.glaziola.pkvault.bridge;

import java.util.*;
import java.nio.file.Path;
import java.io.IOException;

/** Render requests and aliases shared with the server. PNGs live on disk;
 * snapshots contain compact file references plus a small owned-icon preview. */
public final class NativeIconExchange {
    public static final int PIXELS=96;
    public static final int MAX_ENCODED_CHARS=12_000_000;
    public static final String GRASS="minecraft:grass_block";
    public record Job(UUID session,String key,String species,Set<String> aspects){
        public Job{Objects.requireNonNull(session);Objects.requireNonNull(key);Objects.requireNonNull(species);aspects=Set.copyOf(aspects);}
    }
    public record Icon(String key,String dataUrl){}
    public record IconFile(String key,String file){}
    private UUID session;
    private final LinkedHashMap<String,Job> requests=new LinkedHashMap<>(),pending=new LinkedHashMap<>();
    private final LinkedHashMap<String,String> images=new LinkedHashMap<>(),files=new LinkedHashMap<>();
    private final Set<String> attempted=new HashSet<>();
    private int encodedChars;
    private Path global,local;
    private String scope;
    public synchronized void start(UUID session){
        this.session=Objects.requireNonNull(session);clear();
        request(session,GRASS,GRASS,Set.of());
    }
    private void clear(){requests.clear();pending.clear();images.clear();files.clear();attempted.clear();encodedChars=0;}
    public synchronized void stop(){session=null;clear();global=null;local=null;scope=null;}
    public synchronized boolean active(){return session!=null;}
    public synchronized UUID activeSession(){return session;}
    public synchronized void configure(Path global,Path local,String scope){
        if(Objects.equals(this.global,global)&&Objects.equals(this.local,local)&&Objects.equals(this.scope,scope))return;
        this.global=global;this.local=local;this.scope=scope;
        images.clear();files.clear();attempted.clear();encodedChars=0;pending.clear();pending.putAll(requests);
    }
    public synchronized void request(UUID session,String key,String species,Set<String> aspects){
        if(!Objects.equals(this.session,session)||session==null)return;
        var job=new Job(session,key,species,aspects);var prior=requests.get(key);
        if(job.equals(prior))return;
        if(prior==null&&requests.size()>=100000)return;
        requests.put(key,job);pending.put(key,job);
        attempted.remove(key);files.remove(key);var old=images.remove(key);if(old!=null)encodedChars-=old.length();
    }
    private String hash(Job job){return scope==null?null:NativeIconCache.fileKey(scope,job.species(),job.aspects());}
    private boolean publish(Job job,byte[] png){
        if(!NativeIconCache.valid(png))return false;
        var hash=hash(job);
        if(hash!=null&&global!=null){
            try{NativeIconCache.write(global,hash,png);NativeIconCache.write(local,hash,png);files.put(job.key(),hash);}
            catch(IOException e){return false;}
        }
        // Keep the old inline preview transport for grass/owned icons and
        // isolated tests; no 12 MB ceiling on the full disk cache.
        if(scope==null||GRASS.equals(job.key())||job.key().startsWith("owned:")){
            String url="data:image/png;base64,"+Base64.getEncoder().encodeToString(png);
            if(encodedChars+url.length()<=MAX_ENCODED_CHARS){images.put(job.key(),url);encodedChars+=url.length();}
        }
        return scope==null?images.containsKey(job.key()):files.containsKey(job.key());
    }
    public synchronized Job poll(){
        if(session==null)return null;
        for(int i=0;i<24&&!pending.isEmpty();i++){
            var job=pending.get(GRASS);
            if(job==null)job=pending.values().stream().filter(j->j.key().startsWith("owned:")).findFirst().orElse(null);
            if(job==null)job=pending.values().iterator().next();
            pending.remove(job.key());attempted.add(job.key());
            String hash=hash(job);
            if(hash!=null){
                try{
                    byte[] png=NativeIconCache.read(local,hash);
                    if(png==null)png=NativeIconCache.read(global,hash);
                    if(png!=null&&publish(job,png))continue;
                }catch(IOException ignored){/* regenerate invalid/missing cache */}
            }
            return job;
        }
        return null;
    }
    public synchronized boolean complete(Job job,byte[] png){
        return Objects.equals(session,job.session())&&job.equals(requests.get(job.key()))&&attempted.contains(job.key())
            &&!images.containsKey(job.key())&&!files.containsKey(job.key())&&publish(job,png);
    }
    public synchronized List<Icon> snapshot(UUID session){
        if(!Objects.equals(this.session,session)||session==null)return List.of();
        return images.entrySet().stream().map(e->new Icon(e.getKey(),e.getValue())).toList();
    }
    public synchronized List<IconFile> fileSnapshot(UUID session){
        if(!Objects.equals(this.session,session)||session==null)return List.of();
        return files.entrySet().stream().map(e->new IconFile(e.getKey(),e.getValue())).toList();
    }
}

package dev.glaziola.pkvault.bridge;

import java.io.IOException;
import java.nio.ByteBuffer;
import java.nio.charset.StandardCharsets;
import java.nio.file.*;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.*;
import java.util.stream.Stream;

/** Content-addressed native renders. Scope includes the renderer revision,
 * installed pack file metadata, active resource packs and world data packs.
 * Per-world copies allow offline/portable worlds without global path access. */
public final class NativeIconCache {
    private NativeIconCache(){}
    public static String hash(String value){
        try{return HexFormat.of().formatHex(MessageDigest.getInstance("SHA-256").digest(value.getBytes(StandardCharsets.UTF_8)));}
        catch(NoSuchAlgorithmException e){throw new AssertionError(e);}
    }
    public static String fingerprint(Path instance,Path world,List<String> resourcePacks,List<String> dataPacks) throws IOException{
        var lines=new ArrayList<String>();
        lines.add("pkvault-native-profile-3");
        lines.addAll(resourcePacks.stream().map(p->"resource:"+p).toList());
        lines.addAll(dataPacks.stream().map(p->"data:"+p).toList());
        for(String dir:List.of("mods","resourcepacks","config/cobblemon","global_packs","datapacks","kubejs","defaultconfigs"))
            stamp(instance.resolve(dir),dir,lines);
        if(world!=null){stamp(world.resolve("datapacks"),"world/datapacks",lines);stamp(world.resolve("serverconfig"),"world/serverconfig",lines);}
        return hash(String.join("\n",lines));
    }
    private static void stamp(Path root,String name,List<String> lines)throws IOException{
        if(!Files.isDirectory(root,LinkOption.NOFOLLOW_LINKS))return;
        try(Stream<Path> walk=Files.walk(root)){
            var paths=walk.filter(p->Files.isRegularFile(p,LinkOption.NOFOLLOW_LINKS)).sorted().limit(100001).toList();
            if(paths.size()>100000)throw new IOException("Pack fingerprint exceeds file limit");
            for(Path p:paths)lines.add(name+"/"+root.relativize(p).toString().replace('\\','/')+":"+Files.size(p)+":"+Files.getLastModifiedTime(p).toMillis());
        }
    }
    public static String fileKey(String scope,String species,Set<String> aspects){
        return hash(scope+"\n"+species+"\n"+String.join("\n",new TreeSet<>(aspects)));
    }
    public static boolean valid(byte[] png){
        if(png==null||png.length<24||png.length>250000)return false;
        byte[] signature={(byte)137,80,78,71,13,10,26,10};
        for(int i=0;i<signature.length;i++)if(png[i]!=signature[i])return false;
        var b=ByteBuffer.wrap(png);
        return b.getInt(8)==13&&b.getInt(12)==0x49484452&&b.getInt(16)==NativeIconExchange.PIXELS&&b.getInt(20)==NativeIconExchange.PIXELS;
    }
    public static byte[] read(Path root,String key)throws IOException{
        if(root==null)return null;
        var file=root.resolve(key+".png");
        if(!Files.isRegularFile(file,LinkOption.NOFOLLOW_LINKS)||Files.size(file)>250000)return null;
        byte[] png=Files.readAllBytes(file);return valid(png)?png:null;
    }
    public static void write(Path root,String key,byte[] png)throws IOException{
        if(root==null||!valid(png))return;
        Files.createDirectories(root);
        var file=root.resolve(key+".png");
        if(read(root,key)!=null)return;
        var tmp=Files.createTempFile(root,"icon-",".tmp");
        try{Files.write(tmp,png);Files.move(tmp,file,StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);}
        finally{Files.deleteIfExists(tmp);}
    }
}

package dev.glaziola.pkvault.bridge;

import java.io.*;
import java.nio.channels.FileChannel;
import java.nio.channels.FileLock;
import java.nio.file.*;
import java.util.*;

/** Conservative write-ahead journal. Not an implementation of Cobblemon persistence.
 * A backend MUST provide an exclusive, durable transaction receipt for the PC operation.
 * An ambiguous transaction never becomes withdrawable. No automatic rollback of a live PC.
 */
public final class TransferJournal implements AutoCloseable {
    public enum Direction { DEPOSIT, WITHDRAW }
    public enum Phase { PREPARED, COMMITTED, REJECTED, QUARANTINED }
    public enum Outcome { APPLIED, NOT_APPLIED, UNKNOWN }
    public record Entry(UUID transaction, UUID world, UUID player, UUID pokemon, int box, int slot,
                        Direction direction, Phase phase, String nativePayload) {
        public Entry {
            Objects.requireNonNull(transaction); Objects.requireNonNull(world); Objects.requireNonNull(player);
            Objects.requireNonNull(pokemon); Objects.requireNonNull(direction); Objects.requireNonNull(phase);
            Objects.requireNonNull(nativePayload);
            if(box<0 || slot<0 || slot>=30 || nativePayload.isBlank() || nativePayload.length()>4_000_000)
                throw new IllegalArgumentException("Invalid PC transfer record");
        }
        Entry phase(Phase next) { return new Entry(transaction,world,player,pokemon,box,slot,direction,next,nativePayload); }
    }
    /** Implement on the Minecraft server thread. The receipt must survive restart and be bound to
     * this transaction ID and exact operation; observing a missing PC slot alone is insufficient. */
    public interface DurablePc {
        Outcome applyOnce(Entry prepared) throws IOException;
        Outcome receipt(Entry prepared) throws IOException;
    }
    private final Path folder;
    private final FileChannel lockChannel;
    private final FileLock lock;
    private final Map<UUID,Entry> records = new HashMap<>();
    private boolean failed;
    public TransferJournal(Path folder) throws IOException {
        this.folder=folder.toAbsolutePath(); Files.createDirectories(this.folder);
        lockChannel=FileChannel.open(this.folder.resolve("journal.lock"), StandardOpenOption.CREATE,StandardOpenOption.WRITE);
        FileLock acquired=null;
        try {
            acquired=lockChannel.tryLock(); if(acquired==null) throw new IOException("Journal already open");
            try(var paths=Files.list(this.folder)) {
                for(Path p:paths.filter(x->x.getFileName().toString().endsWith(".txn")).toList()) {
                    Entry e=read(p); if(!p.getFileName().toString().equals(e.transaction()+".txn") || records.putIfAbsent(e.transaction(),e)!=null) throw new IOException("Corrupt journal identity");
                }
            }
        } catch(IOException|RuntimeException e) { if(acquired!=null) acquired.release(); lockChannel.close(); throw e; }
        lock=acquired;
    }
    public synchronized List<Entry> entries() { return List.copyOf(records.values()); }
    private void ensureOpen() throws IOException { if(failed || !lock.isValid()) throw new IOException("Journal unavailable; reopen and reconcile"); }
    private static Entry read(Path p) throws IOException {
        if(Files.size(p)>17_000_000) throw new IOException("Journal exceeds limit");
        try(var in=new DataInputStream(new BufferedInputStream(Files.newInputStream(p)))) {
            if(in.readInt()!=0x504b5631) throw new IOException("Unknown journal version");
            UUID tx=UUID.fromString(in.readUTF()), world=UUID.fromString(in.readUTF()), player=UUID.fromString(in.readUTF()), pokemon=UUID.fromString(in.readUTF());
            int box=in.readInt(),slot=in.readInt(); Direction dir=Direction.valueOf(in.readUTF()); Phase phase=Phase.valueOf(in.readUTF());
            int len=in.readInt(); if(len<1||len>16_000_000) throw new IOException("Invalid payload size");
            byte[] data=in.readNBytes(len); if(data.length!=len || in.read()!=-1) throw new IOException("Truncated or trailing journal data");
            return new Entry(tx,world,player,pokemon,box,slot,dir,phase,new String(data,java.nio.charset.StandardCharsets.UTF_8));
        } catch(IllegalArgumentException e) { throw new IOException("Invalid journal",e); }
    }
    private void persist(Entry e) throws IOException {
        ensureOpen(); Path temp=null;
        try {
            temp=Files.createTempFile(folder,"pending-",".tmp");
            try(var file=new FileOutputStream(temp.toFile()); var out=new DataOutputStream(new BufferedOutputStream(file))) {
                out.writeInt(0x504b5631); out.writeUTF(e.transaction().toString()); out.writeUTF(e.world().toString());
                out.writeUTF(e.player().toString()); out.writeUTF(e.pokemon().toString()); out.writeInt(e.box()); out.writeInt(e.slot());
                out.writeUTF(e.direction().name()); out.writeUTF(e.phase().name()); byte[] bytes=e.nativePayload().getBytes(java.nio.charset.StandardCharsets.UTF_8);
                out.writeInt(bytes.length); out.write(bytes); out.flush(); file.getFD().sync();
            }
            Files.move(temp,folder.resolve(e.transaction()+".txn"),StandardCopyOption.ATOMIC_MOVE,StandardCopyOption.REPLACE_EXISTING);
            // Directory durability is required. If the platform cannot provide it, fail closed.
            try(var dir=FileChannel.open(folder,StandardOpenOption.READ)) { dir.force(true); }
            records.put(e.transaction(),e);
        } catch(IOException|RuntimeException ex) { failed=true; throw ex; }
        finally { if(temp!=null) Files.deleteIfExists(temp); }
    }
    /** This is a receipt journal, not the actual vault custody database. Callers must reserve custody
     * before preparing and release it only after the matching COMMITTED record is durable. */
    public synchronized Entry execute(Entry request, DurablePc pc) throws IOException {
        ensureOpen(); Objects.requireNonNull(pc);
        if(request.phase()!=Phase.PREPARED) throw new IllegalArgumentException("Expected prepared request");
        Entry existing=records.get(request.transaction());
        if(existing!=null) {
            if(!existing.phase(Phase.PREPARED).equals(request)) throw new IllegalArgumentException("Transaction ID reused with different request");
            return existing; // never replay mutation after ambiguous failure
        }
        if(records.values().stream().anyMatch(e->e.pokemon().equals(request.pokemon()) && (e.phase()==Phase.PREPARED||e.phase()==Phase.QUARANTINED)))
            throw new IllegalStateException("Pokémon has an unresolved transfer");
        persist(request);
        Outcome outcome;
        try { outcome=pc.applyOnce(request); } catch(IOException|RuntimeException e) { outcome=Outcome.UNKNOWN; }
        return finish(request,outcome);
    }
    public synchronized Entry reconcile(UUID transaction, DurablePc pc) throws IOException {
        ensureOpen(); Entry e=Objects.requireNonNull(records.get(transaction),"Unknown transaction");
        if(e.phase()==Phase.COMMITTED||e.phase()==Phase.REJECTED) return e;
        Outcome outcome;
        try { outcome=pc.receipt(e.phase(Phase.PREPARED)); } catch(IOException|RuntimeException error) { outcome=Outcome.UNKNOWN; }
        return finish(e,outcome);
    }
    private Entry finish(Entry e, Outcome outcome) throws IOException {
        Phase phase=outcome==Outcome.APPLIED?Phase.COMMITTED:outcome==Outcome.NOT_APPLIED?Phase.REJECTED:Phase.QUARANTINED;
        Entry updated=e.phase(phase); persist(updated); return updated;
    }
    @Override public synchronized void close() throws IOException { try { lock.release(); } finally { lockChannel.close(); } }
}

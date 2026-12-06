package dev.glaziola.pkvault.bridge;

import com.sun.net.httpserver.HttpExchange;
import com.sun.net.httpserver.HttpServer;
import java.io.IOException;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.security.SecureRandom;
import java.time.Duration;
import java.util.Base64;
import java.util.UUID;
import java.util.concurrent.Executors;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.atomic.AtomicReference;

/** Local read-only transport. No game classes are accessed by HTTP threads. */
public final class SnapshotEndpoint implements AutoCloseable {
    private record Session(UUID player, String token, byte[] snapshot, long updated) {}
    private final AtomicReference<Session> session = new AtomicReference<>();
    private final SecureRandom random = new SecureRandom();
    private final HttpServer server;
    private final ExecutorService executor;
    private static final long MAX_AGE = Duration.ofSeconds(15).toNanos();
    public SnapshotEndpoint() throws IOException {
        server = HttpServer.create(new InetSocketAddress(InetAddress.getByName("127.0.0.1"), 0), 8);
        executor = Executors.newFixedThreadPool(2, r -> { var t = new Thread(r, "pkvault-readonly"); t.setDaemon(true); return t; });
        server.setExecutor(executor);
        server.createContext("/v1/pc", this::handle);
        server.start();
    }
    public int port() { return server.getAddress().getPort(); }
    public String link(UUID player) {
        byte[] bytes = new byte[32]; random.nextBytes(bytes);
        String token = Base64.getUrlEncoder().withoutPadding().encodeToString(bytes);
        session.set(new Session(player, token, null, 0));
        return token;
    }
    public UUID linkedPlayer() { var s = session.get(); return s == null ? null : s.player(); }
    public void unlink() { session.set(null); }
    public void publish(UUID player, String json) {
        byte[] data = json.getBytes(StandardCharsets.UTF_8);
        if (data.length > 32 * 1024 * 1024) { invalidate(player); throw new IllegalArgumentException("Snapshot exceeds size limit"); }
        session.updateAndGet(s -> s != null && s.player().equals(player) ? new Session(s.player(), s.token(), data, System.nanoTime()) : s);
    }
    public void invalidate(UUID player) {
        session.updateAndGet(s -> s != null && s.player().equals(player) ? new Session(s.player(), s.token(), null, 0) : s);
    }
    private void handle(HttpExchange x) throws IOException {
        try (x) {
            x.getResponseHeaders().set("Cache-Control", "no-store");
            x.getResponseHeaders().set("Content-Type", "application/json; charset=utf-8");
            x.getResponseHeaders().set("X-Content-Type-Options", "nosniff");
            if (!"/v1/pc".equals(x.getRequestURI().getRawPath()) || x.getRequestURI().getRawQuery() != null) { respond(x, 404, "{\"error\":\"not_found\"}"); return; }
            if (!"GET".equals(x.getRequestMethod())) { x.getResponseHeaders().set("Allow", "GET"); respond(x,405,"{\"error\":\"read_only\"}"); return; }
            if (x.getRequestHeaders().containsKey("Origin")) { respond(x,403,"{\"error\":\"browser_origin_not_allowed\"}"); return; }
            var s = session.get();
            String auth = x.getRequestHeaders().getFirst("Authorization");
            if (s == null || auth == null || !MessageDigest.isEqual(("Bearer " + s.token()).getBytes(StandardCharsets.UTF_8), auth.getBytes(StandardCharsets.UTF_8))) { respond(x,401,"{\"error\":\"unauthorized\"}"); return; }
            if (s.snapshot() == null || System.nanoTime() - s.updated() > MAX_AGE) { respond(x,503,"{\"error\":\"snapshot_unavailable\"}"); return; }
            x.sendResponseHeaders(200, s.snapshot().length); x.getResponseBody().write(s.snapshot());
        }
    }
    private static void respond(HttpExchange x,int code,String message) throws IOException { byte[] b=message.getBytes(StandardCharsets.UTF_8); x.sendResponseHeaders(code,b.length); x.getResponseBody().write(b); }
    @Override public void close() { unlink(); server.stop(0); executor.shutdownNow(); }
}

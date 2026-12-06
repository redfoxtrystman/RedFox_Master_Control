package dev.glaziola.pkvault.bridge;
import java.net.URI;
import java.net.http.*;
import java.util.UUID;
public final class SnapshotEndpointTest {
    static int assertions;
    static void check(boolean ok) { assertions++; if(!ok) throw new AssertionError("assertion "+assertions); }
    static HttpResponse<String> call(HttpClient c, URI u,String token,String method,boolean origin)throws Exception {
        var b=HttpRequest.newBuilder(u).method(method,HttpRequest.BodyPublishers.noBody());
        if(token!=null)b.header("Authorization","Bearer "+token);
        if(origin)b.header("Origin","https://example.com");
        return c.send(b.build(),HttpResponse.BodyHandlers.ofString());
    }
    public static void main(String[] args)throws Exception {
        var p=UUID.randomUUID(); var other=UUID.randomUUID(); var c=HttpClient.newHttpClient();
        try(var e=new SnapshotEndpoint()) {
            URI u=URI.create("http://127.0.0.1:"+e.port()+"/v1/pc");
            check(call(c,u,null,"GET",false).statusCode()==401);
            String t=e.link(p); check(t.length()==43);
            check(call(c,u,t,"GET",false).statusCode()==503);
            e.publish(other,"{\"wrong\":true}"); check(call(c,u,t,"GET",false).statusCode()==503);
            e.publish(p,"{\"boxes\":[]}"); var r=call(c,u,t,"GET",false);
            check(r.statusCode()==200); check(r.body().equals("{\"boxes\":[]}"));
            check(r.headers().firstValue("Cache-Control").orElse("").equals("no-store"));
            check(call(c,u,"wrong","GET",false).statusCode()==401);
            check(call(c,u,t,"POST",false).statusCode()==405);
            check(call(c,u,t,"GET",true).statusCode()==403);
            check(call(c,URI.create(u+"/other"),t,"GET",false).statusCode()==404);
            e.invalidate(p); check(call(c,u,t,"GET",false).statusCode()==503);
            e.publish(p,"{\"boxes\":[1]}"); check(call(c,u,t,"GET",false).body().equals("{\"boxes\":[1]}"));
            String t2=e.link(p); check(!t2.equals(t)); check(call(c,u,t,"GET",false).statusCode()==401);
            check(call(c,u,t2,"GET",false).statusCode()==503);
            e.unlink(); check(call(c,u,t2,"GET",false).statusCode()==401);
        }
        System.out.println(assertions+" transport assertions passed");
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.ServiceProcess;
using System.Threading;
using System.Windows.Forms;

namespace GtaMonitor {
 sealed class MonitorService : ServiceBase {
  MonitorEngine engine; readonly string data;
  public MonitorService(string path){data=path;ServiceName="GTA-Monitor";CanStop=true;CanShutdown=true;AutoLog=false;}
  protected override void OnStart(string[] args){engine=new MonitorEngine(data,false);engine.Start();}
  protected override void OnStop(){if(engine!=null)engine.Dispose();}
  protected override void OnShutdown(){OnStop();base.OnShutdown();}
 }
 static class Program {
  static string Arg(string[] args,string key,string fallback=null){int i=Array.IndexOf(args,key);if(i<0)return fallback;if(i+1>=args.Length)throw new ArgumentException("Missing value after "+key);return args[i+1];}
  static bool Has(string[] args,string key){return args.Contains(key);}
  [STAThread] public static int Main(string[] args){
   try{
    string root=Arg(args,"--data",Config.DefaultDir());
    if(Has(args,"--service")){ServiceBase.Run(new MonitorService(root));return 0;}
    if(Has(args,"--dashboard")){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);Application.Run(new Dashboard(root));return 0;}
    if(Has(args,"--init-config")){Directory.CreateDirectory(root);var p=Path.Combine(root,"config.json");if(File.Exists(p))throw new IOException("Existing config not overwritten.");Wire.AtomicText(p,Wire.J.Serialize(new Config()));Console.WriteLine(p);return 0;}
    if(Has(args,"--self-test"))return SelfTest(root);
    if(Has(args,"--foreground")){
     if(!Has(args,"--data"))throw new ArgumentException("Foreground test requires explicit --data folder distinct from installed service.");
     using(var engine=new MonitorEngine(root,false)){engine.Start();Console.WriteLine("Foreground monitor active. Ctrl+C to stop. Data: "+root);var stop=new ManualResetEvent(false);Console.CancelKeyPress+=(s,e)=>{e.Cancel=true;stop.Set();};stop.WaitOne();return 0;}}
    if(Has(args,"--baseline")||Has(args,"--compare")){
     if(!Has(args,"--game-closed"))throw new ArgumentException("Confirm game and runner are closed with --game-closed. Scan is read-only but intensive.");
     var scanRoot=Arg(args,"--root");var output=Arg(args,"--output");if(scanRoot==null||output==null)throw new ArgumentException("Provide --root and --output.");
     return Has(args,"--baseline")?Integrity.Create(scanRoot,output):Integrity.Compare(scanRoot,Arg(args,"--compare"),output,Arg(args,"--strip-prefix"));
    }
    if(Has(args,"--export")){Export(root,Arg(args,"--export"),Arg(args,"--format","ndjson"));return 0;}
    Console.WriteLine("GTA-MONITOR v1\n--dashboard [--data DIR]\n--init-config [--data DIR]\n--self-test --data DIR\n--foreground --data DIR\n--export FILE --format ndjson|json|csv|text [--data DIR]\n--baseline --root DIR --output FILE --game-closed\n--compare BASELINE --root DIR --output CSV --game-closed [--strip-prefix LINUX_PREFIX]");return 0;
   }catch(Exception e){Console.Error.WriteLine("ERROR: "+e);return 1;}
  }
  static int SelfTest(string root){
   // Never start live telemetry or create a service. Always use an isolated subdirectory.
   string test=Path.Combine(Path.GetFullPath(root),"selftest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(test);
   using(var e=new MonitorEngine(test,true)){
    e.Start();e.Emit("network","connection_opened","info",Wire.Process("example.exe",1234,1000,null,@"C:\Example\example.exe",null,null),Wire.D("DestinationIp","192.0.2.10","DestinationPort","443","Protocol","tcp","synthetic",true),null);
    e.Emit("security","synthetic_test_alert","high",null,Wire.D("synthetic",true,"note","not a real security event"),null);
    Thread.Sleep(6500);e.Stop();
   }
   using(var s=new Store(Path.Combine(test,"events.sqlite"),true)){long n=s.Number("SELECT COUNT(*) FROM events");if(n<4)throw new IOException("Too few persisted events.");if(s.Number("SELECT COUNT(DISTINCT event_id) FROM events")!=n)throw new IOException("Duplicate IDs.");
    long previous=0;foreach(var e in s.ReadAfter(0,100)){if(e.Key!=previous+1)throw new IOException("Sequence gap.");previous=e.Key;var d=Wire.J.Deserialize<Dictionary<string,object>>(e.Value);if(Wire.Get(d,"protocol")!=Wire.Protocol||Wire.Utf8.GetByteCount(e.Value)>=Wire.MaxBytes)throw new IOException("Invalid wire record.");}
    Console.WriteLine("PASS: "+n+" events, unique UUIDs, contiguous sequences, SQLite persistence, schema envelope. Data: "+test);}
   string smallRoot=Path.Combine(test,"mock-game");Directory.CreateDirectory(smallRoot);File.WriteAllText(Path.Combine(smallRoot,"one.txt"),"fake test file");string baseline=Path.Combine(test,"baseline.txt");if(Integrity.Create(smallRoot,baseline)!=0)throw new IOException("Baseline failed.");File.WriteAllText(Path.Combine(smallRoot,"one.txt"),"intentional change");if(Integrity.Compare(smallRoot,baseline,Path.Combine(test,"comparison.csv"),null)!=0)throw new IOException("Compare failed.");
   if(!File.ReadAllText(Path.Combine(test,"comparison.csv")).Contains("MODIFIED"))throw new IOException("Modification not detected.");
   Console.WriteLine("PASS: isolated integrity comparison. No live game files, network probes, or settings modified.");return 0;
  }
  static void Export(string root,string output,string format){
   if(output==null)throw new ArgumentException("Choose an export path.");if(!new[]{"ndjson","json","csv","text"}.Contains(format))throw new ArgumentException("Unknown export format.");
   using(var store=new Store(Path.Combine(root,"events.sqlite"),true))using(var w=new StreamWriter(new FileStream(output,FileMode.CreateNew,FileAccess.Write),Wire.Utf8)){
    if(format=="csv")w.WriteLine("sequence,timestamp_utc,session_id,category,event_type,severity,process,details_json");
    if(format=="json")w.WriteLine("[");long cursor=0;bool first=true;
    while(true){var list=store.ReadAfter(cursor,1000);if(list.Count==0)break;foreach(var row in list){cursor=row.Key;var ev=Wire.J.Deserialize<Dictionary<string,object>>(row.Value);
     if(format=="ndjson")w.WriteLine(row.Value);else if(format=="json"){if(!first)w.WriteLine(",");w.Write(row.Value);}else if(format=="csv"){var p=ev["process"] as Dictionary<string,object>;w.WriteLine(String.Join(",",new[]{cursor.ToString(),Integrity.Csv(Wire.Get(ev,"timestamp_utc")),Integrity.Csv(Wire.Get(ev,"session_id")),Integrity.Csv(Wire.Get(ev,"category")),Integrity.Csv(Wire.Get(ev,"event_type")),Integrity.Csv(Wire.Get(ev,"severity")),Integrity.Csv(Wire.Get(p,"name")),Integrity.Csv(Wire.J.Serialize(ev["details"]))}));}
     else w.WriteLine(Wire.Get(ev,"timestamp_utc")+" ["+Wire.Get(ev,"severity")+"] "+Wire.Get(ev,"category")+" / "+Wire.Get(ev,"event_type")+" | session "+Wire.Get(ev,"session_id")+"\r\n  "+Wire.J.Serialize(ev["details"]));first=false;}
    }if(format=="json")w.WriteLine("\n]");
   }Console.WriteLine("Export completed: "+output);
  }
 }
}

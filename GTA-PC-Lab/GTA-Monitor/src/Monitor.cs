using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Xml.Linq;
using Microsoft.Win32;

namespace GtaMonitor {
 sealed class Pending {
  public string Category, Type, Severity, Time, Session, Mode;
  public Dictionary<string,object> Process,Details;
 }
 sealed class MonitorEngine : IDisposable {
  readonly string root,configPath,dbPath;
  readonly object configGate=new object(), processGate=new object(), fsGate=new object();
  Config cfg; volatile bool stopping; volatile string session=Guid.NewGuid().ToString(), mode="idle", transportState="starting", lastError=null;
  readonly string instanceId;
  string request="", runner=""; DateTime startUtc=DateTime.UtcNow, nextPerf=DateTime.UtcNow, lastConfig=DateTime.MinValue;
  Store store; RotatingLog log; Thread writer, sender, heartbeat; long sequence, dropped, alertCount, persisted, lastSent;
  long fsCount; DateTime fsWindow=DateTime.UtcNow;
  readonly BlockingCollection<Pending> critical=new BlockingCollection<Pending>(2048), regular=new BlockingCollection<Pending>(8192);
  readonly List<EventLogWatcher> watchers=new List<EventLogWatcher>();
  readonly List<FileSystemWatcher> files=new List<FileSystemWatcher>();
  readonly List<ManagementEventWatcher> wmi=new List<ManagementEventWatcher>();
  readonly ConcurrentDictionary<string,string> coverage=new ConcurrentDictionary<string,string>();
  readonly Dictionary<int,Dictionary<string,object>> procs=new Dictionary<int,Dictionary<string,object>>();
  readonly Dictionary<int,Tuple<DateTime,TimeSpan>> cpu=new Dictionary<int,Tuple<DateTime,TimeSpan>>();
  readonly Dictionary<string,Tuple<long,long,string>> hashes=new Dictionary<string,Tuple<long,long,string>>(StringComparer.OrdinalIgnoreCase);
  readonly object hashGate=new object();
  readonly bool synthetic;
  public MonitorEngine(string dataDir,bool fake) {
   root=Path.GetFullPath(dataDir);synthetic=fake;
   Directory.CreateDirectory(root);configPath=Path.Combine(root,"config.json");dbPath=Path.Combine(root,"events.sqlite");
   cfg=Config.Load(configPath);cfg.Check();mode=cfg.mode;runner=cfg.runner;request=cfg.sessionRequest;
   store=new Store(dbPath,false);sequence=store.Number("SELECT COALESCE(MAX(sequence),0) FROM events");
   instanceId=store.Meta("instance_id");
   if(String.IsNullOrEmpty(instanceId)){instanceId=Guid.NewGuid().ToString();store.PutMeta("instance_id",instanceId);}
   log=new RotatingLog(Path.Combine(root,"logs"));if(File.Exists(configPath))lastConfig=File.GetLastWriteTimeUtc(configPath);
  }
  public void Start(){
   writer=LaunchThread(WriteLoop,"GTA writer");sender=LaunchThread(SendLoop,"GTA transport");
   Emit("session","session_started","info",null,SessionDetails("service_start"),null);
   if(!synthetic){
    InitialProcesses();ConfigureEvents();ConfigureFiles();SnapshotSettings(true);
   }else {coverage["test"]="synthetic events only";}
   heartbeat=LaunchThread(HeartbeatLoop,"GTA heartbeat");
  }
  Thread LaunchThread(ThreadStart action,string name){var t=new Thread(action){IsBackground=true,Name=name};t.Start();return t;}
  Dictionary<string,object> SessionDetails(string reason){lock(configGate){return Wire.D("reason",reason,"monitor_instance_id",instanceId,"runner",cfg.runner,"runner_version",cfg.runnerVersion,"launcher_version",cfg.launcherVersion,"executable_hashes",cfg.executableHashes,"enabled_mods",cfg.enabledMods,"installed_hooks",cfg.installedHooks,"internet_status","not_probed","network_adapter_available",NetworkAvailable(),"notes",Wire.Limit(cfg.notes,3000),"outcome",Wire.Limit(cfg.outcome,1000));}}
  static bool NetworkAvailable(){try{return NetworkInterface.GetIsNetworkAvailable();}catch{return false;}}
  public void Emit(string category,string type,string severity,Dictionary<string,object> process,Dictionary<string,object> details,string time) {
   if(stopping)return;
   var p=new Pending{Category=category,Type=type,Severity=severity,Process=process,Details=details,Time=time??Wire.Utc(),Session=session,Mode=mode};
   bool high=severity=="critical"||severity=="high"||category=="heartbeat"||category=="health"||category=="session";
   if(!(high?critical.TryAdd(p):regular.TryAdd(p)))Interlocked.Increment(ref dropped);
   if(severity=="high"||severity=="critical"||severity=="medium")Interlocked.Increment(ref alertCount);
  }
  void WriteLoop(){
   while(!stopping||critical.Count>0||regular.Count>0){
    Pending p;if(!critical.TryTake(out p)&&!regular.TryTake(out p,200))continue;
    try {
     var record=Wire.Event(p.Session,sequence+1,p.Category,p.Type,p.Severity,p.Process,p.Details,p.Mode,p.Time);
     var d=(Dictionary<string,object>)record["details"];if(!d.ContainsKey("monitor_instance_id"))d["monitor_instance_id"]=instanceId;
     string json=Wire.Encode(record);store.Add(sequence+1,record,json);Interlocked.Increment(ref sequence);Interlocked.Increment(ref persisted);
     try{log.Append(json);}catch(Exception ex){lastError="NDJSON mirror: "+ex.Message;coverage["local_ndjson"]="error";}
    }catch(Exception ex){lastError="Local database: "+Wire.Limit(ex.Message,512);coverage["storage"]="error";Interlocked.Increment(ref dropped);Thread.Sleep(250);}
   }
  }
  void SendLoop(){
   string kind=cfg.transport;string cursorKey="sent_"+kind;long cursor=0;long.TryParse(store.Meta(cursorKey),out cursor);Interlocked.Exchange(ref lastSent,cursor);
   while(!stopping){
    ITransport link=null;
    try{
     link=kind=="virtio"?(ITransport)new SerialTransport(cfg.serialDevice):new FileTransport(Path.Combine(root,"transport.ndjson"));
     link.Connect();transportState=kind=="virtio"?"virtio device open (host storage unconfirmed)":"standalone Windows / local export";
     while(!stopping){
      var batch=store.ReadAfter(cursor,64);
      if(batch.Count==0){Thread.Sleep(150);continue;}
      foreach(var row in batch){
       if(stopping)break;
       link.Send(Wire.Utf8.GetBytes(row.Value+"\n"));
       // Persist only the local write cursor. The host receiver must detect gaps and duplicates.
       store.PutMeta(cursorKey,row.Key.ToString());cursor=row.Key;Interlocked.Exchange(ref lastSent,cursor);
      }
     }
    }catch(Exception ex){transportState=kind=="virtio"?"virtio unavailable; buffering locally":"local export unavailable; SQLite retained";lastError=Wire.Limit(ex.Message,512);if(!stopping)Thread.Sleep(2000);}
    finally{if(link!=null)link.Dispose();}
   }
  }
  void HeartbeatLoop(){
   while(!stopping){
    try{
     if(!synthetic){
      Reload();if(DateTime.UtcNow>=nextPerf){SnapshotPerformance();SnapshotSettings(false);nextPerf=DateTime.UtcNow.AddSeconds(mode=="gaming"?cfg.gamingPerformanceSeconds:cfg.detailedPerformanceSeconds);}
     }
     long lost=Interlocked.Read(ref dropped);
     var stats=Wire.D("monitor_instance_id",instanceId,"uptime_seconds",(long)(DateTime.UtcNow-startUtc).TotalSeconds,"transport",transportState,"last_local_write_sequence",Interlocked.Read(ref lastSent),"highest_persisted_sequence",Interlocked.Read(ref sequence),"queued",critical.Count+regular.Count,"dropped_total",lost,"network_adapter_available",NetworkAvailable(),"internet_status","unknown_not_probed","coverage",new Dictionary<string,string>(coverage),"last_error",lastError);
     Emit("heartbeat","heartbeat",lost>0?"medium":"info",null,stats,null);
     try{WriteStatus();}catch(Exception ex){lastError=Wire.Limit(ex.Message,512);}
    }catch(Exception ex){lastError="Heartbeat: "+Wire.Limit(ex.Message,512);}
    for(int i=0;i<10&&!stopping;i++)Thread.Sleep(500);
   }
  }
  void WriteStatus(){
   List<Dictionary<string,object>> list;lock(processGate){list=procs.Values.Where(p=>Match(Wire.Get(p,"name"))).Take(100).Select(p=>new Dictionary<string,object>(p)).ToList();}
   var data=Wire.D("timestamp_utc",Wire.Utc(),"session_id",session,"mode",mode,"transport",transportState,"runner",runner,"duration_seconds",(long)(DateTime.UtcNow-startUtc).TotalSeconds,"persisted",Interlocked.Read(ref sequence),"alerts",Interlocked.Read(ref alertCount),"dropped",Interlocked.Read(ref dropped),"queue",critical.Count+regular.Count,"last_error",lastError,"network_adapter_available",NetworkAvailable(),"coverage",new Dictionary<string,string>(coverage),"processes",list,"warning","No detected alerts is not proof of safety.");
   Wire.AtomicText(Path.Combine(root,"status.json"),Wire.J.Serialize(data));
  }
  void Reload(){
   if(!File.Exists(configPath))return;DateTime stamp=File.GetLastWriteTimeUtc(configPath);if(stamp==lastConfig)return;
   lastConfig=stamp;
   try{
    Config next=Config.Load(configPath);
    lock(configGate){
     if(next.transport!=cfg.transport||next.serialDevice!=cfg.serialDevice){coverage["configuration"]="Transport changes require service restart.";next.transport=cfg.transport;next.serialDevice=cfg.serialDevice;}
     bool newSession=next.sessionRequest!=request;
     bool changedMode=next.mode!=mode;
     if(newSession){Emit("session","session_ended","info",null,SessionDetails("new_session_request"),null);session=Guid.NewGuid().ToString();startUtc=DateTime.UtcNow;request=next.sessionRequest;}
     bool rootsChanged=!next.watchRoots.SequenceEqual(cfg.watchRoots)||next.watchFiles!=cfg.watchFiles;
     cfg=next;mode=next.mode;runner=next.runner;
     if(newSession)Emit("session","session_started","info",null,SessionDetails("local_configuration"),null);
     if(changedMode)Emit("session","mode_changed","info",null,SessionDetails("local_configuration"),null);
     if(rootsChanged){foreach(var f in files)f.Dispose();files.Clear();ConfigureFiles();}
    }
   }catch(Exception ex){coverage["configuration"]="Rejected: "+Wire.Limit(ex.Message,300);}
  }
  bool Match(string name){if(String.IsNullOrWhiteSpace(name))return false;Config c=cfg;return c.processNames.Any(x=>!String.IsNullOrWhiteSpace(x)&&name.IndexOf(x,StringComparison.OrdinalIgnoreCase)>=0);}
  static bool Script(string name){if(name==null)return false;name=Path.GetFileNameWithoutExtension(name).ToLowerInvariant();return new[]{"powershell","pwsh","cmd","wscript","cscript","mshta"}.Contains(name);}
  static int? Int(string s){if(String.IsNullOrWhiteSpace(s))return null;try{return s.StartsWith("0x",StringComparison.OrdinalIgnoreCase)?Convert.ToInt32(s.Substring(2),16):Convert.ToInt32(s);}catch{return null;}}
  static string Value(Dictionary<string,string> d,string key){string v;return d.TryGetValue(key,out v)&&!String.IsNullOrWhiteSpace(v)?Wire.Limit(v,4096):null;}
  static string ShaFrom(string hashes){if(hashes==null)return null;foreach(string h in hashes.Split(',')){if(h.StartsWith("SHA256=",StringComparison.OrdinalIgnoreCase)&&h.Length==71)return h.Substring(7).ToLowerInvariant();}return null;}
  string HashTarget(string path){
   if(String.IsNullOrEmpty(path)||!File.Exists(path))return null;
   try{
    var f=new FileInfo(path);if((f.Attributes&FileAttributes.ReparsePoint)!=0||f.Length>512L*1024*1024)return null;
    lock(hashGate){Tuple<long,long,string> hit;if(hashes.TryGetValue(path,out hit)&&hit.Item1==f.Length&&hit.Item2==f.LastWriteTimeUtc.Ticks)return hit.Item3;}
    string h;using(var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var sha=SHA256.Create())h=BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    lock(hashGate){if(hashes.Count>2048)hashes.Clear();hashes[path]=Tuple.Create(f.Length,f.LastWriteTimeUtc.Ticks,h);}return h;
   }catch{return null;}
  }
  static string CertificateSubject(string path){try{if(String.IsNullOrEmpty(path)||!File.Exists(path))return null;using(var c=new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))return c.Subject;}catch{return null;}}
  Dictionary<string,object> ProcessInfo(string name,int? pid,int? ppid,string guid,string path,string hash,string publisher){
   if(pid.HasValue){lock(processGate){Dictionary<string,object> old;if(procs.TryGetValue(pid.Value,out old)){if(name==null)name=Wire.Get(old,"name");if(!ppid.HasValue)ppid=Int(Wire.Get(old,"parent_pid"));if(guid==null)guid=Wire.Get(old,"process_guid");if(path==null)path=Wire.Get(old,"path");if(hash==null)hash=Wire.Get(old,"sha256");if(publisher==null)publisher=Wire.Get(old,"publisher");}}}
   return Wire.Process(name,pid,ppid,guid,path,hash,publisher);
  }
  void RegisterProcess(string name,int? pid,int? ppid,string guid,string path,string hash,string publisher,bool started,Dictionary<string,object> details,string time){
   if(name==null&&path!=null)name=Path.GetFileName(path);
   if(started){
    if(guid==null)guid=Guid.NewGuid().ToString();
    if(Match(name)){if(hash==null)hash=HashTarget(path);if(publisher==null)publisher=CertificateSubject(path);details["publisher_verification"]="certificate subject, not a verified signature";}
    var p=Wire.Process(name,pid,ppid,guid,path,hash,publisher);
    if(pid.HasValue)lock(processGate){procs[pid.Value]=p;}
    Emit("process","process_started",Script(name)?"medium":"info",p,details,time);
   }else{
    var p=ProcessInfo(name,pid,ppid,guid,path,hash,publisher);if(pid.HasValue)lock(processGate){procs.Remove(pid.Value);cpu.Remove(pid.Value);}
    Emit("process","process_terminated","info",p,details,time);
   }
  }
  void InitialProcesses(){
   try{using(var q=new ManagementObjectSearcher("SELECT ProcessId,ParentProcessId,Name,ExecutablePath FROM Win32_Process"))using(var items=q.Get())foreach(ManagementObject p in items)try{
    int pid=Convert.ToInt32(p["ProcessId"]);string name=Convert.ToString(p["Name"]);string path=p["ExecutablePath"]==null?null:Convert.ToString(p["ExecutablePath"]);int? parent=Int(Convert.ToString(p["ParentProcessId"]));var record=Wire.Process(name,pid,parent,Guid.NewGuid().ToString(),path,null,null);lock(processGate)procs[pid]=record;
    if(Match(name))Emit("process","process_already_running","info",record,Wire.D("telemetry","initial WMI snapshot"),null);
   }catch{}coverage["initial_processes"]="WMI snapshot";}catch(Exception ex){coverage["initial_processes"]="unavailable: "+Wire.Limit(ex.Message,160);}
  }
  bool WatchLog(string channel,int[] ids,Action<EventRecord> handler){
   try{
    using(var config=new EventLogConfiguration(channel)){if(!config.IsEnabled){coverage[channel]="disabled; no changes made";return false;}}
    string query="*[System[("+String.Join(" or ",ids.Select(i=>"EventID="+i).ToArray())+")]]";
    var watcher=new EventLogWatcher(new EventLogQuery(channel,PathType.LogName,query));
    watcher.EventRecordWritten+=(s,e)=>{if(e.EventException!=null){coverage[channel]="subscription error: "+Wire.Limit(e.EventException.Message,200);Emit("health","event_subscription_error","medium",null,Wire.D("channel",channel),null);return;}if(e.EventRecord!=null)using(var rec=e.EventRecord)try{handler(rec);}catch(Exception ex){coverage[channel]="parse failure: "+Wire.Limit(ex.Message,150);}};
    watcher.Enabled=true;watchers.Add(watcher);coverage[channel]="subscribed; individual event policy/filter coverage unconfirmed";return true;
   }catch(Exception ex){coverage[channel]="unavailable: "+Wire.Limit(ex.Message,200);return false;}
  }
  void ConfigureEvents(){
   bool sysmon=WatchLog("Microsoft-Windows-Sysmon/Operational",new[]{1,3,4,5,6,7,8,9,10,11,12,13,14,16,19,20,21,22,23,25,26,29,255},Sysmon);
   WatchLog("Security",new[]{1102,4688,4689,4697,4698,4699,4700,4701,4702,4719,4720,4726,4732,4733,4946,4947,4948,4950,5152,5154,5155,5156,5157,5158,5159},r=>Security(r,sysmon));
   WatchLog("System",new[]{6005,6006,104,7040,7045,7036,41,17,18,19,4101},SystemEvent);
   WatchLog("Microsoft-Windows-Windows Defender/Operational",new[]{1116,1117,1118,1119,5001,5007,5013},Defender);
   WatchLog("Microsoft-Windows-TaskScheduler/Operational",new[]{106,140,141,142},TaskEvent);
   WatchLog("Application",new[]{1000,1001,1002},Crash);
   if(!sysmon)StartWmi();
   coverage["network_bytes_per_process"]="unavailable";coverage["GPU_temperature_FPS_frame_times"]="unavailable";coverage["ETW_direct"]="not implemented";coverage["sensitive_file_reads"]="not available via FileSystemWatcher; audit telemetry only";
  }
  void StartWmi(){
   foreach(bool create in new[]{true,false})try{
    var w=new ManagementEventWatcher(new WqlEventQuery("SELECT * FROM Win32_Process"+(create?"Start":"Stop")+"Trace"));
    w.EventArrived+=(s,e)=>{try{var n=e.NewEvent;RegisterProcess(Convert.ToString(n["ProcessName"]),Int(Convert.ToString(n["ProcessID"])),create?Int(Convert.ToString(n["ParentProcessID"])):null,null,null,null,null,create,Wire.D("telemetry","WMI; path, command-line and signatures may be unavailable"),null);}catch{}};
    w.Start();wmi.Add(w);coverage["WMI process "+(create?"start":"stop")]="subscribed";
   }catch(Exception ex){coverage["WMI process "+(create?"start":"stop")]="unavailable: "+Wire.Limit(ex.Message,150);}
  }
  static Dictionary<string,string> Data(EventRecord e){var d=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);XDocument x=XDocument.Parse(e.ToXml());foreach(var node in x.Descendants().Where(n=>n.Name.LocalName=="Data")){var name=node.Attribute("Name");if(name!=null)d[name.Value]=Wire.Limit(node.Value,4096);}return d;}
  static string EventTime(EventRecord e){return e.TimeCreated.HasValue?e.TimeCreated.Value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'"):Wire.Utc();}
  static Dictionary<string,object> Details(EventRecord e,Dictionary<string,string> d,params string[] keys){var r=Wire.D("channel",e.LogName,"provider",e.ProviderName,"windows_event_id",e.Id,"record_id",e.RecordId);foreach(string k in keys)r[k]=Value(d,k);return r;}
  static string PathMetadata(string p){
   if(p==null)return null;string s=p.ToLowerInvariant();
   if(s.Contains("login data")||s.Contains("cookies")||s.Contains("credentials")||s.Contains("web data")||s.Contains("dpapi")||s.Contains("\\vault\\")||s.Contains("local state"))return "[sensitive credential-store path redacted]";
   return Wire.Limit(p,4096);
  }
  void Sysmon(EventRecord e){
   var d=Data(e);int id=e.Id;string time=EventTime(e);string path=Value(d,"Image");int? pid=Int(Value(d,"ProcessId")),ppid=Int(Value(d,"ParentProcessId"));string guid=Value(d,"ProcessGuid");
   string name=path==null?null:Path.GetFileName(path),hash=ShaFrom(Value(d,"Hashes"));var p=ProcessInfo(name,pid,ppid,guid,path,hash,null);Dictionary<string,object> a;
   if(id==1||id==5){a=Details(e,d,"IntegrityLevel","ParentImage","LogonId","TerminalSessionId");a["command_line"]="redacted (arguments not collected)";RegisterProcess(name,pid,ppid,guid,path,hash,null,id==1,a,time);return;}
   if(id==3){a=Details(e,d,"Protocol","Initiated","SourceIp","SourcePort","DestinationIp","DestinationPort","DestinationHostname","SourceIsIpv6","DestinationIsIpv6");a["bytes_sent"]=null;a["bytes_received"]=null;a["duration_seconds"]=null;Emit("network","connection_opened","info",p,a,time);return;}
   if(id==22){Emit("dns","dns_query","info",p,Details(e,d,"QueryName","QueryStatus"),time);return;}
   if(id==7||id==6){a=Details(e,d,"ImageLoaded","Signed","Signature","SignatureStatus");a["sha256"]=hash;Emit(id==6?"persistence":"process",id==6?"driver_loaded":"module_loaded",Value(d,"Signed")=="false"?"medium":"info",p,a,time);return;}
   if(id==8||id==9||id==10||id==25){
    a=Details(e,d,"SourceImage","SourceProcessId","SourceProcessGuid","TargetImage","TargetProcessId","TargetProcessGuid","GrantedAccess","Type");a["interpretation"]="Indicator requires investigation; not proof of injection or malware.";
    if(id==10&&mode=="gaming"&&!Match(Value(d,"SourceImage"))&&!Match(Value(d,"TargetImage"))&&!(Value(d,"TargetImage")??"").EndsWith("lsass.exe",StringComparison.OrdinalIgnoreCase))return;
    Emit("security",id==8?"remote_thread_created":id==9?"raw_access_read":id==10?"cross_process_access":"process_tampering",id==25||id==8?"high":"medium",p,a,time);return;
   }
   if(id==11||id==23||id==26||id==29){string target=Value(d,"TargetFilename");if(IsOwn(target))return;a=Details(e,d);a["path"]=PathMetadata(target);a["sha256"]=hash;Emit("filesystem",id==11?"file_created":id==29?"executable_detected":"file_deleted",id==29||IsExecutable(target)?"medium":"info",p,a,time);return;}
   if(id==12||id==13||id==14){string target=Value(d,"TargetObject");a=Details(e,d,"EventType");a["registry_path"]=PathMetadata(target);bool risky=PersistenceKey(target);if(mode=="gaming"&&!risky)return;Emit(risky?"persistence":"registry","registry_changed",risky?"medium":"info",p,a,time);return;}
   if(id>=19&&id<=21){Emit("persistence","wmi_subscription_changed","high",p,Details(e,d,"Operation","Name","EventNamespace"),time);return;}
   Emit("security",id==255?"sysmon_error":"sysmon_state_changed",id==255?"high":"medium",p,Details(e,d,"State","ConfigurationFileHash"),time);
  }
  void Security(EventRecord e,bool sysmon){
   var d=Data(e);int id=e.Id;string time=EventTime(e);
   if(id==4688||id==4689){if(sysmon)return;string path=Value(d,id==4688?"NewProcessName":"ProcessName");int? pid=Int(Value(d,id==4688?"NewProcessId":"ProcessId"));var a=Details(e,d,"TokenElevationType","MandatoryLabel","ParentProcessName");a["command_line"]="redacted (arguments not collected)";RegisterProcess(path==null?null:Path.GetFileName(path),pid,id==4688?Int(Value(d,"ProcessId")):null,null,path,null,null,id==4688,a,time);return;}
   if(id>=5152&&id<=5159){string path=Value(d,"Application");int? pid=Int(Value(d,"ProcessID"));if(id==5152&&mode=="gaming")return;var a=Details(e,d,"Direction","SourceAddress","SourcePort","DestAddress","DestPort","Protocol","FilterRTID","LayerName");a["bytes_sent"]=null;a["bytes_received"]=null;string type=(id==5152||id==5155||id==5157||id==5159)?"connection_blocked":(id==5154||id==5158)?"listener_allowed":"connection_allowed";Emit("network",type,type=="connection_blocked"?"medium":"info",ProcessInfo(path==null?null:Path.GetFileName(path),pid,null,null,path,null,null),a,time);return;}
   string type2=id==1102?"security_log_cleared":id==4719?"audit_policy_changed":id>=4946?"firewall_policy_changed":id==4720?"account_created":id==4726?"account_deleted":id==4732||id==4733?"group_membership_changed":id==4697?"service_installed":"scheduled_task_changed";
   Emit(id==1102||id==4719||id>=4946?"security":"persistence",type2,id==1102?"critical":"high",null,Details(e,d,"ServiceName","TaskName","TargetUserName","TargetSid","RuleName"),time);
  }
  void SystemEvent(EventRecord e){var d=Data(e);string t=e.Id==7045?"service_installed":e.Id==7040?"service_start_type_changed":e.Id==104?"event_log_cleared":e.Id==7036?"service_state_changed":"system_event";if(e.Id==7036&&!d.Values.Any(v=>v.IndexOf("GTA-Monitor",StringComparison.OrdinalIgnoreCase)>=0||v.IndexOf("Defender",StringComparison.OrdinalIgnoreCase)>=0||v.IndexOf("Sysmon",StringComparison.OrdinalIgnoreCase)>=0))return;Emit(e.Id==7045||e.Id==7040?"persistence":"health",t,e.Id==104?"high":e.Id==7045?"medium":"low",null,Details(e,d,"ServiceName","param1","param2"),EventTime(e));}
  void Defender(EventRecord e){var d=Data(e);Emit("security",e.Id==1116?"defender_detection":e.Id==5013?"defender_tamper_blocked":"defender_event",e.Id==1116||e.Id==5013?"critical":"medium",null,Details(e,d,"Threat Name","Severity Name","Action Name","Error Code"),EventTime(e));}
  void TaskEvent(EventRecord e){var d=Data(e);Emit("persistence","scheduled_task_changed","medium",null,Details(e,d,"TaskName"),EventTime(e));}
  void Crash(EventRecord e){var d=Data(e);if(mode=="gaming"&&!d.Values.Any(v=>Match(v)))return;Emit("crash",e.Id==1002?"application_hang":"application_error","medium",null,Details(e,d,"AppName","AppVersion","ModuleName","ExceptionCode","FaultingApplicationPath"),EventTime(e));}
  static bool PersistenceKey(string path){if(path==null)return false;string p=path.ToLowerInvariant();return p.Contains("\\run")||p.Contains("services")||p.Contains("winlogon")||p.Contains("defender")||p.Contains("firewall")||p.Contains("wmi")||p.Contains("shell")||p.Contains("terminal server")||p.Contains("proxy");}
  bool IsOwn(string p){return p!=null&&p.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);}
  static bool IsExecutable(string p){if(p==null)return false;string ext=Path.GetExtension(p).ToLowerInvariant();return new[]{".exe",".dll",".sys",".ps1",".bat",".cmd",".vbs",".js",".msi",".lnk"}.Contains(ext);}
  void ConfigureFiles(){
   if(!cfg.watchFiles){coverage["filesystem"]="watch disabled by config";return;}
   foreach(string directory in cfg.watchRoots.Distinct(StringComparer.OrdinalIgnoreCase)){
    try{
     if(!Directory.Exists(directory)){coverage["watch:"+directory]="unavailable (service may not see mapped drive)";continue;}
     var w=new FileSystemWatcher(directory){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size,InternalBufferSize=32768};
     w.Created+=(s,e)=>FileEvent("file_created",e.FullPath,null);
     w.Changed+=(s,e)=>FileEvent("file_modified",e.FullPath,null);
     w.Deleted+=(s,e)=>FileEvent("file_deleted",e.FullPath,null);
     w.Renamed+=(s,e)=>FileEvent("file_renamed",e.FullPath,e.OldFullPath);
     w.Error+=(s,e)=>{coverage["watch:"+directory]="buffer overflow or watcher error";Emit("health","file_watch_error","medium",null,Wire.D("root",directory,"detection_gap",true),null);};
     w.EnableRaisingEvents=true;files.Add(w);coverage["watch:"+directory]="metadata only; attribution unavailable; VirtioFS notifications unverified";
    }catch(Exception ex){coverage["watch:"+directory]="unavailable: "+Wire.Limit(ex.Message,150);}
   }
  }
  void FileEvent(string kind,string path,string old){
   if(stopping||IsOwn(path))return;
   bool executable=IsExecutable(path), sensitive=PathMetadata(path)=="[sensitive credential-store path redacted]";
   if(mode=="gaming"&&!executable&&!sensitive)return;
   lock(fsGate){if((DateTime.UtcNow-fsWindow).TotalSeconds>=10){fsCount=0;fsWindow=DateTime.UtcNow;}if(++fsCount>cfg.fileEventsPerWindow&&!executable){Interlocked.Increment(ref dropped);if(fsCount==cfg.fileEventsPerWindow+1)Emit("health","file_event_rate_limited","medium",null,Wire.D("per_10_seconds",cfg.fileEventsPerWindow,"note","low-priority file events suppressed"),null);return;}}
   Emit("filesystem",kind,executable||sensitive?"medium":"info",null,Wire.D("path",PathMetadata(path),"old_path",PathMetadata(old),"attribution","unavailable","sensitive_metadata_only",sensitive),null);
  }
  IDictionary<string,string> lastSettings;
  void SnapshotSettings(bool first){
   var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   string[] paths={@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",@"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce",@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System",@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters",@"SOFTWARE\Policies\Microsoft\Windows Defender",@"SOFTWARE\Policies\Microsoft\WindowsFirewall",@"SYSTEM\CurrentControlSet\Control\Terminal Server"};
   foreach(string key in paths)try{using(var r=Registry.LocalMachine.OpenSubKey(key)){if(r!=null)foreach(string n in r.GetValueNames()){object value=r.GetValue(n);if(value==null)continue;
    // compare fingerprints only; never retain registry contents or command strings.
    string raw=value is string[]?String.Join("\n",(string[])value):Convert.ToString(value);
    using(var sha=SHA256.Create())values[key+"|"+n]=BitConverter.ToString(sha.ComputeHash(Wire.Utf8.GetBytes(raw))).Replace("-","");
   }}}catch{coverage["registry_snapshot"]="partial permissions";}
   if(!first&&lastSettings!=null)foreach(string k in values.Keys.Union(lastSettings.Keys)){string a,b;values.TryGetValue(k,out a);lastSettings.TryGetValue(k,out b);if(a!=b)Emit("registry","selected_setting_changed","medium",null,Wire.D("key_or_value",k,"old_value",null,"new_value",null,"change",a==null?"removed":b==null?"added":"modified"),null);}
   lastSettings=values;if(!coverage.ContainsKey("registry_snapshot"))coverage["registry_snapshot"]="selected HKLM value fingerprints; HKCU not covered by service snapshot";
  }
  [StructLayout(LayoutKind.Sequential)]struct IO {public ulong ReadOperationCount,WriteOperationCount,OtherOperationCount,ReadTransferCount,WriteTransferCount,OtherTransferCount;}
  [DllImport("kernel32.dll",SetLastError=true)]static extern bool GetProcessIoCounters(IntPtr process,out IO io);
  void SnapshotPerformance(){
   List<int> ids;lock(processGate)ids=procs.Where(x=>Match(Wire.Get(x.Value,"name"))).Select(x=>x.Key).Take(50).ToList();
   if(!ids.Contains(Process.GetCurrentProcess().Id))ids.Add(Process.GetCurrentProcess().Id);
   foreach(int id in ids)try{using(var p=Process.GetProcessById(id)){
    var now=DateTime.UtcNow;TimeSpan total=p.TotalProcessorTime;double? usage=null;Tuple<DateTime,TimeSpan> prev;lock(processGate){if(cpu.TryGetValue(id,out prev)&&(now-prev.Item1).TotalSeconds>0)usage=Math.Max(0,Math.Min(100,100*(total-prev.Item2).TotalSeconds/(now-prev.Item1).TotalSeconds/Environment.ProcessorCount));cpu[id]=Tuple.Create(now,total);}
    IO io;bool ioOk=GetProcessIoCounters(p.Handle,out io);var a=Wire.D("cpu_pct_machine",usage,"working_set_bytes",p.WorkingSet64,"private_bytes",p.PrivateMemorySize64,"disk_read_bytes_total",ioOk?(object)io.ReadTransferCount:null,"disk_write_bytes_total",ioOk?(object)io.WriteTransferCount:null,"gpu_pct",null,"dedicated_vram_bytes",null,"fps",null,"frame_time_ms",null,"io_note","process I/O transfer counters include non-disk I/O","monitor_overhead_sample",id==Process.GetCurrentProcess().Id);
    Emit("performance","process_sample","info",ProcessInfo(p.ProcessName+".exe",id,null,null,null,null,null),a,null);
   }}catch{}
  }
  public void Stop(){
   if(stopping)return;Emit("session","session_ended","info",null,SessionDetails("service_stop"),null);Emit("health","monitor_stopping","medium",null,Wire.D("reason","local service stop"),null);
   stopping=true;foreach(var w in watchers)try{w.Dispose();}catch{}foreach(var f in files)try{f.Dispose();}catch{}foreach(var w in wmi)try{w.Stop();w.Dispose();}catch{}
   if(writer!=null)writer.Join(5000);if(heartbeat!=null)heartbeat.Join(2000);if(sender!=null)sender.Join(1000);
   // A stalled device write is on a background thread; do not block service shutdown forever.
   try{WriteStatus();}catch{}
  }
  public void Dispose(){Stop();if(writer==null||!writer.IsAlive){log.Dispose();}if((writer==null||!writer.IsAlive)&&(sender==null||!sender.IsAlive))store.Dispose();}
 }
}

using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GtaMonitor {
 static class Wire {
  public const string Protocol="GTA-MONITOR";
  public const int Version=1, MaxBytes=65535;
  public static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
  public static JavaScriptSerializer J {get{return new JavaScriptSerializer {MaxJsonLength=1048576,RecursionLimit=40};}}
  public static string Utc(){return DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'",CultureInfo.InvariantCulture);}
  public static Dictionary<string,object> D(params object[] xs){var d=new Dictionary<string,object>();for(int i=0;i+1<xs.Length;i+=2)d.Add((string)xs[i],xs[i+1]);return d;}
  public static string Get(Dictionary<string,object> d,string k){object v;return d!=null&&d.TryGetValue(k,out v)&&v!=null?Convert.ToString(v,CultureInfo.InvariantCulture):null;}
  public static string Limit(string s,int max){return s==null?null:(s.Length<=max?s:s.Substring(0,max)+" [truncated]");}
  public static string Encode(Dictionary<string,object> record) {
   string s=J.Serialize(record);
   if(Utf8.GetByteCount(s)>=MaxBytes){
    record["details"]=D("truncated",true,"reason","record larger than 64 KiB","original_event_type",Get(record,"event_type"));
    s=J.Serialize(record);
   }
   if(Utf8.GetByteCount(s)>=MaxBytes)throw new InvalidDataException("Event record still exceeds wire limit.");
   return s;
  }
  public static Dictionary<string,object> Process(string name,int? pid,int? ppid,string guid,string path,string hash,string publisher) {
   return D("name",Limit(name,512),"pid",pid,"parent_pid",ppid,"process_guid",guid,"path",Limit(path,4096),"sha256",hash,"publisher",Limit(publisher,2048));
  }
  public static Dictionary<string,object> Event(string session,long seq,string category,string type,string severity,Dictionary<string,object> process,Dictionary<string,object> details,string mode,string time){
   return D("protocol",Protocol,"version",Version,"event_id",Guid.NewGuid().ToString(),"session_id",session,"sequence",seq,"timestamp_utc",time??Utc(),"source","windows","category",category,"event_type",type,"severity",severity,"process",process??Process(null,null,null,null,null,null,null),"details",details??D(),"mode",mode);
  }
  public static void AtomicText(string file,string value) {
   string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
   File.WriteAllText(tmp,value,Utf8);
   if(File.Exists(file))File.Replace(tmp,file,null,true);else File.Move(tmp,file);
  }
 }
 // SQLite is provided by Windows 10/11. Only SQLite calls; no runtime downloads.
 sealed class Store : IDisposable {
  const string DLL="winsqlite3.dll";
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_open_v2(byte[] name,out IntPtr db,int flags,IntPtr vfs);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_close(IntPtr db);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_busy_timeout(IntPtr db,int ms);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_prepare_v2(IntPtr db,byte[] sql,int bytes,out IntPtr stmt,IntPtr tail);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_int64(IntPtr stmt,int index,long value);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_bind_text(IntPtr stmt,int index,byte[] value,int bytes,IntPtr destructor);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_step(IntPtr stmt);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_finalize(IntPtr stmt);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern long sqlite3_column_int64(IntPtr stmt,int col);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_column_text(IntPtr stmt,int col);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern int sqlite3_column_bytes(IntPtr stmt,int col);
  [DllImport(DLL,CallingConvention=CallingConvention.Cdecl)]static extern IntPtr sqlite3_errmsg(IntPtr db);
  IntPtr db; readonly object gate=new object();
  static byte[] Z(string s){return Encoding.UTF8.GetBytes(s+"\0");}
  static string Text(IntPtr p,int n){if(p==IntPtr.Zero)return null;byte[] b=new byte[n];Marshal.Copy(p,b,0,n);return Encoding.UTF8.GetString(b);}
  string Error(){var p=sqlite3_errmsg(db);int n=0;while(Marshal.ReadByte(p,n)!=0)n++;return Text(p,n);}
  void Check(int rc){if(rc!=0)throw new IOException("SQLite: "+Error()+" ("+rc+")");}
  public Store(string path,bool readOnly){
   int rc=sqlite3_open_v2(Z(path),out db,readOnly?1:6,IntPtr.Zero);
   if(rc!=0)throw new IOException("Unable to open SQLite ("+rc+").");
   Check(sqlite3_busy_timeout(db,5000));
   if(!readOnly){
    Exec("PRAGMA journal_mode=WAL");Exec("PRAGMA synchronous=FULL");
    Exec("CREATE TABLE IF NOT EXISTS events(sequence INTEGER PRIMARY KEY, event_id TEXT NOT NULL UNIQUE, session_id TEXT NOT NULL, timestamp TEXT NOT NULL, severity TEXT NOT NULL, category TEXT NOT NULL, json TEXT NOT NULL)");
    Exec("CREATE INDEX IF NOT EXISTS session_sequence ON events(session_id,sequence)");
    Exec("CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY,value TEXT NOT NULL)");
   }
  }
  IntPtr Prepare(string sql){IntPtr s;byte[] b=Z(sql);Check(sqlite3_prepare_v2(db,b,b.Length,out s,IntPtr.Zero));return s;}
  void Bind(IntPtr s,int n,object o){if(o is long||o is int)Check(sqlite3_bind_int64(s,n,Convert.ToInt64(o)));else {byte[] b=Z(Convert.ToString(o));Check(sqlite3_bind_text(s,n,b,b.Length-1,new IntPtr(-1)));}}
  public void Exec(string sql,params object[] args){
   lock(gate){IntPtr s=Prepare(sql);try{for(int i=0;i<args.Length;i++)Bind(s,i+1,args[i]);int rc;do{rc=sqlite3_step(s);}while(rc==100);if(rc!=101)throw new IOException("SQLite step: "+Error());}finally{sqlite3_finalize(s);}}
  }
  public long Number(string sql,params object[] args){lock(gate){IntPtr s=Prepare(sql);try{for(int i=0;i<args.Length;i++)Bind(s,i+1,args[i]);int rc=sqlite3_step(s);if(rc!=100)throw new IOException("SQLite query: "+Error());return sqlite3_column_int64(s,0);}finally{sqlite3_finalize(s);}}}
  public List<KeyValuePair<long,string>> ReadAfter(long seq,int limit){lock(gate){var list=new List<KeyValuePair<long,string>>();IntPtr s=Prepare("SELECT sequence,json FROM events WHERE sequence>? ORDER BY sequence LIMIT ?");try{Bind(s,1,seq);Bind(s,2,limit);int rc;while((rc=sqlite3_step(s))==100)list.Add(new KeyValuePair<long,string>(sqlite3_column_int64(s,0),Text(sqlite3_column_text(s,1),sqlite3_column_bytes(s,1))));if(rc!=101)throw new IOException("SQLite read failed.");return list;}finally{sqlite3_finalize(s);}}}
  public string Meta(string key){lock(gate){IntPtr s=Prepare("SELECT value FROM meta WHERE key=?");try{Bind(s,1,key);return sqlite3_step(s)==100?Text(sqlite3_column_text(s,0),sqlite3_column_bytes(s,0)):null;}finally{sqlite3_finalize(s);}}}
  public void PutMeta(string key,string val){Exec("INSERT OR REPLACE INTO meta(key,value) VALUES(?,?)",key,val);}
  public void Add(long seq,Dictionary<string,object> d,string json){Exec("INSERT INTO events VALUES(?,?,?,?,?,?,?)",seq,Wire.Get(d,"event_id"),Wire.Get(d,"session_id"),Wire.Get(d,"timestamp_utc"),Wire.Get(d,"severity"),Wire.Get(d,"category"),json);}
  public void Dispose(){lock(gate){if(db!=IntPtr.Zero){sqlite3_close(db);db=IntPtr.Zero;}}}
 }
 interface ITransport : IDisposable { void Connect(); void Send(byte[] frame); string Name{get;} }
 // No incoming commands. Serial writes run outside collection and SQLite threads.
 sealed class SerialTransport : ITransport {
  readonly string device; SafeFileHandle handle;
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr sec,uint disposition,uint flags,IntPtr template);
  [DllImport("kernel32.dll",SetLastError=true)] static extern bool WriteFile(SafeFileHandle h,byte[] bytes,uint count,out uint written,IntPtr overlapped);
  public SerialTransport(string path){device=path;}
  public string Name{get{return "virtio";}}
  public void Connect(){handle=CreateFile(device,0x40000000,0,IntPtr.Zero,3,0,IntPtr.Zero);if(handle.IsInvalid){int err=Marshal.GetLastWin32Error();handle.Dispose();handle=null;throw new IOException("VirtIO open failed: Win32 "+err);}}
  public void Send(byte[] bytes){uint n;if(handle==null||handle.IsInvalid||!WriteFile(handle,bytes,(uint)bytes.Length,out n,IntPtr.Zero)||n!=bytes.Length)throw new IOException("Serial frame not fully written: Win32 "+Marshal.GetLastWin32Error());}
  public void Dispose(){if(handle!=null){handle.Dispose();handle=null;}}
 }
 sealed class FileTransport : ITransport {
  readonly string path; FileStream stream;
  public FileTransport(string p){path=p;} public string Name{get{return "file";}}
  public void Connect(){stream=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.Read);}
  public void Send(byte[] frame){stream.Write(frame,0,frame.Length);stream.Flush(true);}
  public void Dispose(){if(stream!=null){stream.Dispose();stream=null;}}
 }
 sealed class RotatingLog : IDisposable {
  readonly string path; FileStream file; int index=0; const long Max=16L*1024*1024;
  public RotatingLog(string dir){path=dir;Directory.CreateDirectory(dir);}
  public void Append(string json){byte[] b=Wire.Utf8.GetBytes(json+"\n");if(file==null||file.Length+b.Length>Max){if(file!=null)file.Dispose();string name="events-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+(++index).ToString("D4")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".ndjson";file=new FileStream(Path.Combine(path,name),FileMode.CreateNew,FileAccess.Write,FileShare.Read);}file.Write(b,0,b.Length);file.Flush(false);}
  public void Dispose(){if(file!=null){file.Dispose();file=null;}}
 }
}

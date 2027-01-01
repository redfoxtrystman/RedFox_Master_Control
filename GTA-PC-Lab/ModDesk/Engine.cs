using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace RedFox {
 public class Runner {
  public string FilePath,Label,Version,Target;
  public bool Launcher;
  public override string ToString(){return Label+"   "+Version+"   ·   "+FilePath;}
 }
 public class Entry {public string Relative,Hash; public int Index;}
 public class Package {
  public string Id,Name,RunnerPath,Target,Source,Digest,State;
  public List<Entry> Entries=new List<Entry>();
 }
 public static class Lab {
  public static string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RedFox-PC-Lab","ModDesk");
  public static string Local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
  public static JavaScriptSerializer Json=new JavaScriptSerializer();
  public static string[] Names={"americaslauncher","larp","larpcity","larp-city","vodka","vodka-continued","vodkacontinued","victory","darner"};
  public static void Require(bool b,string m){if(!b)throw new IOException(m);}
  public static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
  public static string Hash(Stream s){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","").ToLowerInvariant();}
  public static string Hash(string p){using(var f=File.OpenRead(p))return Hash(f);}
  public static void NoLinks(string p){
   for(string s=Path.GetFullPath(p);s!=null;s=Path.GetDirectoryName(s)){
    try{Require((File.GetAttributes(s)&FileAttributes.ReparsePoint)==0,"Linked folder or file refused: "+s);}
    catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
   }
  }
  public static Runner Detect(string path){
   string n=Path.GetFileNameWithoutExtension(path).ToLowerInvariant(),d=Path.GetDirectoryName(path);
   if(!Names.Contains(n)||!Same(Path.GetExtension(path),".exe"))return null;
   string ver=null;try{ver=FileVersionInfo.GetVersionInfo(path).FileVersion;}catch{}
   string label=n=="americaslauncher"?"AmericasLauncher":n.StartsWith("larp")?"LARP City / larp":n.StartsWith("vodka")&&n!="vodka"?"Vodka-Continued":Path.GetFileNameWithoutExtension(path);
   if(n.StartsWith("larp")&&Same(Path.GetFileName(d),"bin"))d=Path.GetDirectoryName(d)??d;
   if(n=="victory"||n=="darner")d=Path.Combine(Local,n);
   return new Runner{FilePath=path,Label=label,Version=String.IsNullOrWhiteSpace(ver)?"version unknown":ver,Target=Path.Combine(d,"mods"),Launcher=n=="americaslauncher"};
  }
  public static IEnumerable<string> DefaultRoots(){
   foreach(string p in new[]{Local,Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Path.Combine(Local,"Programs")}){
    if(String.IsNullOrEmpty(p)||!Directory.Exists(p))continue;
    string[] dirs;try{dirs=Directory.GetDirectories(p);}catch{continue;}
    foreach(string dir in dirs)if(Regex.IsMatch(Path.GetFileName(dir),@"americas|larp|vodka|victory|darner|gta[ _-]?(6|vi)",RegexOptions.IgnoreCase))yield return dir;
   }
  }
  public static List<Runner> Scan(IEnumerable<string> roots,out int skipped){
   var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var result=new List<Runner>();skipped=0;
   var queue=new Queue<Tuple<string,int>>(roots.Select(x=>Tuple.Create(x,0)));
   while(queue.Count>0){
    if(seen.Count>=4000){skipped+=queue.Count;break;}
    var x=queue.Dequeue();string dir=x.Item1;if(!seen.Add(dir))continue;
    try{NoLinks(dir);foreach(var f in Directory.GetFiles(dir,"*.exe")){var r=Detect(f);if(r!=null)result.Add(r);}
     if(x.Item2<7)foreach(var sub in Directory.GetDirectories(dir))if(!Regex.IsMatch(Path.GetFileName(sub),@"^(mods|cache|node_modules|saves|shadercache|logs|game|backups)$",RegexOptions.IgnoreCase))queue.Enqueue(Tuple.Create(sub,x.Item2+1));
    }catch{skipped++;}
   }return result.OrderBy(r=>r.Launcher).ThenBy(r=>r.Label).ToList();
  }
  public static string Clean(string name){
   name=name.Replace('/','\\');Require(name.Length>0&&name.Length<215&&!Path.IsPathRooted(name),"Invalid package path");
   foreach(string t in name.Split('\\'))Require(t.Length>0&&t.TrimEnd(' ','.')==t&&t.IndexOfAny(Path.GetInvalidFileNameChars())<0&&!Regex.IsMatch(t,@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)",RegexOptions.IgnoreCase),"Unsafe path: "+name);
   return name;
  }
  public static string Dest(Package m,Entry e){
   string dst=Path.Combine(m.Target,Clean(e.Relative));NoLinks(dst);return dst;
  }
  public static void CheckRoot(Package m){
   Require(File.Exists(m.RunnerPath)&&Detect(m.RunnerPath)!=null&&!Detect(m.RunnerPath).Launcher,"Runner missing or unsupported.");
   NoLinks(m.RunnerPath);NoLinks(m.Target);NoLinks(Home);
   Require(Same(Path.GetFileName(m.Target),"mods")&&Path.GetFullPath(m.Target)==m.Target&&!m.Target.StartsWith(@"\\")&&!m.Target.StartsWith(@"Z:\",StringComparison.OrdinalIgnoreCase)&&!m.Target.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows)+"\\",StringComparison.OrdinalIgnoreCase),"Choose a local runner mods folder outside Windows and Z:.");
   Require(Directory.Exists(Path.GetDirectoryName(m.Target)),"Parent folder missing.");
   Require(Regex.IsMatch(m.Id,"^[0-9a-f]{32}$"),"Invalid package ID.");
  }
  public static Package Plan(Runner r,string file){
   var m=new Package{Id=Guid.NewGuid().ToString("N"),Name=Path.GetFileName(file),RunnerPath=r.FilePath,Target=r.Target,Source=file,Digest=Hash(file),State="Planned"};
   CheckRoot(m);var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   if(Same(Path.GetExtension(file),".zip")){
    using(var z=ZipFile.OpenRead(file)){
     Require(z.Entries.Count<=1500,"Too many entries.");long total=0;
     for(int i=0;i<z.Entries.Count;i++){
      var a=z.Entries[i];if(a.Name=="")continue;string name=Clean(a.FullName);
      Require(a.Length<=128*1024*1024&&(total+=a.Length)<=256*1024*1024,"Package exceeds size limit.");
      if(Regex.IsMatch(name,@"(^|\\)(readme|license|changelog|install)(\.[^\\]+)?$",RegexOptions.IgnoreCase)&&Regex.IsMatch(name,@"\.(txt|md|rtf)$",RegexOptions.IgnoreCase))continue;
      m.Entries.Add(new Entry{Relative=name,Index=i});
     }
    }
   }else m.Entries.Add(new Entry{Relative=Clean(m.Name),Index=-1});
   Require(m.Entries.Any(e=>Regex.IsMatch(e.Relative,@"\.(asi|dll)$",RegexOptions.IgnoreCase)),"Only ZIP packages with DLL/ASI plugins or loose DLL/ASI files are supported.");
   if(m.Entries.All(e=>e.Relative.StartsWith("mods\\",StringComparison.OrdinalIgnoreCase)))foreach(var e in m.Entries)e.Relative=e.Relative.Substring(5);
   Require(m.Entries.Any(e=>!e.Relative.Contains("\\")&&Regex.IsMatch(e.Relative,@"\.(dll|asi)$",RegexOptions.IgnoreCase)),"Nested plugin layout. Review the mod author's instructions. No path was guessed.");
   foreach(var e in m.Entries){
    Require(Regex.IsMatch(e.Relative,@"\.(dll|asi|json|ini|toml|xml|cfg|txt|dat|png|jpg|ttf|yml|yaml|bin|lua)$",RegexOptions.IgnoreCase)&&!e.Relative.StartsWith("mods\\",StringComparison.OrdinalIgnoreCase),"Unsupported file or mixed layout: "+e.Relative);
    Require(names.Add(e.Relative),"Duplicate entry: "+e.Relative);
    string d=Dest(m,e);Require(!File.Exists(d)&&!Directory.Exists(d),"Existing file conflict. Nothing overwritten.\n"+d);
   }return m;
  }
  public static string Folder(Package m){return Path.Combine(Home,"packages",m.Id);}
  public static void Save(Package m){
   string path=Path.Combine(Folder(m),"manifest.json"),tmp=Path.Combine(Folder(m),Path.GetRandomFileName());File.WriteAllText(tmp,Json.Serialize(m));
   if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
  }
  public static List<Package> Packages(){
   string root=Path.Combine(Home,"packages");var list=new List<Package>();if(!Directory.Exists(root))return list;
   NoLinks(root);foreach(var d in Directory.GetDirectories(root)){string p=Path.Combine(d,"manifest.json");NoLinks(p);if(File.Exists(p)){var m=Json.Deserialize<Package>(File.ReadAllText(p));Require(Same(m.Id,Path.GetFileName(d)),"Mismatched manifest.");list.Add(m);}}return list;
  }
  public static string Backup(Package m,Entry e){string p=Path.Combine(Folder(m),e.Index+".payload");NoLinks(p);return p;}
  public static void Stage(Package m){
   CheckRoot(m);Require(!Directory.Exists(Folder(m)),"Package already staged.");Directory.CreateDirectory(Folder(m));
   using(var f=File.OpenRead(m.Source)){
    Require(Hash(f)==m.Digest,"Package changed after review.");f.Position=0;
    using(var zip=m.Entries[0].Index<0?null:new ZipArchive(f,ZipArchiveMode.Read,true)){
     foreach(var e in m.Entries){
      string p=Backup(m,e);using(var o=new FileStream(p,FileMode.CreateNew,FileAccess.Write)){
       if(zip==null)f.CopyTo(o);else using(var s=zip.Entries[e.Index].Open()){
        byte[] buf=new byte[65536];int n;while((n=s.Read(buf,0,buf.Length))>0){Require(o.Length+n<=zip.Entries[e.Index].Length,"Size mismatch.");o.Write(buf,0,n);}
       }
      }e.Hash=Hash(p);
     }
    }
   }m.State="Disabled";Save(m);
  }
  public static string Status(Package m){
   foreach(var e in m.Entries){string p=Dest(m,e);if(!File.Exists(Backup(m,e))||Hash(Backup(m,e))!=e.Hash)return "Backup changed";
    if(m.State=="Enabled"&&(!File.Exists(p)||Hash(p)!=e.Hash))return "Changed or missing";
    if(m.State=="Disabled"&&(File.Exists(p)||Directory.Exists(p)))return "Target occupied";
   }return m.State;
  }
  public static void Toggle(Package m,bool enable){
   CheckRoot(m);Require(m.State==(enable?"Disabled":"Enabled")&&Status(m)==m.State,"State or files changed. Verify the package before proceeding.");
   Require(Process.GetProcessesByName(Path.GetFileNameWithoutExtension(m.RunnerPath)).Length==0,"Close the runner before changing mods.");
   var done=new List<Entry>();string original=m.State;m.State="Pending review";Save(m);
   try{
    foreach(var e in m.Entries){string d=Dest(m,e),b=Backup(m,e);
     if(enable){Directory.CreateDirectory(Path.GetDirectoryName(d));NoLinks(d);File.Copy(b,d,false);done.Add(e);Require(Hash(d)==e.Hash,"Copy verification failed.");}
     else{Require(Hash(d)==e.Hash&&Hash(b)==e.Hash,"Changed file. Disable stopped.");File.Delete(d);done.Add(e);}
    }m.State=enable?"Enabled":"Disabled";Save(m);
   }catch{
    m.State="Pending review";foreach(var e in done.AsEnumerable().Reverse())try{var d=Dest(m,e);if(enable){if(File.Exists(d)&&Hash(d)==e.Hash)File.Delete(d);}else File.Copy(Backup(m,e),d,false);}catch{}
    m.State=original;try{if(Status(m)!=original)m.State="Pending review";Save(m);}catch{}throw;
   }
  }
 }
}


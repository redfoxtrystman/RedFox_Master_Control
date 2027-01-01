using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using RedFox;
class Tests {
 static void Check(bool ok,string test){if(!ok)throw new Exception(test);Console.WriteLine("PASS "+test);}
 static void Refused(Action action,string test){try{action();}catch(IOException){Check(true,test);return;}throw new Exception(test);}
 static void Main(){
  var root=Path.Combine(Environment.CurrentDirectory,"test-"+Guid.NewGuid().ToString("N").Substring(0,10));Directory.CreateDirectory(root);
  Lab.Home=Path.Combine(root,"store");Lab.Local=root;
  foreach(string f in new[]{@"AmericasLauncher.exe",@"r1\bin\larp.exe",@"r2\vodka-continued.exe",@"unrelated.exe"}){var path=Path.Combine(root,f);Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,"synthetic");}
  int skipped;var runners=Lab.Scan(new[]{root,root},out skipped);Check(runners.Count==3&&runners.Count(r=>r.Launcher)==1,"launcher and two runners, no duplicates");
  Runner a=runners.First(r=>r.Label.StartsWith("LARP")),b=runners.First(r=>r.Label.StartsWith("Vodka"));
  Check(a.Target==Path.Combine(root,@"r1\mods")&&b.Target==Path.Combine(root,@"r2\mods"),"separate destinations");
  var zip=Path.Combine(root,"sample.zip");using(var z=ZipFile.Open(zip,ZipArchiveMode.Create))foreach(string n in new[]{"mods/sample.asi","mods/sample/settings.ini","README.md"})using(var w=new StreamWriter(z.CreateEntry(n).Open()))w.Write("fixture");
  var m=Lab.Plan(a,zip);Check(!Directory.Exists(a.Target)&&!Directory.Exists(Lab.Home)&&m.Entries.Count==2,"read-only preview, wrapper removed");
  Lab.Stage(m);Lab.Toggle(m,true);Check(Lab.Status(m)=="Enabled"&&!Directory.Exists(b.Target),"install isolated to selected runner");
  Refused(()=>Lab.Plan(a,zip),"existing files protected");
  Lab.Toggle(m,false);Check(Lab.Status(m)=="Disabled","disable");m=Lab.Packages().Single();Lab.Toggle(m,true);Check(Lab.Status(m)=="Enabled","manifest reload and enable");
  File.WriteAllText(Lab.Dest(m,m.Entries[0]),"edited");Refused(()=>Lab.Toggle(m,false),"changed file protected");
  foreach(string name in new[]{@"..\escape.dll","C:\\escape.dll","NUL.dll","x:bad.dll"})Refused(()=>Lab.Clean(name),"path refused "+name);
  Refused(()=>Lab.Plan(runners.First(r=>r.Launcher),zip),"launcher excluded");
  var x=Lab.Plan(b,zip);File.AppendAllText(zip,"changed");Refused(()=>Lab.Stage(x),"source changed after preview");
 }
}


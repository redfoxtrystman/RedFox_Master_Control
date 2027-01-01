using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GtaMonitor {
 static class Integrity {
  static string Boundary(string root){return Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;}
  static string Rel(string root,string path){string r=Boundary(root),p=Path.GetFullPath(path);if(!p.StartsWith(r,StringComparison.OrdinalIgnoreCase))throw new IOException("Path outside root.");return p.Substring(r.Length).Replace('\\','/');}
  static string Sha(string path){using(var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
  public static Dictionary<string,string> Read(string path,string stripPrefix){
   var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);int n=0;
   foreach(string line in File.ReadLines(path)){n++;if(String.IsNullOrWhiteSpace(line))continue;var m=Regex.Match(line,@"^([a-fA-F0-9]{64}) [ *](.+)$");if(!m.Success)throw new IOException("Invalid sha256sum line "+n+". Escaped names require manual conversion.");
    string name=m.Groups[2].Value.Replace('\\','/');if(!String.IsNullOrEmpty(stripPrefix)){string pre=stripPrefix.Replace('\\','/').TrimEnd('/')+"/";if(!name.StartsWith(pre,StringComparison.Ordinal))throw new IOException("Line "+n+" does not match --strip-prefix.");name=name.Substring(pre.Length);}
    if(name.StartsWith("./",StringComparison.Ordinal))name=name.Substring(2);
    if(String.IsNullOrEmpty(name)||name.StartsWith("/")||name.Contains(":")||name.Split('/').Any(p=>p==".."||p=="."||p==""))throw new IOException("Unsafe baseline path on line "+n+".");
    if(map.ContainsKey(name))throw new IOException("Duplicate path: "+name);map[name]=m.Groups[1].Value.ToLowerInvariant();
   }return map;
  }
  public static Dictionary<string,string> Scan(string root,List<string> errors){
   if(!Directory.Exists(root))throw new DirectoryNotFoundException(root);
   var stack=new Stack<string>();stack.Push(Path.GetFullPath(root));var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);int done=0;
   while(stack.Count>0){string dir=stack.Pop();try{if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0){errors.Add("Skipped reparse directory: "+dir);continue;}
    foreach(string sub in Directory.GetDirectories(dir))stack.Push(sub);
    foreach(string f in Directory.GetFiles(dir))try{if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0){errors.Add("Skipped reparse file: "+f);continue;}map[Rel(root,f)]=Sha(f);if(++done%100==0)Console.WriteLine("Hashed "+done+" files");}catch(Exception e){errors.Add("Unreadable file: "+f+" | "+e.Message);}
   }catch(Exception e){errors.Add("Unreadable directory: "+dir+" | "+e.Message);}}
   return map;
  }
  static void OutputOutside(string root,string output){if(Path.GetFullPath(output).StartsWith(Boundary(root),StringComparison.OrdinalIgnoreCase))throw new IOException("Output must be outside scanned root.");if(File.Exists(output))throw new IOException("Output already exists. Baselines and reports are never overwritten.");}
  public static int Create(string root,string output){
   OutputOutside(root,output);var err=new List<string>();var d=Scan(root,err);if(err.Count>0){foreach(string s in err.Take(30))Console.Error.WriteLine(s);Console.Error.WriteLine("Incomplete scan: baseline NOT created.");return 2;}
   using(var w=new StreamWriter(new FileStream(output,FileMode.CreateNew,FileAccess.Write),Wire.Utf8)){foreach(var e in d.OrderBy(x=>x.Key,StringComparer.OrdinalIgnoreCase)){if(e.Key.IndexOfAny(new[]{'\r','\n'})>=0)throw new IOException("Unsupported file name.");w.WriteLine(e.Value+"  "+e.Key);}}
   Console.WriteLine("Baseline created: "+d.Count+" files. Retain an independent trusted copy.");return 0;
  }
  public static int Compare(string root,string baseline,string output,string prefix){
   OutputOutside(root,output);var trusted=Read(baseline,prefix);var errors=new List<string>();var actual=Scan(root,errors);int added=0,modified=0,deleted=0,unknown=0;
   using(var w=new StreamWriter(new FileStream(output,FileMode.CreateNew,FileAccess.Write),Wire.Utf8)){
    w.WriteLine("change,path,baseline_sha256,current_sha256");
    foreach(string name in trusted.Keys.Union(actual.Keys,StringComparer.OrdinalIgnoreCase).OrderBy(s=>s,StringComparer.OrdinalIgnoreCase)){
     string a,b;trusted.TryGetValue(name,out a);actual.TryGetValue(name,out b);if(a==b)continue;string type=a==null?"ADDED":b==null?(errors.Count==0?"DELETED":"MISSING_UNVERIFIED"):"MODIFIED";
     if(type=="ADDED")added++;else if(type=="DELETED")deleted++;else if(type=="MODIFIED")modified++;else unknown++;
     w.WriteLine(type+","+Csv(name)+","+Csv(a)+","+Csv(b));}
    foreach(string error in errors)w.WriteLine("SCAN_ERROR,"+Csv(error)+",,");
   }
   Console.WriteLine("Added "+added+"; modified "+modified+"; deleted "+deleted+"; missing unverified "+unknown+"; scan errors "+errors.Count+". Trusted baseline unchanged.");return errors.Count>0?2:0;
  }
  public static string Csv(string s){return "\""+(s??"").Replace("\"","\"\"")+"\"";}
 }
}

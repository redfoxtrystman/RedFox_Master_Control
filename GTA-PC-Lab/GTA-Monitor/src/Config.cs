using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace GtaMonitor {
 public class Config {
  public string mode="idle", transport="file", serialDevice=@"\\.\Global\org.gta.monitor.0";
  public string[] processNames={"gta","larp","vodka","americaslauncher","vice","savegarage","6mods"};
  public string[] watchRoots={@"Z:\",@"C:\Users",@"C:\ProgramData",@"C:\Windows\Temp",@"C:\Windows\System32",@"C:\Windows\SysWOW64"};
  public string[] gameRoots={@"Z:\"};
  public string[] approvedRoots=new string[0];
  public bool watchFiles=true, enableGpuCounters=false;
  public int gamingPerformanceSeconds=30, detailedPerformanceSeconds=15, fileEventsPerWindow=500;
  public string runner="", runnerVersion="", launcherVersion="", notes="", outcome="", sessionRequest="";
  public string[] enabledMods=new string[0], installedHooks=new string[0];
  public Dictionary<string,string> executableHashes=new Dictionary<string,string>();
  public bool autoIdleWhenGameStops=true;
  public static string DefaultDir(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"GTA-Monitor");}
  public static Config Load(string file){if(!File.Exists(file))return new Config();var c=Wire.J.Deserialize<Config>(File.ReadAllText(file));c.Check();return c;}
  public void Check(){if(!new[]{"testing","gaming","editing","idle","full_scan"}.Contains(mode))throw new InvalidDataException("Unrecognized mode.");if(transport!="virtio"&&transport!="file")throw new InvalidDataException("Transport must be virtio or file.");if(serialDevice!=@"\\.\Global\org.gta.monitor.0")throw new InvalidDataException("Only the dedicated GTA-MONITOR VirtIO port is supported.");if(processNames==null||watchRoots==null||gameRoots==null||approvedRoots==null||enabledMods==null||installedHooks==null||executableHashes==null)throw new InvalidDataException("Config arrays cannot be null.");if(watchRoots.Length>32||processNames.Length>64)throw new InvalidDataException("Too many configured roots or processes.");if(gamingPerformanceSeconds<15||detailedPerformanceSeconds<10||fileEventsPerWindow<25||fileEventsPerWindow>5000)throw new InvalidDataException("Performance limits outside supported range.");}
 }
}

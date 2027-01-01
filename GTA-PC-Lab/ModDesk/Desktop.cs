using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Threading;
using System.Text;

namespace RedFox {
 public class Desk:Form {
  static Color bg=Color.FromArgb(16,21,31),slate=Color.FromArgb(32,42,57),mint=Color.FromArgb(103,232,197),ink=Color.FromArgb(234,240,249),muted=Color.FromArgb(172,188,208);
  ComboBox runners=new ComboBox(),targets=new ComboBox();
  ListView grid=new ListView();Label location,summary,notice;Button scan,install;
  List<Runner> found=new List<Runner>();List<string> extra=new List<string>();bool busy;
  Runner Current{get{return runners.SelectedItem as Runner;}}
  string Settings{get{return Path.Combine(Lab.Home,"scan-roots.json");}}
  Label TextLine(string t,int size,Color c){return new Label{Text=t,Dock=DockStyle.Fill,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft,ForeColor=c,Font=new Font("Segoe UI",size,size>=15?FontStyle.Bold:FontStyle.Regular)};}
  FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,Padding=new Padding(0,3,0,0)};}
  Button ActionButton(string t,Action fn,bool main=false){
   var b=new Button{Text=t,AutoSize=true,Height=36,FlatStyle=FlatStyle.Flat,Padding=new Padding(9,0,9,0),BackColor=main?mint:slate,ForeColor=main?bg:ink,Cursor=Cursors.Hand};b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>Run(fn);return b;
  }
  void Run(Action fn){try{fn();}catch(Exception ex){MessageBox.Show(this,ex.Message,"PC Lab • Review required",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
  bool Confirm(string message){return MessageBox.Show(this,message,"Confirm change",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
  public Desk(bool demo=false){
   Text="RedFox   /   GTA PC Lab     •     Mod manager 0.2";BackColor=bg;ForeColor=ink;Font=new Font("Segoe UI",10);MinimumSize=new Size(980,690);Size=new Size(1160,780);StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Dpi;
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(24,17,24,14),ColumnCount=1,RowCount=10};
   layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(layout);
   foreach(int h in new[]{28,52,46,34,41,34,51,0,50,35})layout.RowStyles.Add(new RowStyle(h==0?SizeType.Percent:SizeType.Absolute,h==0?100:h));
   layout.Controls.Add(TextLine("REDFOX    /    GTA PC LAB                                          WINDOWS     •     0.2 ALPHA",10,mint),0,0);
   layout.Controls.Add(TextLine("Mod manager",24,ink),0,1);
   var bar=Bar();layout.Controls.Add(bar,0,2);
   foreach(var cb in new[]{runners,targets}){cb.DropDownStyle=ComboBoxStyle.DropDownList;cb.BackColor=slate;cb.ForeColor=ink;cb.FlatStyle=FlatStyle.Flat;cb.DropDownWidth=870;cb.Margin=new Padding(2,6,8,0);}
   runners.Width=490;bar.Controls.Add(runners);
   scan=ActionButton("Scan runners",Scan);bar.Controls.Add(scan);bar.Controls.Add(ActionButton("Add folder",AddFolder));bar.Controls.Add(ActionButton("Scan locations",Roots));
   location=TextLine("Looking for local installations…",10,muted);layout.Controls.Add(location,0,3);
   var row=Bar();layout.Controls.Add(row,0,4);targets.Width=640;row.Controls.Add(targets);row.Controls.Add(ActionButton("Choose mods folder",ChooseTarget));row.Controls.Add(ActionButton("Open folder",Open));
   summary=TextLine("",10,mint);layout.Controls.Add(summary,0,5);
   var actions=Bar();layout.Controls.Add(actions,0,6);install=ActionButton("Review package",Pick,true);actions.Controls.Add(install);actions.Controls.Add(ActionButton("Enable",()=>Toggle(true)));actions.Controls.Add(ActionButton("Disable",()=>Toggle(false)));actions.Controls.Add(ActionButton("Verify files",Verify));actions.Controls.Add(ActionButton("Report problem",Report));actions.Controls.Add(ActionButton("Refresh",RefreshList));
   grid.Dock=DockStyle.Fill;grid.View=View.Details;grid.FullRowSelect=true;grid.MultiSelect=false;grid.HideSelection=false;grid.BackColor=slate;grid.ForeColor=ink;grid.BorderStyle=BorderStyle.None;grid.HeaderStyle=ColumnHeaderStyle.Nonclickable;
   grid.Columns.Add("Package or file",285);grid.Columns.Add("State",170);grid.Columns.Add("Source",160);grid.Columns.Add("Details",400);
   grid.DoubleClick+=(s,e)=>Run(Verify);layout.Controls.Add(grid,0,7);
   notice=TextLine("Drop a ZIP, DLL or ASI here to preview it. Existing files stay untouched.",11,ink);layout.Controls.Add(notice,0,8);
   layout.Controls.Add(TextLine("Local only    /    Presence on disk does not confirm in-game compatibility. Close the game before applying changes.",10,muted),0,9);
   runners.SelectedIndexChanged+=(s,e)=>Run(SelectRunner);targets.SelectedIndexChanged+=(s,e)=>Run(RefreshList);
   AllowDrop=true;DragEnter+=(s,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};DragDrop+=(s,e)=>Run(()=>{string[] paths=(string[])e.Data.GetData(DataFormats.FileDrop);Lab.Require(paths.Length==1,"Drop one package at a time.");Review(paths[0]);});
   if(!demo)Shown+=(s,e)=>Run(()=>{if(File.Exists(Settings))extra=Lab.Json.Deserialize<List<string>>(File.ReadAllText(Settings));Scan();});
  }
  async void Scan(){
   if(busy)return;busy=true;scan.Enabled=false;install.Enabled=false;location.Text="Scanning local runner folders…";
   try{int skipped=0;var roots=extra.ToArray();found=await Task.Run(()=>Lab.Scan(Lab.DefaultRoots().Concat(roots),out skipped));if(IsDisposed)return;
    Bind();notice.Text=found.Count(r=>!r.Launcher)+" runner(s)   /   "+found.Count(r=>r.Launcher)+" launcher(s)   /   "+skipped+" folders skipped. Drop one ZIP, DLL or ASI for preview.";
   }catch(Exception e){location.Text=e.Message;}finally{busy=false;if(!IsDisposed){scan.Enabled=true;install.Enabled=Current!=null&&!Current.Launcher;}}
  }
  void Bind(){runners.Items.Clear();foreach(var r in found)runners.Items.Add(r);if(found.Count>0)runners.SelectedIndex=0;else SelectRunner();}
  void SelectRunner(){
   targets.Items.Clear();grid.Items.Clear();var r=Current;install.Enabled=r!=null&&!r.Launcher&&!busy;
   location.Text=r==null?"No supported runner found. Add the installation folder inside the Windows system running the game.":r.FilePath;
   if(r==null||r.Launcher){summary.Text=r==null?"Select Add folder to scan a custom location.":"Launcher only. Choose a runner before installing a mod.";return;}
   var choices=new List<string>{r.Target};var n=Path.GetFileNameWithoutExtension(r.FilePath).ToLowerInvariant();
   if(n.StartsWith("larp")||n=="vodka"){var alt=Path.Combine(Lab.Local,n=="vodka"?"VODKA":"larp","mods");if(Directory.Exists(alt))choices.Add(alt);}
   string adjacent=Path.Combine(Path.GetDirectoryName(r.FilePath),"mods");if(Directory.Exists(adjacent))choices.Add(adjacent);
   foreach(var m in Lab.Packages().Where(m=>Lab.Same(m.RunnerPath,r.FilePath)))choices.Add(m.Target);
   foreach(var x in choices.Distinct(StringComparer.OrdinalIgnoreCase))targets.Items.Add(x);
   if(targets.Items.Count==1)targets.SelectedIndex=0;else summary.Text="Multiple destinations found. Select the folder used by this runner.";
  }
  void SaveRoots(){Directory.CreateDirectory(Lab.Home);File.WriteAllText(Settings,Lab.Json.Serialize(extra));}
  void AddFolder(){if(busy)return;using(var f=new FolderBrowserDialog{ShowNewFolderButton=false,Description="Choose a runner or launcher folder to remember and scan."})if(f.ShowDialog()==DialogResult.OK){if(!extra.Contains(f.SelectedPath,StringComparer.OrdinalIgnoreCase))extra.Add(f.SelectedPath);SaveRoots();Scan();}}
  void Roots(){if(extra.Count==0){MessageBox.Show("Automatic search covers matching folders in AppData, Local Programs and Program Files.\nNo additional locations saved.");return;}if(Confirm("Forget all custom scan locations? No runner files will be changed.\n\n"+String.Join("\n",extra))){extra.Clear();SaveRoots();Scan();}}
  void ChooseTarget(){var r=Current;Lab.Require(r!=null&&!r.Launcher,"Choose a runner first.");using(var f=new FolderBrowserDialog{ShowNewFolderButton=false,Description="Choose an existing mods folder for this runner."})if(f.ShowDialog()==DialogResult.OK){Lab.Require(Lab.Same(Path.GetFileName(f.SelectedPath),"mods"),"Select the mods folder itself.");if(!targets.Items.Contains(f.SelectedPath))targets.Items.Add(f.SelectedPath);targets.SelectedItem=f.SelectedPath;}}
  string Target(){Lab.Require(Current!=null&&!Current.Launcher&&targets.SelectedIndex>=0,"Choose a runner and confirm its mods folder.");return targets.Text;}
  void Open(){var p=Target();Lab.Require(Directory.Exists(p),"This candidate directory does not exist yet.");Process.Start("explorer.exe","\""+p+"\"");}
  void RefreshList(){
   grid.Items.Clear();if(targets.SelectedIndex<0)return;string dir=Target();Lab.NoLinks(dir);
   var owned=new HashSet<string>(StringComparer.OrdinalIgnoreCase);int count=0;
   foreach(var m in Lab.Packages().Where(x=>Lab.Same(x.Target,dir))){
    var item=new ListViewItem(new[]{m.Name,m.State,"PC Lab",m.Entries.Count+" files • "+Path.GetFileName(m.RunnerPath)});item.Tag=m;item.ForeColor=m.State=="Enabled"?mint:ink;grid.Items.Add(item);
    if(m.State=="Enabled")foreach(var e in m.Entries)owned.Add(Lab.Dest(m,e));
   }
   if(Directory.Exists(dir))foreach(string f in Directory.EnumerateFileSystemEntries(dir).Take(501)){
    if(++count>500)break;if(owned.Contains(f))continue;bool folder=Directory.Exists(f); string name=Path.GetFileName(f); string note=folder?"Contents may include managed files":"Read-only inventory"; if(!folder&&new[]{".dll",".asi"}.Contains(Path.GetExtension(f).ToLowerInvariant())){note="Plugin candidate"; if(name.IndexOf("vicehook",StringComparison.OrdinalIgnoreCase)>=0)note="ViceHook filename detected"; try{Lab.NoLinks(f);string v=FileVersionInfo.GetVersionInfo(f).FileVersion;if(!String.IsNullOrWhiteSpace(v))note+=" • "+v;}catch{}}
    grid.Items.Add(new ListViewItem(new[]{Path.GetFileName(f),folder?"Folder":"Present","Existing",note}){Tag=f});
   }
   summary.Text=(Directory.Exists(dir)?"Existing folder":"Suggested folder • created only after approval")+"   /   "+grid.Items.Count+" entries"+(count>500?" • first 500 only":"")+(Shared()?"   /   Shared or alternate path • verify target":"   /   Loader compatibility unconfirmed");
  }
  bool Shared(){return !Lab.Same(Target(),Current.Target)||found.Count(x=>!x.Launcher&&Lab.Same(x.Target,Target()))>1;}
  object Selected(){Lab.Require(grid.SelectedItems.Count>0,"Select a package or file first.");return grid.SelectedItems[0].Tag;}
  void Pick(){using(var f=new OpenFileDialog{Filter="Mod packages|*.zip;*.asi;*.dll"})if(f.ShowDialog()==DialogResult.OK)Review(f.FileName);}
  bool Details(string title,string text,string apply=null){
   using(var d=new Form{Text=title,Size=new Size(840,580),StartPosition=FormStartPosition.CenterParent,BackColor=bg,ForeColor=ink,Font=Font,Padding=new Padding(15)}){
    var box=new TextBox{Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,WordWrap=true,ScrollBars=ScrollBars.Vertical,BackColor=slate,ForeColor=ink,Font=new Font("Consolas",11),Text=text.Replace("\r","").Replace("\n","\r\n")};d.Controls.Add(box);
    var bottom=Bar();bottom.Dock=DockStyle.Bottom;bottom.Height=52;d.Controls.Add(bottom);
    var cancel=ActionButton(apply==null?"Close":"Cancel",()=>d.DialogResult=DialogResult.Cancel);d.CancelButton=cancel;bottom.Controls.Add(cancel);
    if(apply!=null)bottom.Controls.Add(ActionButton(apply,()=>d.DialogResult=DialogResult.OK,true));
    bottom.Controls.Add(ActionButton("Copy text",()=>Clipboard.SetText(box.Text)));return d.ShowDialog(this)==DialogResult.OK;
   }
  }
  string Describe(Package m){return m.Name+"\nRunner   "+m.RunnerPath+"\nTarget   "+m.Target+"\nSHA-256  "+m.Digest+"\n\n"+String.Join("\n",m.Entries.Select(e=>e.Relative));}
  void Review(string file){
   Lab.Require(!busy,"Wait for the scan to finish.");string dir=Target();var r=Current;
   var m=Lab.Plan(new Runner{FilePath=r.FilePath,Target=dir},file);
   if(!Details("Review installation","Check the author's loader and version requirements. Plugins can execute code when the runner loads them. This preview checks layout and collisions only.\n"+(Shared()?"Shared or alternate target. Changes may affect other installations.\n":"")+"\n"+Describe(m)+"\n\nClose the game first. Approval stores a local backup and adds these files. No existing files will be replaced.","Install listed files"))return;
   Lab.Stage(m);Lab.Toggle(m,true);RefreshList();notice.Text="Installed "+m.Name+". Verify it in game before marking compatibility.";
  }
  void Toggle(bool on){
   var m=Selected() as Package;Lab.Require(m!=null,"Existing files are inventory only. Only PC Lab packages can be toggled.");
   Lab.Require(Lab.Same(m.RunnerPath,Current.FilePath)&&Lab.Same(m.Target,Target()),"Select the runner which owns this package.");
   if(Details(on?"Enable package":"Disable package",(on?"Restore from the verified local backup.":"Remove matching installed files and retain the backup for re-enabling.")+"\nClose the game first.\n\n"+Describe(m),on?"Enable":"Disable")){Lab.Toggle(m,on);RefreshList();notice.Text=m.Name+" • "+m.State;}
  }
  void Verify(){var x=Selected();var m=x as Package;if(m!=null){Details("Package integrity",Lab.Status(m)+"\n\n"+Describe(m));return;}string f=(string)x;Lab.NoLinks(f);Details("Existing entry",f+(File.Exists(f)?"\nSHA-256  "+Lab.Hash(f):"\nFolder • no files changed."));}
  void Report(){
   var x=Selected();var m=x as Package;string s="Local report for manual review. Nothing has been sent.\n\nRunner: "+Current.Label+" "+Current.Version+"\nPackage: "+(m!=null?m.Name:Path.GetFileName((string)x))+"\nStatus: "+(m!=null?Lab.Status(m):"Existing file or directory")+"\nMod directory exists: "+Directory.Exists(Target())+"\nOther entries:\n"+String.Join("\n",grid.Items.Cast<ListViewItem>().Select(i=>i.Text+" | "+i.SubItems[1].Text))+"\n\nObserved problem: ";
   Details("Review and copy diagnostic report",s);
  }
  public void CheckUI(List<Runner> data){found=data;Bind();Lab.Require(Current!=null&&targets.Items.Count>0&&grid.Columns.Count==4,"UI binding failed");}
  [STAThread]public static int Main(string[] args){
   Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
   if(args.Length==2&&args[0]=="--test-ui"){
    Lab.Home=Path.Combine(args[1],"store");Lab.Local=args[1];int skipped;
    using(var f=new Desk(true)){f.Opacity=0;f.ShowInTaskbar=false;f.Show();Application.DoEvents();f.CheckUI(Lab.Scan(new[]{args[1]},out skipped));using(var b=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(b,new Rectangle(0,0,f.Width,f.Height));b.Save(Path.Combine(args[1],"preview.png"));}}return 0;
   }
   using(var mutex=new Mutex(false,@"Local\RedFoxModDesk02")){
    if(!mutex.WaitOne(0)){MessageBox.Show("PC Lab is already open.");return 1;}
    Application.Run(new Desk());return 0;
   }
  }
 }
}




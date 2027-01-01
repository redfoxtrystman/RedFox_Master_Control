using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace GtaMonitor {
 sealed class Dashboard : Form {
  readonly string root; readonly Label status,detail,counts,footer;readonly DataGridView events, processes;readonly TextBox evidence;readonly ComboBox category,severity;readonly Timer timer;readonly Button refresh;
  static readonly Color BG=Color.FromArgb(15,21,30),PANEL=Color.FromArgb(24,34,47),TEXT=Color.FromArgb(231,240,247),MUTE=Color.FromArgb(165,180,194),GREEN=Color.FromArgb(87,221,163),YELLOW=Color.FromArgb(243,200,96),ORANGE=Color.FromArgb(234,139,78),RED=Color.FromArgb(244,100,111);
  public Dashboard(string data){
   root=data;Text="GTA PC Lab | Windows Monitor";StartPosition=FormStartPosition.CenterScreen;MinimumSize=new Size(980,680);Size=new Size(1250,820);BackColor=BG;ForeColor=TEXT;Font=new Font("Segoe UI",10);
   var head=new Panel{Dock=DockStyle.Top,Height=130,BackColor=PANEL,Padding=new Padding(18,12,18,10)};Controls.Add(head);
   var title=new Label{Text="GTA PC LAB   /   MONITOR",ForeColor=GREEN,Font=new Font("Segoe UI",17,FontStyle.Bold),Dock=DockStyle.Top,Height=34};head.Controls.Add(title);
   status=new Label{Text="Monitoring state unknown",ForeColor=MUTE,Dock=DockStyle.Top,Height=29,Font=new Font("Segoe UI",13,FontStyle.Bold)};head.Controls.Add(status);status.BringToFront();
   detail=new Label{Dock=DockStyle.Top,Height=25,ForeColor=TEXT};head.Controls.Add(detail);detail.BringToFront();
   counts=new Label{Dock=DockStyle.Top,Height=25,ForeColor=MUTE};head.Controls.Add(counts);counts.BringToFront();
   var tabs=new TabControl{Dock=DockStyle.Fill};Controls.Add(tabs);tabs.BringToFront();head.BringToFront();
   var timeline=new TabPage("Timeline & evidence"){BackColor=BG,ForeColor=TEXT};tabs.TabPages.Add(timeline);
   var procTab=new TabPage("Active monitored processes"){BackColor=BG,ForeColor=TEXT};tabs.TabPages.Add(procTab);
   var healthTab=new TabPage("Telemetry coverage"){BackColor=BG,ForeColor=TEXT};tabs.TabPages.Add(healthTab);
   var health=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,WordWrap=false,ScrollBars=ScrollBars.Both,BackColor=PANEL,ForeColor=TEXT,Font=new Font("Consolas",10)};healthTab.Controls.Add(health);
   var filter=new FlowLayoutPanel{Dock=DockStyle.Top,Height=47,Padding=new Padding(8,5,0,0),BackColor=PANEL};timeline.Controls.Add(filter);
   category=new ComboBox{Width=175,DropDownStyle=ComboBoxStyle.DropDownList};category.Items.AddRange(new object[]{"All categories","alert","security","network","dns","process","filesystem","registry","persistence","performance","integrity","session","crash","health","heartbeat"});category.SelectedIndex=0;filter.Controls.Add(category);
   severity=new ComboBox{Width=136,DropDownStyle=ComboBoxStyle.DropDownList};severity.Items.AddRange(new object[]{"All severities","info","low","medium","high","critical"});severity.SelectedIndex=0;filter.Controls.Add(severity);
   refresh=new Button{Text="Refresh",Width=90,Height=32};filter.Controls.Add(refresh);
   var zoom=new NumericUpDown{Minimum=9,Maximum=18,Value=10,Width=68};filter.Controls.Add(new Label{Text="Text size",AutoSize=true,Padding=new Padding(8,7,0,0),ForeColor=MUTE});filter.Controls.Add(zoom);
   var split=new SplitContainer{Dock=DockStyle.Fill,Orientation=Orientation.Horizontal,SplitterDistance=350,BackColor=BG};timeline.Controls.Add(split);split.BringToFront();filter.BringToFront();
   events=Grid(new[]{"Sequence","Time UTC","Severity","Category","Event","Process"},new[]{80,190,90,115,245,180});split.Panel1.Controls.Add(events);
   evidence=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,BackColor=PANEL,ForeColor=TEXT,ScrollBars=ScrollBars.Both,Font=new Font("Consolas",10),WordWrap=false};split.Panel2.Controls.Add(evidence);
   events.SelectionChanged+=(s,e)=>{if(events.SelectedRows.Count>0&&events.SelectedRows[0].Tag is string)evidence.Text=(string)events.SelectedRows[0].Tag;};
   processes=Grid(new[]{"PID","Parent PID","Name","Process GUID","Executable","SHA-256","Publisher (unverified)"},new[]{70,80,140,260,310,300,240});procTab.Controls.Add(processes);
   footer=new Label{Dock=DockStyle.Bottom,Height=30,ForeColor=MUTE,BackColor=PANEL,Padding=new Padding(12,5,0,0),Text="Read-only dashboard. No detected alerts is not proof of safety."};Controls.Add(footer);footer.BringToFront();
   Action update=()=>Update(health);refresh.Click+=(s,e)=>update();category.SelectedIndexChanged+=(s,e)=>update();severity.SelectedIndexChanged+=(s,e)=>update();zoom.ValueChanged+=(s,e)=>{Font f=new Font("Segoe UI",(float)zoom.Value);events.Font=f;processes.Font=f;evidence.Font=new Font("Consolas",(float)zoom.Value);health.Font=evidence.Font;};
   timer=new Timer{Interval=5000};timer.Tick+=(s,e)=>update();timer.Start();FormClosed+=(s,e)=>timer.Dispose();update();
  }
  DataGridView Grid(string[] headers,int[] widths){var g=new DataGridView{Dock=DockStyle.Fill,ReadOnly=true,AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,BackgroundColor=BG,BorderStyle=BorderStyle.None,EnableHeadersVisualStyles=false};g.ColumnHeadersDefaultCellStyle.BackColor=PANEL;g.ColumnHeadersDefaultCellStyle.ForeColor=TEXT;g.DefaultCellStyle.BackColor=BG;g.DefaultCellStyle.ForeColor=TEXT;g.DefaultCellStyle.SelectionBackColor=Color.FromArgb(45,80,97);for(int i=0;i<headers.Length;i++){g.Columns.Add(headers[i],headers[i]);g.Columns[i].Width=widths[i];}return g;}
  void Update(TextBox health){
   try{
    string statusPath=Path.Combine(root,"status.json");
    if(!File.Exists(statusPath)){status.Text="GRAY — Service status unavailable";status.ForeColor=MUTE;detail.Text="Start a foreground test or install the monitor explicitly.";}
    else{
     var d=Wire.J.Deserialize<Dictionary<string,object>>(File.ReadAllText(statusPath));DateTime ts;bool recent=DateTime.TryParse(Wire.Get(d,"timestamp_utc"),out ts)&&(DateTime.UtcNow-ts.ToUniversalTime()).TotalSeconds<17;
     long n;long.TryParse(Wire.Get(d,"alerts"),out n);long lost;long.TryParse(Wire.Get(d,"dropped"),out lost);var cov=d["coverage"] as Dictionary<string,object>;bool partial=cov==null||cov.Values.Any(v=>Convert.ToString(v).IndexOf("unavailable",StringComparison.OrdinalIgnoreCase)>=0||Convert.ToString(v).IndexOf("partial",StringComparison.OrdinalIgnoreCase)>=0||Convert.ToString(v).IndexOf("error",StringComparison.OrdinalIgnoreCase)>=0);
     status.Text=!recent?"GRAY — Stale or stopped":lost>0?"ORANGE — Events dropped; review coverage":n>0?"YELLOW — Activity requires review":partial?"GRAY — Monitoring active, coverage incomplete":"GREEN — No current alerts detected";
     status.ForeColor=!recent?MUTE:lost>0?ORANGE:n>0?YELLOW:partial?MUTE:GREEN;
     detail.Text="Mode: "+Wire.Get(d,"mode")+"  |  Runner: "+(Wire.Get(d,"runner")??"not selected")+"  |  "+Wire.Get(d,"transport");
     counts.Text="Events: "+Wire.Get(d,"persisted")+"   Alerts (current run): "+n+"   Dropped: "+lost+"   Adapter available: "+Wire.Get(d,"network_adapter_available")+"   Internet: not probed";
     health.Text="Last status UTC: "+Wire.Get(d,"timestamp_utc")+"\r\nLast error: "+Wire.Get(d,"last_error")+"\r\n\r\n"+(cov==null?"Coverage unknown":String.Join("\r\n",cov.OrderBy(x=>x.Key).Select(x=>x.Key+"  |  "+x.Value).ToArray()));
     processes.Rows.Clear();var ps=d["processes"] as IEnumerable;if(ps!=null)foreach(object o in ps){var p=o as Dictionary<string,object>;if(p!=null)processes.Rows.Add(Wire.Get(p,"pid"),Wire.Get(p,"parent_pid"),Wire.Get(p,"name"),Wire.Get(p,"process_guid"),Wire.Get(p,"path"),Wire.Get(p,"sha256"),Wire.Get(p,"publisher"));}
    }
    string path=Path.Combine(root,"events.sqlite");if(!File.Exists(path))return;
    using(var db=new Store(path,true)){
     long max=db.Number("SELECT COALESCE(MAX(sequence),0) FROM events");var rows=db.ReadAfter(Math.Max(0,max-1000),1000);
     string prev=events.SelectedRows.Count>0?Convert.ToString(events.SelectedRows[0].Cells[0].Value):null;events.Rows.Clear();
     foreach(var line in rows.AsEnumerable().Reverse()){
      var e=Wire.J.Deserialize<Dictionary<string,object>>(line.Value);string cate=Wire.Get(e,"category"),sev=Wire.Get(e,"severity");
      if(category.SelectedIndex>0&&category.Text!=cate||severity.SelectedIndex>0&&severity.Text!=sev)continue;
      var p=e["process"] as Dictionary<string,object>;
      int i=events.Rows.Add(line.Key,Wire.Get(e,"timestamp_utc"),sev,cate,Wire.Get(e,"event_type"),Wire.Get(p,"name"));
      events.Rows[i].Tag=line.Value;events.Rows[i].Cells[2].Style.ForeColor=sev=="critical"?RED:sev=="high"?ORANGE:sev=="medium"?YELLOW:TEXT;
      if(line.Key.ToString()==prev)events.Rows[i].Selected=true;
     }
    }
   }catch(Exception e){status.Text="GRAY — Read unavailable";status.ForeColor=MUTE;footer.Text=Wire.Limit(e.Message,220);}
  }
 }
}

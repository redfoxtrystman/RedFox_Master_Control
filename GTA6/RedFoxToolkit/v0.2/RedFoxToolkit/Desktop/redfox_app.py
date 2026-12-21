"""Local desktop companion; Python standard library only."""
import tkinter as tk
from tkinter import ttk, filedialog, messagebox
from pathlib import Path
import threading
import queue
from redfox_bridge import SaveGarage, MANUAL_SLOTS, stage_vehicle, BridgeError

class App:
    def __init__(self, root):
        self.root=root
        root.title("RedFox Toolkit 0.2 — Story mode")
        root.geometry("850x630"); root.minsize(720, 560)
        self.busy=False; self.events=queue.Queue(); self.sources=[]; self.dests=[]
        self.source=tk.StringVar(); self.dest=tk.StringVar(); self.port=tk.StringVar(value="7283")
        self.token=tk.StringVar(); self.status=tk.StringVar(value="Open a decrypted manual save in Save Garage first.")
        self.out=tk.StringVar(value=str(Path.home()/"Downloads" if (Path.home()/"Downloads").is_dir() else Path.home()))
        self.target=tk.StringVar(value="PC port / LARP"); self.slot=tk.StringVar(value="SARC0000")
        self.capture=tk.StringVar(); self.ini=tk.StringVar(); self.name=tk.StringVar(value="Captured vehicle")
        self.backup=tk.BooleanVar(value=False)
        outer=ttk.Frame(root,padding=20); outer.pack(fill="both",expand=True)
        ttk.Label(outer,text="RedFox Toolkit",font=("Segoe UI",22,"bold")).pack(anchor="w")
        ttk.Label(outer,text="Offline story mode • Local files only • Experimental").pack(anchor="w",pady=(0,15))
        tabs=ttk.Notebook(outer); tabs.pack(fill="both",expand=True)
        s=ttk.Frame(tabs,padding=16); v=ttk.Frame(tabs,padding=16); tabs.add(s,text="Story save transfer"); tabs.add(v,text="Vehicle captures")
        s.columnconfigure(1,weight=1); v.columnconfigure(1,weight=1)
        self.field(s,0,"Local API port",self.port)
        self.field(s,1,"Desktop API token (if required)",self.token,show="•")
        ttk.Button(s,text="Refresh source and PC slots",command=self.refresh).grid(row=2,column=1,sticky="w",pady=5)
        self.sc=self.combo(s,3,"Source manual save",self.source,[])
        self.dc=self.combo(s,4,"PC story slot to replace",self.dest,[])
        ttk.Label(s,text="If the CNF/LARP path isn't listed, choose the actual data folder in Save Garage first.",wraplength=600).grid(row=5,column=0,columnspan=3,sticky="w",pady=5)
        ttk.Checkbutton(s,text="I closed the game and backed up BOTH the PC save and Kerosene folders.",variable=self.backup).grid(row=6,column=0,columnspan=3,sticky="w")
        ttk.Button(s,text="Replace selected PC story slot",command=self.replace).grid(row=7,column=1,sticky="w",pady=9)
        ttk.Separator(s).grid(row=8,column=0,columnspan=3,sticky="ew",pady=8)
        self.combo(s,9,"Or stage export for",self.target,["PC port / LARP","Xbox files","VIctory","Whiplash"])
        self.combo(s,10,"Export slot",self.slot,list(MANUAL_SLOTS))
        self.field(s,11,"Output folder",self.out,lambda: self.pick(self.out,True))
        ttk.Button(s,text="Create export ZIP (no changes to game)",command=self.export).grid(row=12,column=1,sticky="w",pady=9)
        ttk.Label(v,text="Capture a vehicle in game, then choose its JSON file. Kit, preset and empty slots are not verified.",wraplength=600).grid(row=0,column=0,columnspan=3,sticky="w",pady=(0,20))
        self.field(v,1,"Capture JSON",self.capture,lambda: self.pick(self.capture,False,[("Capture JSON","*.json")]))
        self.field(v,2,"Existing vehicles_saved.ini",self.ini,lambda: self.pick(self.ini,False,[("Kerosene INI","*.ini")]))
        self.field(v,3,"Saved vehicle name",self.name)
        self.field(v,4,"Output folder",self.out,lambda: self.pick(self.out,True))
        ttk.Button(v,text="Stage new saved-vehicle list",command=self.stage).grid(row=5,column=1,sticky="w",pady=10)
        ttk.Label(v,text="The existing file is read only. A partial entry is appended to a new staged copy. Review and back up before manually applying it while the game is closed.",wraplength=600).grid(row=6,column=0,columnspan=3,sticky="w",pady=10)
        ttk.Label(outer,textvariable=self.status,wraplength=760,foreground="#994334").pack(anchor="w",pady=(12,0))
        root.after(100,self.poll); root.protocol("WM_DELETE_WINDOW",self.close)
    def field(self,p,r,label,var,browse=None,show=None):
        ttk.Label(p,text=label).grid(row=r,column=0,sticky="w",padx=(0,10),pady=4)
        ttk.Entry(p,textvariable=var,show=show or "").grid(row=r,column=1,sticky="ew",pady=4)
        if browse: ttk.Button(p,text="Browse…",command=browse).grid(row=r,column=2,padx=(8,0))
    def combo(self,p,r,label,var,values):
        ttk.Label(p,text=label).grid(row=r,column=0,sticky="w",padx=(0,10),pady=4)
        c=ttk.Combobox(p,textvariable=var,values=values,state="readonly")
        c.grid(row=r,column=1,columnspan=2,sticky="ew",pady=4); return c
    def pick(self,var,directory,types=None):
        val=filedialog.askdirectory() if directory else filedialog.askopenfilename(filetypes=types or [("All files","*")])
        if val: var.set(val)
    def client(self):
        return SaveGarage(self.port.get(),self.token.get().strip())
    def work(self,fn,done):
        if self.busy: return
        self.busy=True; self.status.set("Working… Please wait; do not change the Save Garage selection.")
        def run():
            try: self.events.put((True,fn(),done))
            except Exception as e: self.events.put((False,str(e),done))
        threading.Thread(target=run,daemon=True).start()
    def poll(self):
        try:
            ok,result,done=self.events.get_nowait();self.busy=False
            if ok:
                self.status.set("Done.");done(result)
            else:
                self.status.set(result);messagebox.showerror("RedFox",result)
        except queue.Empty: pass
        self.root.after(100,self.poll)
    def close(self):
        if self.busy: messagebox.showinfo("Working","Wait for the current operation to finish."); return
        self.root.destroy()
    def refresh(self):
        if self.busy: return
        try: sg=self.client()
        except Exception as e: messagebox.showerror("RedFox",str(e)); return
        self.sources=[]; self.dests=[]; self.sc.set(""); self.dc.set(""); self.backup.set(False)
        def task():
            sources=sg.sources(sg.state())
            try: return sources,sg.destinations(),""
            except BridgeError as e: return sources,[],str(e)
        def done(res):
            self.sources,self.dests,msg=res
            self.sc["values"]=[f'{r["file"]} | {r["label"]} | {r["date"]}' for r in self.sources]
            self.dc["values"]=[f'{r["slot"]} | {r["title"]} | v{r["version"]} | {r["root"]} | {r["provider"]}' for r in self.dests]
            self.status.set(msg or "Choose both a source and a destination. Verify dates and path carefully.")
        self.work(task,done)
    def get_source(self):
        idx=self.sc.current()
        if idx<0 or idx>=len(self.sources): raise BridgeError("Choose a source manual save.")
        return self.sources[idx]
    def replace(self):
        if self.busy: return
        try:
            sg=self.client(); src=self.get_source(); idx=self.dc.current()
            if idx<0 or idx>=len(self.dests): raise BridgeError("Select an existing PC manual story slot.")
            dest=self.dests[idx]
            if not self.backup.get(): raise BridgeError("Back up both folders and close the game before proceeding.")
        except Exception as e: messagebox.showerror("RedFox",str(e)); return
        if not messagebox.askyesno("Confirm story replacement",f"Replace ONE PC story slot?\n\nSource: {src['label']} ({src['file']})\nDestination: {dest['slot']} — {dest['title']}\n{dest['root']}\n{dest['provider']}\n\nPC story progress and its garage inventory in this slot will be replaced. Other slots and Kerosene's separate configuration files are not targeted.\n\nThe upstream port writer is experimental. Proceed?"): return
        def done(result):
            self.backup.set(False); self.dest.set(""); self.dests=[]
            self.status.set(f"Save Garage verified {result['slot']} version {result.get('version')}. Test in game; keep all backups.")
            messagebox.showinfo("Replacement verified by Save Garage",f"New slot version: {result.get('version')}\nBackup: {result.get('backup')}\n\nOpen Load Game and select the imported slot. In-game compatibility is untested.")
        self.work(lambda:sg.replace_story(src,dest,True),done)
    def export(self):
        if self.busy: return
        try: sg=self.client(); src=self.get_source()
        except Exception as e: messagebox.showerror("RedFox",str(e)); return
        target={"PC port / LARP":"pcport","Xbox files":"xbox","VIctory":"victory","Whiplash":"whiplash"}[self.target.get()]
        slot=self.slot.get(); out=self.out.get()
        self.work(lambda:sg.export(src,slot,target,out),lambda r:messagebox.showinfo("Staged export",f"Created {r[0]}\nNo live files changed. Follow the included instructions."))
    def stage(self):
        if self.busy: return
        cap,ini,name,out=self.capture.get(),self.ini.get(),self.name.get(),self.out.get()
        if not cap or not ini: messagebox.showerror("RedFox","Select a capture and the existing saved-vehicle INI to preserve your current list."); return
        self.work(lambda:stage_vehicle(cap,ini,name,out),lambda r:messagebox.showinfo("Staged INI",f"Created {r[0]}\nNew partial entry in slot {r[1]}. Original unchanged."))
if __name__=="__main__":
    root=tk.Tk(); App(root); root.mainloop()

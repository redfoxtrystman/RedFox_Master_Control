"""Windows Tkinter front end for the full save collection transfer."""
import tkinter as tk
from tkinter import ttk, filedialog, messagebox
from pathlib import Path
import threading
import queue
from full_transfer import prepare,apply_live
class App:
    def __init__(self,root):
        self.root=root;root.title("RedFox Save Transfer 0.2");root.geometry("850x580");root.minsize(720,540)
        self.source=tk.StringVar();self.pc=tk.StringVar();self.out=tk.StringVar(value=str(Path.home()/"Documents" if (Path.home()/"Documents").is_dir() else Path.home()))
        self.events=queue.Queue();self.busy=False;self.result=None;self.active_paths=None
        self.status=tk.StringVar(value="Select your Save Garage PS5 session and PC save folder.")
        body=ttk.Frame(root,padding=20);body.pack(fill="both",expand=True)
        ttk.Label(body,text="RedFox Save Transfer",font=("Segoe UI",23,"bold")).pack(anchor="w")
        ttk.Label(body,text="PS5 → PC  •  Full story save collection",font=("Segoe UI",12)).pack(anchor="w",pady=(2,15))
        fields=ttk.Frame(body);fields.pack(fill="x");fields.columnconfigure(0,weight=1)
        self.field(fields,0,"PS5 Save Garage session",self.source,True)
        self.field(fields,2,"PC save data or profile",self.pc,True)
        self.field(fields,4,"Output folder (outside the game)",self.out,False)
        ttk.Label(body,text="All source manual slots and the autosave transfer together. Existing PC story slots are not mixed in. PC profile/settings are preserved; Kerosene files are not changed.",wraplength=760).pack(anchor="w",pady=14)
        controls=ttk.Frame(body);controls.pack(fill="x")
        self.go=ttk.Button(controls,text="Convert entire collection",command=self.convert)
        self.go.pack(side="left")
        self.apply=ttk.Button(controls,text="Apply verified PC collection…",state="disabled",command=self.install);self.apply.pack(side="left",padx=10)
        self.log=tk.Text(body,height=9,wrap="word",font=("Consolas",10),state="disabled");self.log.pack(fill="both",expand=True,pady=(15,7))
        ttk.Label(body,textvariable=self.status,wraplength=760).pack(anchor="w")
        for var in (self.source,self.pc,self.out):var.trace_add("write",self.changed)
        root.after(100,self.poll);root.protocol("WM_DELETE_WINDOW",self.close)
    def paths(self):return tuple(v.get().strip() for v in (self.source,self.pc,self.out))
    def changed(self,*_):
        self.result=None;self.apply.configure(state="disabled")
    def field(self,p,r,label,var,zip_allowed):
        ttk.Label(p,text=label).grid(row=r,column=0,columnspan=3,sticky="w",pady=(6,2))
        ttk.Entry(p,textvariable=var).grid(row=r+1,column=0,sticky="ew",padx=(0,6))
        ttk.Button(p,text="Folder…",command=lambda:self.browse(var,True)).grid(row=r+1,column=1,padx=3)
        if zip_allowed:ttk.Button(p,text="ZIP…",command=lambda:self.browse(var,False)).grid(row=r+1,column=2,padx=3)
    def browse(self,var,folder):
        if self.busy:return
        p=filedialog.askdirectory() if folder else filedialog.askopenfilename(filetypes=[("ZIP archive","*.zip"),("All files","*")])
        if p:var.set(p);self.result=None;self.apply.configure(state="disabled")
    def add(self,s):
        self.log.configure(state="normal");self.log.insert("end",s+"\n");self.log.see("end");self.log.configure(state="disabled")
    def progress(self,s):self.events.put(("progress",s))
    def work(self,fn,kind):
        self.busy=True;self.go.configure(state="disabled");self.apply.configure(state="disabled")
        def worker():
            try:self.events.put((kind,fn()))
            except Exception as e:self.events.put(("error",str(e)))
        threading.Thread(target=worker,daemon=True).start()
    def convert(self):
        if self.busy:return
        self.result=None
        source,pc,out=self.paths()
        self.active_paths=(source,pc,out)
        if not source or not pc or not out:messagebox.showerror("Select folders","Choose all three paths.");return
        try:import cryptography
        except ImportError:messagebox.showerror("Python dependency","Install cryptography first using PowerShell:\npy -3 -m pip install cryptography");return
        if not messagebox.askyesno("Prepare full collection","Download checksum-pinned PUBLIC engine files from GitHub? No private files are uploaded. The converter will re-encode readable decrypted source slots if their old container integrity is invalid. No live game data is changed until you explicitly choose Apply."):return
        self.status.set("Verifying and converting the complete collection…")
        self.work(lambda:prepare(source,pc,out,self.progress),"prepared")
    def install(self):
        if self.busy or self.result is None:return
        result=self.result;path=result["original"]
        if not path:return
        if not messagebox.askyesno("Replace entire PC story collection",f"Close GTA and its launcher before proceeding.\n\nReplace ALL PC story saves in:\n{path}\n\nwith the verified PS5 collection? An automatic backup of the original PC profile will be kept outside the game's saves tree. Non-story PC profile files are preserved. Kerosene is not modified.\n\nDo not continue if the path is wrong."):return
        self.status.set("Backing up and applying the verified collection…")
        self.work(lambda:apply_live(result,self.progress),"installed")
    def poll(self):
        try:
            while True:
                k,v=self.events.get_nowait()
                if k=="progress":self.add(v);continue
                self.busy=False;self.go.configure(state="normal")
                if k=="error":
                    self.status.set("Stopped: "+v);self.add("STOP: "+v);messagebox.showerror("Transfer stopped",v)
                elif k=="prepared":
                    self.result=v
                    self.status.set(f"Verified {v['slots']} PS5 story slots. Output: {v['output']}")
                    if self.paths()!=self.active_paths:self.result=None;self.add("Selection changed during conversion; reselect and convert again before applying.")
                    elif v["original"] is not None:self.apply.configure(state="normal")
                    self.add("Ready. The original PC collection is unchanged.")
                    if v["original"] is None:self.add("ZIP input: extract/read START-HERE.txt from output; automatic Apply requires selecting the actual PC folder.")
                    else:self.add("To replace the actual PC collection, close the game and launcher and click Apply verified PC collection.")
                    messagebox.showinfo("Conversion verified",f"{v['slots']} PS5 slots, {v['repacked']} rebuilt from decrypted data.\nOutput folder:\n{v['output']}\n\nNo live PC files have been changed.")
                elif k=="installed":
                    self.result=None;self.status.set("Installed. Original backup retained.")
                    messagebox.showinfo("Installed and verified",f"Original profile backup:\n{v}\n\nLaunch offline story mode and choose a manual save. Retain your backup until gameplay is tested.")
        except queue.Empty:pass
        self.root.after(100,self.poll)
    def close(self):
        if self.busy:messagebox.showinfo("Working","Wait for the active operation to finish.");return
        self.root.destroy()
if __name__=="__main__":
    root=tk.Tk();App(root);root.mainloop()

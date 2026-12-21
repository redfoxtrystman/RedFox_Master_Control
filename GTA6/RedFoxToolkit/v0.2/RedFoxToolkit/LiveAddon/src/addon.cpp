#include "kerosene_addon.h"
#include "native_bridge.hpp"
#include <chrono>
#include <cstring>
#include <limits>

namespace {
using namespace rf;
namespace n=rf::native;
constexpr uint32_t targetBuild=1794606036u;
constexpr char id[]="redfox.entity-tracker";
constexpr char name[]="RedFox Entity Tracker";
constexpr char version[]="0.1.0";
const KeroseneApiV1* api=nullptr;
Store data;
std::filesystem::path file, journal;
bool armed=false, storageOK=false, dirty=false, logOK=true;
double now=0, scanAt=0, saveAt=0, logAt=0;
Ref recent{}, observedPlayer{}; bool playerGap=false; uint64_t recentModel=0; double recentAt=-100;
int selected=1;
KeroItem enableRow=0;
KeroHotkey markKey=0;
long long session=0;
char status[96]="Disabled";
void say(const char* s) { if(api) api->notify(api->context,s); }
void setStatus(const char* s) { std::snprintf(status,sizeof status,"%s",s); }
int64_t wall() {return int64_t(std::time(nullptr));}
void event(const char* what,int slot,const Tag& t,double distance=-1) {
    if(!storageOK) return;
    std::error_code ec; auto size=std::filesystem::file_size(journal,ec);
    if(!ec && size>10*1024*1024) {logOK=false;return;} // stop rather than consuming disk indefinitely
    std::ofstream out(journal,std::ios::app);
    if(!out) {logOK=false;return;}
    if(ec||!size) out<<"session,unix_seconds,elapsed_s,event,slot,state,handle_a,handle_b,model_key,x,y,z,distance_game_units\n";
    out<<session<<','<<wall()<<','<<std::fixed<<std::setprecision(2)<<now<<','<<what<<','<<slot+1<<','
       <<(t.state==State::Live?"LIVE":t.state==State::Last?"LAST":"EMPTY")<<','<<std::hex<<t.ref.a<<','<<t.ref.b<<','<<t.model<<std::dec<<','
       <<t.pos.x<<','<<t.pos.y<<','<<t.pos.z<<','<<distance<<'\n';
    out.flush(); if(!out)logOK=false;
}
bool save() {
    if(!storageOK) return false;
    if(!dirty) return true;
    if(data.save(file)) {dirty=false;return true;}
    setStatus("Save failed; markers only in memory");
    return false;
}
void syncBlip(Tag& t,bool moved=false) {
    if(n::hasBlip(t.blip)) {
        if(!moved || n::call<bool>(n::move,t.blip,t.pos))return;
        n::removeBlip(t.blip); // never intentionally leave a live marker at an incorrect location
    } else t.blip=0;
    if(now<t.retry) return;
    t.blip=n::newBlip(t.pos,t.state==State::Live);
    t.retry=now+3.0; // limit retries if game rejects/discards a marker
}
void lose(int i,const char* why) {
    auto& t=data.tags[i];
    event(why,i,t);
    n::removeBlip(t.blip);
    data.lose(i);
    dirty=true;
}
void removeSlot(int i) {
    if(i<0||i>=capacity||data.tags[i].state==State::Empty) {say("That tracking slot is empty.");return;}
    auto& t=data.tags[i];
    event("REMOVE",i,t);
    if(armed)n::removeBlip(t.blip);
    data.erase(i);dirty=true;
    if(save()) say("Tracking marker removed.");else say("Removed in memory; disk save failed.");
}
void stop() {
    if(armed) {
        for(int i=0;i<capacity;++i) {
            auto& t=data.tags[i];
            if(t.state==State::Live) lose(i,"TRACKING_STOPPED");
            else if(t.state==State::Last) n::removeBlip(t.blip);
        }
    }
    armed=false;recent={};observedPlayer={};playerGap=false;recentModel=0;recentAt=-100;
    if(save()) setStatus("Disabled; saved points kept");
}
void KEROSENE_CALL onEnable(void*,int32_t on) {
    if(!on) {stop();return;}
    if(armed)return;
    if(!storageOK||api->game_build!=targetBuild||!n::ready()) {
        setStatus(!storageOK?"Storage unavailable; refusing to start":api->game_build!=targetBuild?"Unsupported GTA VI build":"Required natives missing");
        api->item_set_toggle(api->context,enableRow,0);say(status);return;
    }
    armed=true;scanAt=now;saveAt=now+10;logAt=now;
    for(auto& t:data.tags) t.retry=0;
    setStatus("Enabled - observation only");
    say("RedFox tracking enabled. Ctrl+M while aiming.");
}
void mark(Ref r,uint64_t expected=0) {
    if(!armed) {say("Enable RedFox tracking first.");return;}
    auto self=n::call<Ref>(n::playerRef);
    if(!self.valid()||!n::entity(r)||r==self) {say("No valid aimed NPC. Aim and try again.");return;}
    auto key=n::key(r);
    if(!key||(expected&&key!=expected)) {say("Target identity unavailable. Aim again.");return;}
    int old=data.find(r);
    if(old>=0 && data.tags[old].model==key) {removeSlot(old);return;}
    if(old>=0) lose(old,"HANDLE_MODEL_CHANGED");
    int i=data.empty();
    if(i<0) {say("Eight slots full. Remove a slot first.");return;}
    Pos p=n::position(r);
    if(!data.mark(i,r,key,p,wall())) {say("Could not record target.");return;}
    auto& t=data.tags[i];
    syncBlip(t);event("MARK",i,t);dirty=true;
    char msg[96]; std::snprintf(msg,sizeof msg,"Marked NPC in slot %d%s",i+1,t.blip?"":" (map marker pending)");
    if(!save()) std::snprintf(msg,sizeof msg,"Marked slot %d in memory; disk save failed",i+1);
    say(msg);
}
void KEROSENE_CALL onMarkRecent(void*) {
    if(now-recentAt>15||!recent.valid()) {say("Aim at an NPC then open this menu within 15 seconds.");return;}
    mark(recent,recentModel);
}
void KEROSENE_CALL onHotkey(void*,KeroHotkey,uint32_t ev) {
    if(ev==KEROSENE_HOTKEY_DOWN&&armed&&!(api->get_state(api->context)&KEROSENE_STATE_MENU_OPEN))mark(n::aim());
}
void KEROSENE_CALL onSelect(void*,int32_t v) {if(v>=1&&v<=capacity) selected=v;}
void KEROSENE_CALL onRemove(void*) { if(storageOK)removeSlot(selected-1); }
void KEROSENE_CALL onEffects(void*,const KeroEventV1*) {
    stop();if(api&&enableRow)api->item_set_toggle(api->context,enableRow,0);
}
void KEROSENE_CALL onStatus(void*,char* out,uint32_t cap) {
    std::snprintf(out,cap,"%s%s",status,logOK?"":"; journal stopped");
}
void KEROSENE_CALL onCount(void*,char* out,uint32_t cap) {std::snprintf(out,cap,"%d / %d",data.count(),capacity);}
void KEROSENE_CALL onSlot(void* u,char* out,uint32_t cap) {
    auto i=int(reinterpret_cast<intptr_t>(u));const auto& t=data.tags[i];
    if(t.state==State::Empty) {std::snprintf(out,cap,"Empty");return;}
    std::snprintf(out,cap,"%s%s | %.0f, %.0f",t.state==State::Live?"LIVE":"LAST",armed&&!t.blip?" (no icon)":"",t.pos.x,t.pos.y);
}
void KEROSENE_CALL tick(void*,double dt) {
    if(std::isfinite(dt)&&dt>0)now+=dt;
    if(!armed)return;
    if(now<scanAt)return;
    scanAt=now+0.25;
    // A missing player often means a loading screen. Do not interpret missing NPCs as lost during it.
    auto self=n::call<Ref>(n::playerRef);
    if(!self.valid()||!n::call<bool>(n::exists,self)) {playerGap=true;return;}
    // A loading gap or player handle change might invalidate all old NPC references.
    // Preserve their last positions, not an unverified live identity.
    if(playerGap||(observedPlayer.valid()&&!(observedPlayer==self))) {
        for(int i=0;i<capacity;++i)if(data.tags[i].state==State::Live)lose(i,"PLAYER_CONTEXT_CHANGED");
        recent={};recentAt=-100;playerGap=false;
    }
    observedPlayer=self;
    const Pos player=n::position(self);
    if(!(api->get_state(api->context)&KEROSENE_STATE_MENU_OPEN)) {
        auto r=n::aim();
        if(r.valid()) {auto m=n::key(r);if(m){recent=r;recentModel=m;recentAt=now;}}
    }
    bool sample=now>=logAt;if(sample)logAt=now+5;
    for(int i=0;i<capacity;++i) {
        auto& t=data.tags[i]; if(t.state==State::Empty)continue;
        bool moved=false;
        if(t.state==State::Live) {
            if(t.ref==self) lose(i,"BECAME_PLAYER");
            else if(!n::entity(t.ref)) lose(i,"HANDLE_UNAVAILABLE");
            else {
                auto k=n::key(t.ref);
                if(k!=t.model)lose(i,k?"HANDLE_MODEL_CHANGED":"MODEL_UNAVAILABLE");
                else {
                    Pos p=n::position(t.ref);
                    if(!good(p))lose(i,"INVALID_COORDS");
                    else {
                        // Use 1 cm threshold to avoid redundant writes; display follows at 4 Hz.
                        moved=dist(t.pos,p)>=0.01;
                        if(moved) {t.pos=p;dirty=true;}
                        t.observed=wall();dirty=true;
                    }
                }
            }
        }
        syncBlip(t,moved);
        if(sample&&t.state==State::Live) event("SAMPLE",i,t,good(player)?dist(player,t.pos):-1);
    }
    if(now>=saveAt) {saveAt=now+10;save();}
}
}
KEROSENE_ADDON_MANIFEST("redfox.entity-tracker","RedFox Entity Tracker","0.1.0",3);
extern "C" {
KEROSENE_EXPORT int32_t KEROSENE_CALL kerosene_addon_info(KeroseneAddonInfoV1* out) {
    if(!out||out->size<sizeof(*out))return KEROSENE_BAD_ARG;
    out->abi_major=KEROSENE_ADDON_ABI_MAJOR;out->abi_minor=3;out->flags=0;
    std::snprintf(out->id,sizeof out->id,"%s",id);std::snprintf(out->name,sizeof out->name,"%s",name);
    std::snprintf(out->version,sizeof out->version,"%s",version);return KEROSENE_OK;
}
KEROSENE_EXPORT int32_t KEROSENE_CALL kerosene_addon_init(const KeroseneApiV1* a) {
    if(!a||a->abi_major!=1||a->abi_minor<3||!KEROSENE_API_HAS(a,add_hotkey_row))return KEROSENE_UNSUPPORTED_ABI;
    api=a;data={};armed=false;dirty=false;logOK=true;selected=1;now=0;recent={};observedPlayer={};playerGap=false;recentModel=0;recentAt=-100;
    session=std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::system_clock::now().time_since_epoch()).count();
    char dir[1024]={};storageOK=false;
    if(a->get_data_dir(a->context,dir,sizeof dir)==KEROSENE_OK&&dir[0]) {
        auto base=std::filesystem::u8path(dir);std::error_code ec;std::filesystem::create_directories(base,ec);
        file=base/"markers.txt";journal=base/"observations.csv";
        storageOK=!ec&&data.load(file);
    }
    setStatus(!storageOK?"Storage error; original file untouched":a->game_build!=targetBuild?"Unsupported GTA VI build":"Disabled - enable to start");
    auto c=a->context;auto page=a->menu_create(c,name);if(!page)return KEROSENE_ERROR;
    enableRow=a->add_toggle(c,page,"Enable tracker","Observation only. Stop removes visible pins; saved points are kept.",0,onEnable,nullptr);
    a->add_info(c,page,"Status","LIVE = entity observed; LAST = last known coordinate.",onStatus,nullptr);
    a->add_info(c,page,"Tracked NPCs","Up to eight slots; no NPC is forced to remain active.",onCount,nullptr);
    a->add_action(c,page,"Mark last aimed NPC","Aim first; open menu within 15 s. Select an already-live target to unmark.",onMarkRecent,nullptr);
    a->add_int(c,page,"Select slot","Choose the slot to remove.",1,1,capacity,1,"%d",onSelect,nullptr);
    a->add_action(c,page,"Remove selected slot","Unmark just this slot, including last-known pins.",onRemove,nullptr);
    KeroHotkeyDescV1 k{};k.size=sizeof k;k.id="mark";k.name="Mark / unmark aimed NPC";k.description="Aim and press Ctrl+M. Rebind in Addon Hotkeys.";k.key='M';k.mods=KEROSENE_MOD_CTRL;k.callback=onHotkey;
    markKey=a->register_hotkey(c,&k);
    if(markKey)a->add_hotkey_row(c,page,markKey);
    for(int i=0;i<capacity;++i) {char label[24];std::snprintf(label,sizeof label,"Slot %d",i+1);a->add_info(c,page,label,"Last observed game coordinates; not proof that an NPC is still there.",onSlot,reinterpret_cast<void*>(intptr_t(i)));}
    if(!enableRow||a->register_tick(c,tick,nullptr)!=KEROSENE_OK||a->subscribe(c,KEROSENE_EVENT_EFFECTS_OFF,onEffects,nullptr)<=0)return KEROSENE_ERROR;
    return KEROSENE_OK;
}
KEROSENE_EXPORT void KEROSENE_CALL kerosene_addon_shutdown() { if(api)stop();api=nullptr; }
}

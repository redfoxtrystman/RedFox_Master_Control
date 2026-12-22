#include "kerosene_addon.h"
#include "scene_native.hpp"
#include <algorithm>
#include <chrono>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <iomanip>
namespace {
using namespace rfhold;namespace n=rfhold::native;
constexpr uint32_t build=1794606036u;
const KeroseneApiV1* api=nullptr;n::Game game;Hold held;Ref startPlayer{};
bool allowScripted=false,quietPopulation=false,active=false;double elapsed=0;
char status[160]="Ready (not holding)";std::filesystem::path folder;unsigned sequence=0;
KeroItem quietRow=0,scriptedRow=0;
void notify(const char* m){std::snprintf(status,sizeof status,"%s",m);if(api)api->notify(api->context,m);}
bool compatible(){return api&&api->game_build==build&&n::ready();}
void release(const char* reason){
 if(active||held.count){if(api&&api->game_build==build&&n::releaseReady())held.release(game);else {notify("Cannot safely release: required native unavailable; restart the game");held={};active=false;return;}}
 active=false;startPlayer={};elapsed=0;notify(reason);
}
bool current(Ref& r){if(!compatible()){notify("Unsupported build or missing native");return false;}r=game.self();if(!game.contextOK(r)){notify("Player not available; wait for game");return false;}return true;}
void capture(Ref self){
 if(folder.empty()){notify("Hold active; capture folder unavailable");return;}
 try{
  auto stamp=std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::system_clock::now().time_since_epoch()).count();
  auto file=folder/("scene-"+std::to_string(stamp)+"-"+std::to_string(++sequence)+".csv");
  auto tmp=file;tmp+=".tmp";if(std::filesystem::exists(file)||std::filesystem::exists(tmp)){notify("Hold active; snapshot name collision");return;}std::ofstream o(tmp);
  if(!o){notify("Hold active; snapshot write failed");return;}
  o<<"kind,model_hex,x,y,z\n"<<std::setprecision(9);
  const auto pos=game.position(self);o<<"player,"<<std::hex<<game.model(self)<<std::dec<<','<<pos.x<<','<<pos.y<<','<<pos.z<<'\n';
  for(size_t i=0;i<held.count;i++){const auto& s=held.items[i];o<<(s.vehicle?"vehicle":"ped")<<','<<std::hex<<s.model<<std::dec<<','<<s.pos.x<<','<<s.pos.y<<','<<s.pos.z<<'\n';}
  o.flush();o.close();if(!o){notify("Hold active; snapshot write failed");return;}
  std::error_code e;std::filesystem::rename(tmp,file,e);if(e)notify("Hold active; snapshot write failed");
 }catch(...){notify("Hold active; snapshot write failed");}
}
void markActive(Ref self){
 if(!held.count){notify("No eligible unfrozen subjects found");return;}
 active=true;startPlayer=self;elapsed=0;
 char m[160];std::snprintf(m,sizeof m,"Holding %zu subjects; game scripts still run. Release with Ctrl+Shift+R.",held.count);notify(m);capture(self);
}
void KEROSENE_CALL scene(void*){
 if(active){notify("Release current scene before capturing another");return;}
 Ref self{};if(!current(self))return;
 const auto car=game.car(self);const auto center=game.position(self);if(!valid(center)){notify("Player position unavailable");return;}
 std::vector<Ref> candidates;
 // Exactly one round of nearby queries. No repeated gathering, no deleting entities.
 if(!n::nearby(n::nearPeds,self,candidates)||!n::nearby(n::nearVehicles,self,candidates)){notify("Nearby lists unavailable; try the aimed-subject hotkey");return;}
 // Limit native lookups to a bounded number of unique refs, prioritize nearest.
 std::vector<std::pair<double,Ref>> sorted;sorted.reserve(96);
 size_t examined=0;
 for(auto r:candidates){
  if(examined++>=96)break;
  if(!r.valid()||r==self||r==car||!game.exists(r))continue;
  if(std::any_of(sorted.begin(),sorted.end(),[&](auto& x){return x.second==r;}))continue;
  const auto p=game.position(r);if(valid(p)&&distance(center,p)<=60)sorted.push_back({distance(center,p),r});
 }
 std::stable_sort(sorted.begin(),sorted.end(),[](auto& a,auto& b){return a.first<b.first;});
 for(const auto& x:sorted){if(held.count>=limit)break;held.add(game,x.second,self,car,allowScripted);}
 markActive(self);
}
void KEROSENE_CALL subject(void*){
 if(active){notify("Release current scene before holding another subject");return;}
 Ref self{};if(!current(self))return;
 auto r=game.aimed();if(!held.add(game,r,self,game.car(self),allowScripted)){notify("No eligible aimed ped/vehicle (already frozen, player, occupied or scripted)");return;}
 markActive(self);
}
void KEROSENE_CALL stop(void*){release("Released RedFox scene hold");}
void KEROSENE_CALL onkey(void* user,KeroHotkey,uint32_t ev){
 if(ev!=KEROSENE_HOTKEY_DOWN)return;
 if(user==reinterpret_cast<void*>(2)){stop(nullptr);return;}
 if(api->get_state(api->context)&KEROSENE_STATE_MENU_OPEN)return;
 if(user==reinterpret_cast<void*>(1))subject(nullptr);else scene(nullptr);
}
void KEROSENE_CALL setQuiet(void*,int32_t v){quietPopulation=v!=0&&n::densityReady();if(v&&!quietPopulation){api->item_set_toggle(api->context,quietRow,0);notify("Population natives unavailable");}}
void KEROSENE_CALL scripted(void*,int32_t v){allowScripted=v!=0;}
void KEROSENE_CALL info(void*,char* out,uint32_t cap){std::snprintf(out,cap,"%s",status);}
void KEROSENE_CALL tick(void*,double dt){
 if(!active)return;
 if(!compatible()){release("Hold stopped: compatibility changed");return;}
 if(std::isfinite(dt)&&dt>0)elapsed+=dt;
 auto self=game.self();if(!game.contextOK(self)||!(self==startPlayer)){release("Hold stopped: player context changed");return;}
 held.maintain(game,self,game.car(self));
 if(!held.count){release("Hold stopped: all subjects released or streamed out");return;}
 if(elapsed>=120){release("Hold timed out (120 seconds)");return;}
 if(quietPopulation&&n::densityReady())n::quiet();
}
void KEROSENE_CALL cleanup(void*,const KeroEventV1* e){
 release("Scene hold released by game/reset event");
 if(e&&e->type==KEROSENE_EVENT_EFFECTS_OFF&&api){
  quietPopulation=allowScripted=false;
  if(quietRow)api->item_set_toggle(api->context,quietRow,0);
  if(scriptedRow)api->item_set_toggle(api->context,scriptedRow,0);
 }
}
bool hot(KeroMenu page,const char* id,const char* title,uint32_t key,void* user){
 KeroHotkeyDescV1 k{};k.size=sizeof k;k.id=id;k.name=title;k.description="Research hold; offline only";k.key=key;k.mods=KEROSENE_MOD_CTRL|KEROSENE_MOD_SHIFT;k.callback=onkey;k.user=user;
 if(user==reinterpret_cast<void*>(2))k.flags=KEROSENE_HOTKEY_IN_MENU;
 auto h=api->register_hotkey(api->context,&k);return h&&api->add_hotkey_row(api->context,page,h);
}
}
KEROSENE_ADDON_MANIFEST("redfox.research-hold","RedFox Research Hold","0.1.0",3);
extern "C" {
KEROSENE_EXPORT int32_t KEROSENE_CALL kerosene_addon_info(KeroseneAddonInfoV1* o){
 if(!o||o->size<sizeof(*o))return KEROSENE_BAD_ARG;
 o->abi_major=1;o->abi_minor=3;o->flags=0;
 std::snprintf(o->id,sizeof o->id,"redfox.research-hold");std::snprintf(o->name,sizeof o->name,"RedFox Research Hold");std::snprintf(o->version,sizeof o->version,"0.1.0");return KEROSENE_OK;
}
KEROSENE_EXPORT int32_t KEROSENE_CALL kerosene_addon_init(const KeroseneApiV1* a){
 if(!a||a->abi_major!=1||a->abi_minor<3||!KEROSENE_API_HAS(a,add_hotkey_row))return KEROSENE_UNSUPPORTED_ABI;
 api=a;active=false;held={};quietPopulation=allowScripted=false;folder.clear();
 char dir[1024]={};if(a->get_data_dir(a->context,dir,sizeof dir)==KEROSENE_OK&&dir[0]){std::error_code e;auto p=std::filesystem::u8path(dir)/"scenes";std::filesystem::create_directories(p,e);if(!e)folder=p;}
 auto ctx=a->context;auto page=a->menu_create(ctx,"RedFox Research Hold");if(!page)return KEROSENE_ERROR;
 if(!a->add_action(ctx,page,"Hold nearby once","Freezes up to 48 existing nearby subjects; no ongoing gathering. Player moves normally. Not a script pause.",scene,nullptr))return KEROSENE_ERROR;
 if(!a->add_action(ctx,page,"Release scene","Restore only position freezes applied by RedFox.",stop,nullptr))return KEROSENE_ERROR;
 quietRow=a->add_toggle(ctx,page,"Quiet population (experimental)","Best-effort per-tick density suppression while holding; no deleting or persistent population switches.",0,setQuiet,nullptr);
 scriptedRow=a->add_toggle(ctx,page,"Include scripted subjects (experimental)","Mission actors may stall missions. Keep off until free-roam tests pass; scripts still run.",0,scripted,nullptr);
 if(!quietRow||!scriptedRow||!a->add_info(ctx,page,"Status","No true pause or mission skip. 120 second safety timeout.",info,nullptr))return KEROSENE_ERROR;
 if(!hot(page,"scene","Hold nearby once",'H',nullptr)||!hot(page,"subject","Hold aimed subject",'J',reinterpret_cast<void*>(1))||!hot(page,"release","Release scene",'R',reinterpret_cast<void*>(2)))return KEROSENE_ERROR;
 if(a->register_tick(ctx,tick,nullptr)!=KEROSENE_OK)return KEROSENE_ERROR;
 for(auto e:{KEROSENE_EVENT_EFFECTS_OFF,KEROSENE_EVENT_PLAYER_MODEL_CHANGED,KEROSENE_EVENT_TELEPORTED,KEROSENE_EVENT_PLAYER_DIED,KEROSENE_EVENT_SAVE_STARTED})
  if(!a->subscribe(ctx,e,cleanup,nullptr))return KEROSENE_ERROR;
 return KEROSENE_OK;
}
KEROSENE_EXPORT void KEROSENE_CALL kerosene_addon_shutdown(){release("Research hold stopped");api=nullptr;}
}

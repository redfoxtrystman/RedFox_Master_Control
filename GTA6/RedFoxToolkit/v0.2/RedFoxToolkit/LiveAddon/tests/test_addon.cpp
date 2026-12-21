#include "../src/addon.cpp"
#include <cassert>
#include <iostream>
#include <map>
#include <vector>
#include <string>
#include <cstring>
using namespace rf;
namespace { 
uint64_t nid=0, ret[2]={}; std::vector<uint64_t> args; 
Ref player{1,7}, npc{2,7}, targeted=npc;
Pos playerPos{10,20,5}, npcPos{15,22,5}; uint64_t npcModel=0x1234000012345678ull;
bool npcExists=true;uint64_t missingNative=0;int nextBlip=1;
struct B{Pos p;uint32_t style,icon;};std::map<int,B> blips;
std::string folder; KeroTickFn tickFn=nullptr; KeroToggleFn toggleFn=nullptr;KeroHotkeyFn hotFn=nullptr;KeroEventFn effectFn=nullptr;
template<class T> T get(int i) {T v{};std::memcpy(static_cast<void*>(&v),args.data()+i,sizeof v);return v;}
template<class T> void put(T v) {std::memcpy(ret,&v,sizeof v);}
}
extern "C" void nativeInit(uint64_t id){nid=id;args.clear();}
extern "C" void nativePush64(uint64_t c){args.push_back(c);}
extern "C" int nativeExists(uint64_t id){return id!=missingNative;}
extern "C" uint64_t* nativeCall(){
    namespace n=rf::native;ret[0]=ret[1]=0;
    switch(nid){
    case n::playerRef:assert(args.empty());put(player);break;
    case n::playerIndex:assert(args.empty());break;
    case n::freeAim: assert(args.size()==2);if(targeted.valid()){*reinterpret_cast<Ref*>(args[1])=targeted;ret[0]=1;}break;
    case n::lockAim: assert(args.size()==2);break;
    case n::exists: case n::isPed:{assert(args.size()==2);auto r=get<Ref>(0);ret[0]=r==player||(npcExists&&r==npc);break;}
    case n::model:assert(args.size()==2);if(get<Ref>(0)==npc&&npcExists)ret[0]=npcModel;break;
    case n::coords:assert(args.size()==3);assert(args[2]==0);put(get<Ref>(0)==player?playerPos:npcPos);break;
    case n::add:assert(args.size()==3);blips[nextBlip]={get<Pos>(1),uint32_t(args[0]),0};ret[0]=nextBlip++;break;
    case n::sprite:assert(args.size()==3);assert(blips.count(int(args[0])));blips[int(args[0])].icon=uint32_t(args[1]);break;
    case n::move:assert(args.size()==3);if(blips.count(int(args[0]))){blips[int(args[0])].p=get<Pos>(1);ret[0]=1;}break;
    case n::blipExists:assert(args.size()==1);ret[0]=blips.count(int(args[0]));break;
    case n::remove:{assert(args.size()==1);auto* p=reinterpret_cast<uint64_t*>(args[0]);assert(p[1]==0);blips.erase(int(*p));*p=0;break;}
    default:assert(false&&"Unexpected native (no game entity mutations permitted)");
    }
    return ret;
}
static int32_t KEROSENE_CALL dir(void*,char* b,uint32_t cap){std::snprintf(b,cap,"%s",folder.c_str());return KEROSENE_OK;}
static KeroMenu KEROSENE_CALL menu(void*,const char*){return 1;}
static KeroItem KEROSENE_CALL toggle(void*,KeroMenu,const char*,const char*,int32_t,KeroToggleFn fn,void*){toggleFn=fn;return 1;}
static KeroItem KEROSENE_CALL info(void*,KeroMenu,const char*,const char*,KeroTextFn,void*){return 1;}
static KeroItem KEROSENE_CALL action(void*,KeroMenu,const char*,const char*,KeroActionFn,void*){return 1;}
static KeroItem KEROSENE_CALL integer(void*,KeroMenu,const char*,const char*,int32_t,int32_t,int32_t,int32_t,const char*,KeroIntFn,void*){return 1;}
static KeroHotkey KEROSENE_CALL key(void*,const KeroHotkeyDescV1* d){assert(d->key=='M');hotFn=d->callback;return 1;}
static KeroItem KEROSENE_CALL keyrow(void*,KeroMenu,KeroHotkey){return 1;}
static int32_t KEROSENE_CALL ticker(void*,KeroTickFn fn,void*){tickFn=fn;return KEROSENE_OK;}
static int32_t KEROSENE_CALL subscribe(void*,uint32_t t,KeroEventFn fn,void*){assert(t==KEROSENE_EVENT_EFFECTS_OFF);effectFn=fn;return 1;}
static uint32_t KEROSENE_CALL state(void*){return 0;}
static void KEROSENE_CALL note(void*,const char*){}
static int32_t KEROSENE_CALL setToggle(void*,KeroItem,int32_t){return KEROSENE_OK;}
int main(int argc,char** argv) {
    assert(argc==2);folder=argv[1];assert(std::filesystem::exists(folder));
    KeroseneApiV1 a{};a.size=sizeof a;a.abi_major=1;a.abi_minor=3;a.game_build=targetBuild;
    a.get_data_dir=dir;a.menu_create=menu;a.add_toggle=toggle;a.add_info=info;a.add_action=action;a.add_int=integer;
    a.register_hotkey=key;a.add_hotkey_row=keyrow;a.register_tick=ticker;a.subscribe=subscribe;
    a.get_state=state;a.notify=note;a.item_set_toggle=setToggle;
    KeroseneAddonInfoV1 i{};i.size=sizeof i;assert(kerosene_addon_info(&i)==KEROSENE_OK&&i.abi_minor==3);
    a.abi_minor=2;assert(kerosene_addon_init(&a)==KEROSENE_UNSUPPORTED_ABI);a.abi_minor=3;
    a.game_build=0;assert(kerosene_addon_init(&a)==0);toggleFn(nullptr,1);assert(!armed);kerosene_addon_shutdown();a.game_build=targetBuild;
    assert(kerosene_addon_init(&a)==0&&!armed);missingNative=n::coords;toggleFn(nullptr,1);assert(!armed);missingNative=0;
    toggleFn(nullptr,1);assert(armed);hotFn(nullptr,1,KEROSENE_HOTKEY_DOWN);assert(data.count()==1&&blips.size()==1);
    assert(blips.begin()->second.style==n::joaat("blip_style_friendly"));
    npcPos={500,300,10};tickFn(nullptr,.5);assert(blips.begin()->second.p.x==500);
    // Lost position stays where last observed, converts to a distinct point, and cannot silently follow a reused handle.
    npcExists=false;tickFn(nullptr,.5);assert(data.tags[0].state==State::Last&&blips.size()==1);
    assert(blips.begin()->second.style==n::joaat("blip_style_objective")&&blips.begin()->second.p.x==500);
    npcExists=true;npcPos={800,800,10};tickFn(nullptr,1);assert(blips.begin()->second.p.x==500);
    hotFn(nullptr,1,KEROSENE_HOTKEY_DOWN);assert(data.count()==2&&blips.size()==2);
    hotFn(nullptr,1,KEROSENE_HOTKEY_DOWN);assert(data.count()==1&&blips.size()==1);
    // Save/stop/restart: live IDs never persisted.
    effectFn(nullptr,nullptr);assert(!armed&&blips.empty());kerosene_addon_shutdown();
    assert(kerosene_addon_init(&a)==0&&!armed&&data.count()==1&&data.tags[0].state==State::Last);
    toggleFn(nullptr,1);tickFn(nullptr,.5);assert(blips.size()==1&&blips.begin()->second.p.x==500);
    onRemove(nullptr);assert(data.count()==0&&blips.empty());
    hotFn(nullptr,1,KEROSENE_HOTKEY_DOWN);assert(data.count()==1);npcModel++;
    tickFn(nullptr,.5);assert(data.tags[0].state==State::Last);
    onRemove(nullptr);
    hotFn(nullptr,1,KEROSENE_HOTKEY_DOWN); assert(data.tags[0].state==State::Live);
    tickFn(nullptr,.5);player={3,7};tickFn(nullptr,.5);assert(data.tags[0].state==State::Last);
    kerosene_addon_shutdown();assert(blips.empty());
    std::cout<<"PASS: actual addon callbacks and native cell layouts; build/native gating; move, loss, old point, toggle, restart, reuse/model change, remove, cleanup.\n";
}

#include "kerosene_addon.h"
#include "vehicle_capture.hpp"
#include <chrono>
#ifdef _WIN32
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#endif
namespace {
using namespace rf;
namespace c=rf::capture;
namespace n=rf::native;
constexpr uint32_t supportedBuild=1794606036u;
const KeroseneApiV1* api=nullptr;
std::filesystem::path folder;
bool enabled=false;
KeroItem toggle=0;
KeroHotkey hot=0;
char status[96]="Disabled";
uint32_t seq=0;
c::GetParts getParts(){
#ifdef _WIN32
    auto mod=GetModuleHandleW(L"ViceHook.dll");
    return mod?reinterpret_cast<c::GetParts>(GetProcAddress(mod,"getVehicleParts")):nullptr;
#else
    return nullptr; // unit tests use a mock injection into the production snapshot reader.
#endif
}
void say(const char* v){std::snprintf(status,sizeof status,"%s",v);if(api)api->notify(api->context,v);}
Ref aimedVehicle(){
    if(!nativeExists(n::playerIndex)||!nativeExists(n::freeAim))return {};
    alignas(16) Ref target{};
    if(n::call<bool>(n::freeAim,n::call<int>(n::playerIndex),uint64_t(reinterpret_cast<uintptr_t>(&target))))return target;
    return {};
}
void KEROSENE_CALL enable(void*,int32_t v){
    enabled=false;
    if(!v){say("Disabled");return;}
    if(folder.empty()||api->game_build!=supportedBuild||!getParts()||!nativeExists(n::freeAim)||!nativeExists(n::playerIndex)||!nativeExists(c::isVehicle)||!nativeExists(n::exists)||!nativeExists(n::model)){
        say("Unsupported game build, hook or data folder");api->item_set_toggle(api->context,toggle,0);return;
    }
    enabled=true;say("Enabled - aim at vehicle, Ctrl+Shift+V");
}
void KEROSENE_CALL onkey(void*,KeroHotkey,uint32_t ev){
    if(!enabled||ev!=KEROSENE_HOTKEY_DOWN||(api->get_state(api->context)&KEROSENE_STATE_MENU_OPEN))return;
    c::Snapshot s;
    if(!c::read(aimedVehicle(),getParts(),s)){say("No readable aimed vehicle. Try aiming outside WAiNK.");return;}
    auto t=std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::system_clock::now().time_since_epoch()).count();
    auto p=folder/("capture-"+std::to_string(t)+"-"+std::to_string(++seq)+".json");
    if(!c::write(p,s)){say("Capture could not be saved");return;}
    char message[96];std::snprintf(message,sizeof message,"Captured %zu fitted parts; kit unknown. Open RedFox Desktop.",s.parts.size());say(message);
}
void KEROSENE_CALL effects(void*,const KeroEventV1*){enabled=false;if(api&&toggle)api->item_set_toggle(api->context,toggle,0);}
void KEROSENE_CALL info(void*,char* out,uint32_t cap){std::snprintf(out,cap,"%s",status);}
}
KEROSENE_ADDON_MANIFEST("redfox.vehicle-capture","RedFox Vehicle Capture","0.2.0",3);
extern "C" {
KEROSENE_EXPORT int32_t KEROSENE_CALL kerosene_addon_info(KeroseneAddonInfoV1* o){
    if(!o||o->size<sizeof(*o))return KEROSENE_BAD_ARG;
    o->abi_major=1;o->abi_minor=3;o->flags=0;
    std::snprintf(o->id,sizeof o->id,"redfox.vehicle-capture");
    std::snprintf(o->name,sizeof o->name,"RedFox Vehicle Capture");
    std::snprintf(o->version,sizeof o->version,"0.2.0");return KEROSENE_OK;
}
KEROSENE_EXPORT int32_t KEROSENE_CALL kerosene_addon_init(const KeroseneApiV1* a){
    if(!a||a->abi_major!=1||a->abi_minor<3||!KEROSENE_API_HAS(a,add_hotkey_row))return KEROSENE_UNSUPPORTED_ABI;
    api=a;enabled=false;folder.clear();seq=0;
    char dir[1024]={};
    if(a->get_data_dir(a->context,dir,sizeof dir)==KEROSENE_OK&&dir[0]){
        auto p=std::filesystem::u8path(dir)/"captures";std::error_code ec;std::filesystem::create_directories(p,ec);if(!ec)folder=p;
    }
    auto ctx=a->context;auto page=a->menu_create(ctx,"RedFox Vehicle Capture");if(!page)return KEROSENE_ERROR;
    toggle=a->add_toggle(ctx,page,"Enable vehicle capture","Read an aimed vehicle without entering it; no change to the vehicle.",0,enable,nullptr);
    a->add_info(ctx,page,"Status","Capture files contain fitted parts, not verified kit/preset or empty slot data.",info,nullptr);
    KeroHotkeyDescV1 k{};k.size=sizeof k;k.id="capture";k.name="Capture aimed vehicle";k.description="Aim normally and press Ctrl+Shift+V. WAiNK integration is experimental and not implemented.";k.key='V';k.mods=KEROSENE_MOD_CTRL|KEROSENE_MOD_SHIFT;k.callback=onkey;
    hot=a->register_hotkey(ctx,&k);if(hot)a->add_hotkey_row(ctx,page,hot);
    return toggle&&hot&&a->subscribe(ctx,KEROSENE_EVENT_EFFECTS_OFF,effects,nullptr)>0?KEROSENE_OK:KEROSENE_ERROR;
}
KEROSENE_EXPORT void KEROSENE_CALL kerosene_addon_shutdown(){enabled=false;api=nullptr;}
}

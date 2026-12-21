#pragma once
#include "tracker.hpp"
#include <cstring>
#include <type_traits>

// These four public ViceHook exports are declared exactly as the SDK (sdk/vicehook/inc/main.h).
// No memory scanning, hooks of our own, or direct game memory access.
#if defined(_WIN32)
#define RF_IMPORT __declspec(dllimport)
#else
#define RF_IMPORT
#endif
extern "C" {
RF_IMPORT void nativeInit(uint64_t id);
RF_IMPORT void nativePush64(uint64_t cell);
RF_IMPORT uint64_t* nativeCall();
RF_IMPORT int nativeExists(uint64_t id);
}
namespace rf::native {
constexpr uint64_t playerRef=0x6471F11FF69D8A77ull, playerIndex=0x26A8372BB81C7A4Full,
    freeAim=0xF47CF152597E83EEull, lockAim=0x6637598F5199C222ull,
    exists=0xD1F0E9882BD42914ull, isPed=0xD225B15A307E896Eull,
    model=0x6DEF2C9A2589560Cull, coords=0x6C660BB25792A0F9ull,
    add=0x09692FFDAAB262ACull, sprite=0xF812ADA38B08B2CDull,
    move=0x1DC2B631B0098B0Aull, blipExists=0xBF7F4C4E327D05E8ull, remove=0xB8555AB50D3C3625ull;
template<class T> void push(T v) {
    static_assert(std::is_trivially_copyable_v<T> && sizeof(T)<=16,"native argument");
    uint64_t cells[2]={}; std::memcpy(cells,&v,sizeof v);
    nativePush64(cells[0]); if constexpr(sizeof(T)>8) nativePush64(cells[1]);
}
template<class R,class... A> R call(uint64_t n,A... a) {
    nativeInit(n); (push(a),...);
    const auto* r=nativeCall();
    if constexpr(!std::is_void_v<R>) {
        R out{}; if(r) { if constexpr(std::is_same_v<R,bool>) out=(r[0]&255)!=0; else std::memcpy(static_cast<void*>(&out),r,sizeof out); } return out;
    }
}
inline bool ready() {
    for(auto n:{playerRef,playerIndex,freeAim,exists,isPed,model,coords,add,sprite,move,blipExists,remove}) if(!nativeExists(n)) return false;
    return true;
}
inline bool entity(Ref r) { return r.valid()&&call<bool>(exists,r)&&call<bool>(isPed,r); }
inline uint64_t key(Ref r) {return call<uint64_t>(model,r);}
inline Pos position(Ref r) { auto p=call<Pos>(coords,r,0); p.pad=0; return p; }
inline Ref aim() {
    alignas(16) Ref r{};
    int p=call<int>(playerIndex);
    auto self=call<Ref>(playerRef);
    if(!self.valid()) return {};
    if(call<bool>(freeAim,p,uint64_t(reinterpret_cast<uintptr_t>(&r)))&&entity(r)&&!(r==self))return r;
    r={};
    if(nativeExists(lockAim)&&call<bool>(lockAim,p,uint64_t(reinterpret_cast<uintptr_t>(&r)))&&entity(r)&&!(r==self))return r;
    return {};
}
constexpr uint32_t joaat(const char* s) {
    uint32_t h=0; for(;*s;++s){ h+=uint8_t(*s); h+=h<<10; h^=h>>6; } h+=h<<3; h^=h>>11; h+=h<<15; return h;
}
inline bool hasBlip(int b) {return b>0&&call<bool>(blipExists,b);}
inline void removeBlip(int& b) {
    if(hasBlip(b)) {alignas(16) uint64_t cell[2]={uint32_t(b),0}; call<void>(remove,uint64_t(reinterpret_cast<uintptr_t>(cell)));}
    b=0;
}
inline int newBlip(Pos p,bool live) {
    int b=call<int>(add,joaat(live?"blip_style_friendly":"blip_style_objective"),p);
    if(!hasBlip(b)) return 0;
    call<void>(sprite,b,joaat(live?"blip_npc":"blip_objective"),0);
    return b;
}
}

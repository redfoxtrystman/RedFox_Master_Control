#pragma once
#include "scene_core.hpp"
#include <cstring>
#include <type_traits>
#include <vector>
#if defined(_WIN32)
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#define RF_IMPORT __declspec(dllimport)
#else
#define RF_IMPORT
#endif
extern "C" {
RF_IMPORT void nativeInit(uint64_t);
RF_IMPORT void nativePush64(uint64_t);
RF_IMPORT uint64_t* nativeCall();
RF_IMPORT int nativeExists(uint64_t);
}
namespace rfhold::native {
// GTA VI Xbox Series build 1.0.2.1, public ViceHook SDK, not GTA V hashes.
constexpr uint64_t player=0x6471F11FF69D8A77ull, playerIndex=0x26A8372BB81C7A4Full,
 aim=0xF47CF152597E83EEull, exists=0xD1F0E9882BD42914ull, ped=0xD225B15A307E896Eull,
 vehicle=0xA03313B33C26950Bull,model=0x6DEF2C9A2589560Cull,coords=0x6C660BB25792A0F9ull,
 freeze=0x294E68AB82610485ull,frozen=0xA848BFF0F7C2B682ull,population=0x492847A4521D779Dull,
 isPlayer=0x73934974EDACB3CBull,inVehicle=0xE2DA35F466854298ull,ownVehicle=0xE5D157829F6B52FEull,
 seat=0x8F49AC9944BF22DDull,maxPassengers=0xEA19D1F9563AA0E3ull,nearPeds=0x8173B594DC070A03ull,nearVehicles=0x05DEF27D30079634ull,
 fade=0x20D007B80AB8D37Full,switching=0xAD6886E212DF34E0ull,dead=0x18AFB44582A4E077ull;
constexpr std::array<uint64_t,6> densities={0x20E10293D13ADD21ull,0x5E3FC76785AA9EBCull,0x1DF591DA54F2AAC0ull,0x03D84ECC9F9C8B14ull,0x6F1E15F3E06E2BBBull,0xC729E2B501205689ull};
template<class T> void push(T v){static_assert(std::is_trivially_copyable_v<T>&&sizeof(T)<=16);uint64_t c[2]={};std::memcpy(c,&v,sizeof v);nativePush64(c[0]);if constexpr(sizeof(T)>8)nativePush64(c[1]);}
template<class R,class...A> R call(uint64_t n,A...a){nativeInit(n);(push(a),...);auto* p=nativeCall();if constexpr(!std::is_void_v<R>){R r{};if(p){if constexpr(std::is_same_v<R,bool>)r=(p[0]&255)!=0;else std::memcpy(static_cast<void*>(&r),p,sizeof r);}return r;}}
inline bool ready(){for(auto id:{player,playerIndex,aim,exists,ped,vehicle,model,coords,freeze,frozen,population,isPlayer,inVehicle,ownVehicle,seat,maxPassengers,nearPeds,nearVehicles,fade,switching,dead})if(!nativeExists(id))return false;return true;}
inline bool releaseReady(){for(auto id:{exists,model,ped,vehicle,freeze})if(!nativeExists(id))return false;return true;}
inline bool densityReady(){for(auto id:densities)if(!nativeExists(id))return false;return true;}
inline void quiet(){for(auto id:densities)call<void>(id,0.f);}
struct Game {
 bool exists(Ref r){return r.valid()&&call<bool>(native::exists,r);}
 bool frozen(Ref r){return call<bool>(native::frozen,r);}
 bool vehicle(Ref r){return call<bool>(native::vehicle,r);}
 bool ped(Ref r){return call<bool>(native::ped,r);}
 bool isPlayer(Ref r){return call<bool>(native::isPlayer,r);}
 bool inVehicle(Ref r){return call<bool>(native::inVehicle,r,0,0,0);}
 uint64_t population(Ref r){return call<uint64_t>(native::population,r);}
 uint64_t model(Ref r){return call<uint64_t>(native::model,r);}
 Pos position(Ref r){return call<Pos>(native::coords,r,0);}
 void freeze(Ref r,bool b){call<void>(native::freeze,r,int(b));}
 bool hasPlayer(Ref r){int max=call<int>(maxPassengers,r);if(max<0||max>32)return true;for(int s=-1;s<max;s++){Ref occ=call<Ref>(seat,r,s);if(exists(occ)&&isPlayer(occ))return true;}return false;}
 Ref self(){return call<Ref>(player);}
 Ref car(Ref r){return call<Ref>(ownVehicle,r,0);}
 bool contextOK(Ref r){return exists(r)&&!call<bool>(dead,r)&&!call<bool>(fade)&&!call<bool>(switching);}
 Ref aimed(){alignas(16)Ref r{};return call<bool>(aim,call<int>(playerIndex),uint64_t(reinterpret_cast<uintptr_t>(&r)))?r:Ref{};}
};
// Bounds-check the game-owned array returned by the public nearby-list natives.
// The managed layout is documented in Kerosene/src/game.cpp for this exact build.
// Windows uses a checked copy, never an unchecked dereference or memory scan.
inline bool copyReturned(uintptr_t p,void* out,size_t bytes){
 if(p<0x10000||p+bytes<p||!bytes)return false;
#ifdef _WIN32
 SIZE_T got=0;return ReadProcessMemory(GetCurrentProcess(),reinterpret_cast<void*>(p),out,bytes,&got)!=FALSE&&got==bytes;
#else
 // Native-call mocks supply valid arrays on the test host; no Linux game runtime.
 std::memcpy(out,reinterpret_cast<const void*>(p),bytes);return true;
#endif
}
inline bool nearby(uint64_t id,Ref self,std::vector<Ref>& out){
 alignas(16)uint64_t b[8]={};
 if(id==nearPeds)call<void>(id,self,uint64_t(reinterpret_cast<uintptr_t>(b)),-1);
 else if(id==nearVehicles)call<void>(id,self,uint64_t(reinterpret_cast<uintptr_t>(b)));
 else return false;
 uint64_t count=0;auto p=uintptr_t(b[0]);if(p>UINTPTR_MAX-0x28||!copyReturned(p+0x10,&count,sizeof count)||count>512)return false;
 if(count==0)return true;
 std::vector<Ref> rows(size_t(count),Ref{});
 if(!copyReturned(p+0x28,rows.data(),rows.size()*sizeof(Ref)))return false;
 out.insert(out.end(),rows.begin(),rows.end());return true;
}
}

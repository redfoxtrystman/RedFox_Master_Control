#pragma once
#include <array>
#include <cstddef>
#include <cmath>
#include <cstdint>
namespace rfhold {
struct Ref { uint64_t a=0,b=0; bool valid()const{return a||b;} bool operator==(Ref r)const{return a==r.a&&b==r.b;} };
struct Pos { float x=0,y=0,z=0,pad=0; };
static_assert(sizeof(Ref)==16&&sizeof(Pos)==16,"ViceHook two-cell values");
inline bool valid(Pos p){return std::isfinite(p.x)&&std::isfinite(p.y)&&std::isfinite(p.z)&&std::abs(p.x)<1e6&&std::abs(p.y)<1e6&&std::abs(p.z)<1e6;}
inline double distance(Pos a,Pos b){return std::hypot(std::hypot(double(a.x)-b.x,double(a.y)-b.y),double(a.z)-b.z);}
struct Subject {Ref ref{};uint64_t model=0;Pos pos{};bool vehicle=false;};
constexpr size_t limit=48;
// Own only the mutations we made. No raw entity handles are persisted.
struct Hold {
 std::array<Subject,limit> items{};size_t count=0;
 bool contains(Ref r)const{for(size_t i=0;i<count;i++)if(items[i].ref==r)return true;return false;}
 template<class Game> bool add(Game& g, Ref r, Ref player, Ref ownVehicle, bool scripted){
  if(count==limit||!r.valid()||r==player||r==ownVehicle||contains(r)||!g.exists(r)||g.frozen(r))return false;
  bool veh=g.vehicle(r),ped=g.ped(r);
  if((!veh&&!ped)||(ped&&(g.isPlayer(r)||g.inVehicle(r)))||(!scripted&&g.population(r)==7))return false;
  if(veh&&g.hasPlayer(r))return false;
  const auto model=g.model(r);const auto pos=g.position(r);
  if(!model||!valid(pos))return false;
  // Record before calling: if the game applies its setter on a later tick we can still release it.
  items[count++]={r,model,pos,veh};g.freeze(r,true);return true;
 }
 template<class Game> void releaseOne(Game& g,size_t i){
  const auto s=items[i];
  // Ref + model + type: do not thaw a different model on a reused handle.
  // Position may deliberately change while held, so never require the old coordinates.
  if(g.exists(s.ref)&&g.model(s.ref)==s.model&&g.vehicle(s.ref)==s.vehicle&&
     (s.vehicle||g.ped(s.ref)))
       g.freeze(s.ref,false);
  items[i]=items[--count];items[count]={};
 }
 template<class Game> void release(Game& g){while(count)releaseOne(g,count-1);}
 template<class Game> void maintain(Game& g,Ref player,Ref car){
  for(size_t i=0;i<count;){
   const auto s=items[i];
   if(!g.exists(s.ref)||g.model(s.ref)!=s.model||g.vehicle(s.ref)!=s.vehicle){
    items[i]=items[--count];items[count]={};continue;
   }
   if(s.ref==player||s.ref==car||(s.vehicle&&g.hasPlayer(s.ref))){releaseOne(g,i);continue;}
   ++i;
  }
 }
};
}

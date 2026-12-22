#include "../src/scene_core.hpp"
#include <cassert>
#include <map>
#include <iostream>
using namespace rfhold;
struct Mock {
 struct E {bool veh=false,player=false,inCar=false,hasPlayer=false,frozen=false;uint64_t model=1,pop=1;Pos p{1,2,3,0};};
 std::map<uint64_t,E> all;
 int mutations=0;
 bool exists(Ref r){return all.count(r.a)>0;}
 bool vehicle(Ref r){return all.at(r.a).veh;}
 bool ped(Ref r){return !vehicle(r);}
 bool isPlayer(Ref r){return all.at(r.a).player;}
 bool inVehicle(Ref r){return all.at(r.a).inCar;}
 bool hasPlayer(Ref r){return all.at(r.a).hasPlayer;}
 bool frozen(Ref r){return all.at(r.a).frozen;}
 uint64_t model(Ref r){return all.at(r.a).model;}
 uint64_t population(Ref r){return all.at(r.a).pop;}
 Pos position(Ref r){return all.at(r.a).p;}
 void freeze(Ref r,bool v){all.at(r.a).frozen=v;++mutations;}
};
Ref r(uint64_t a){return {a,1};}
int main(){
 Mock g;Hold h;for(uint64_t i=1;i<=100;i++)g.all[i]={};
 g.all[1].player=true;g.all[2].veh=true;g.all[3].frozen=true;g.all[4].pop=7;g.all[5].inCar=true;g.all[6].veh=true;g.all[6].hasPlayer=true;
 for(uint64_t i=1;i<=6;i++)assert(!h.add(g,r(i),r(1),r(2),false));
 assert(g.mutations==0);
 assert(h.add(g,r(7),r(1),r(2),false));assert(!h.add(g,r(7),r(1),r(2),false));
 assert(h.count==1&&g.all[7].frozen);
 g.all[101]={};h.maintain(g,r(1),r(2));assert(!g.all[101].frozen&&h.count==1);
 g.all[7].p={200,300,400,0};h.release(g);assert(!g.all[7].frozen&&g.all[3].frozen);
 assert(h.add(g,r(4),r(1),r(2),true));h.release(g);
 g.all[7].veh=true;assert(h.add(g,r(7),r(1),r(2),false));h.maintain(g,r(1),r(7));assert(!h.count&&!g.all[7].frozen);
 assert(h.add(g,r(8),r(1),r(2),false));g.all[8].model=7;h.maintain(g,r(1),r(2));assert(!h.count&&g.all[8].frozen);
 for(uint64_t i=9;i<=100;i++)h.add(g,r(i),r(1),r(2),false);
 assert(h.count==limit);h.release(g);assert(!h.count);
 for(uint64_t i=9;i<=100;i++)assert(!g.all[i].frozen);
 std::cout<<"PASS: one-shot limit, pre-frozen/player/vehicle safety, mission opt-in, relocated release, reuse refusal, no new-subject accumulation.\n";
}

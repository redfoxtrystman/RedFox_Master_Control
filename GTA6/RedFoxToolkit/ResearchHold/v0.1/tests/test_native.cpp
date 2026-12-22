#include <algorithm>
#include "../src/scene_native.hpp"
#include <cassert>
#include <iostream>
#include <map>
using namespace rfhold;namespace n=rfhold::native;
static std::vector<uint64_t> args;static uint64_t id,ret[2];static std::array<uint64_t,9> managed{};
extern "C" void nativeInit(uint64_t n){id=n;args.clear();ret[0]=ret[1]=0;}
extern "C" void nativePush64(uint64_t x){args.push_back(x);}
extern "C" int nativeExists(uint64_t){return 1;}
extern "C" uint64_t* nativeCall(){
 if(id==n::nearPeds||id==n::nearVehicles){assert(args[0]==1&&args[1]==9);assert(args.size()==(id==n::nearPeds?4:3));if(id==n::nearPeds)assert(uint32_t(args[3])==uint32_t(-1));auto* out=reinterpret_cast<uint64_t*>(args[2]);out[0]=reinterpret_cast<uintptr_t>(managed.data());}
 else if(id==n::player){ret[0]=1;ret[1]=9;}else if(id==n::freeze){assert(args.size()==3&&args[0]==5&&args[1]==7&&args[2]==1);}
 else if(std::find(n::densities.begin(),n::densities.end(),id)!=n::densities.end()){assert(args.size()==1&&args[0]==0);}
 else assert(false);
 return ret;
}
int main(){
 assert(n::ready()&&n::densityReady());n::Game g;auto self=g.self();assert(self.a==1&&self.b==9);
 managed[2]=2;managed[5]=5;managed[6]=7;managed[7]=8;managed[8]=11;
 std::vector<Ref> refs;assert(n::nearby(n::nearPeds,self,refs)&&refs.size()==2&&refs[0].a==5&&refs[1].b==11);
 managed[2]=513;assert(!n::nearby(n::nearVehicles,self,refs)&&refs.size()==2);
 managed[2]=0;assert(n::nearby(n::nearVehicles,self,refs)&&refs.size()==2);
 g.freeze({5,7},true);n::quiet();std::cout<<"PASS: native argument cells, managed-list length check, and density calls.\n";
}

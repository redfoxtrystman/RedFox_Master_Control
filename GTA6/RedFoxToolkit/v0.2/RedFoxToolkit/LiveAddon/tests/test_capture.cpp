#include "../src/vehicle_capture.hpp"
#include <cassert>
#include <iostream>
using namespace rf;
namespace {
uint64_t id=0,ret[2]={},model=0xDEADBEEF12345678ull;
std::vector<uint64_t> args;
bool alive=true,vehicle=true,conflict=false;
int mode=0;
}
extern "C" void nativeInit(uint64_t n){id=n;args.clear();}
extern "C" void nativePush64(uint64_t v){args.push_back(v);}
extern "C" int nativeExists(uint64_t){return 1;}
extern "C" uint64_t* nativeCall(){
    ret[0]=ret[1]=0;
    if(id==native::exists||id==capture::isVehicle||id==native::model){
        assert(args.size()==2&&args[0]==2&&args[1]==7);
        ret[0]=id==native::exists?uint64_t(alive):id==capture::isVehicle?uint64_t(vehicle):model;
    }else if(id==capture::itemSlot){assert(args.size()==1);ret[0]=conflict?10:args[0]+100;}
    else assert(false);
    return ret;
}
int parts(Ref ref,uint32_t* buf,int cap){
    assert(ref.a==2&&ref.b==7);
    if(mode==1)return 0;
    if(mode==2)return 5000;
    if(mode==3){if(cap<600)return 600;for(int i=0;i<600;++i)buf[i]=uint32_t(i+1);return 600;}
    assert(cap>=3);buf[0]=1;buf[1]=2;buf[2]=1;return 3;
}
int main(int argc,char**argv){
    assert(argc==2);capture::Snapshot s;Ref ref{2,7};
    assert(capture::read(ref,parts,s)&&s.parts.size()==2&&s.filledSlots.size()==2);
    auto file=std::filesystem::path(argv[1])/"capture.json";
    assert(capture::write(file,s)&&!capture::write(file,s));
    conflict=true;assert(capture::read(ref,parts,s)&&s.ambiguous&&s.filledSlots.empty());
    conflict=false;mode=3;assert(capture::read(ref,parts,s)&&s.parts.size()==600);
    mode=1;assert(!capture::read(ref,parts,s));mode=2;assert(!capture::read(ref,parts,s));
    mode=0;vehicle=false;assert(!capture::read(ref,parts,s));vehicle=true;alive=false;assert(!capture::read(ref,parts,s));
    std::cout<<"PASS: vehicle part capture, resizing, ambiguous slots, stale/invalid vehicle, no overwrite.\n";
}

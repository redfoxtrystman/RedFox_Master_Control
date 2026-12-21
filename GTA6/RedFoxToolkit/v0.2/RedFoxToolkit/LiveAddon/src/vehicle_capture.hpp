#pragma once
#include "native_bridge.hpp"
#include <algorithm>
#include <vector>
#include <map>
#include <iomanip>
namespace rf::capture {
constexpr uint64_t isVehicle=0xA03313B33C26950Bull;
constexpr uint64_t itemSlot=0xAC7E989CA0303B7Aull;
struct Snapshot {
    uint64_t model=0;
    std::vector<uint32_t> parts;
    std::map<uint32_t,uint32_t> filledSlots;
    bool ambiguous=false;
};
using GetParts = int(*)(Ref,uint32_t*,int);
// The public SDK reports the count even if the first buffer was too small.
inline bool read(Ref r, GetParts get, Snapshot& out) {
    out={};
    if(!get||!r.valid()||!nativeExists(native::exists)||!nativeExists(isVehicle)||!nativeExists(native::model))return false;
    if(!native::call<bool>(native::exists,r)||!native::call<bool>(isVehicle,r))return false;
    auto model=native::key(r);if(!model)return false;
    std::vector<uint32_t> parts(512);
    int count=get(r,parts.data(),int(parts.size()));
    if(count>4096||count<=0)return false; // refuse empty or unexpectedly huge instead of saving a false complete snapshot
    if(count>int(parts.size())){parts.resize(size_t(count));count=get(r,parts.data(),int(parts.size()));}
    if(count<=0||count>int(parts.size()))return false;
    parts.resize(size_t(count));
    if(std::find(parts.begin(),parts.end(),0)!=parts.end())return false;
    std::sort(parts.begin(),parts.end());
    parts.erase(std::unique(parts.begin(),parts.end()),parts.end());
    if(!native::call<bool>(native::exists,r)||native::key(r)!=model)return false;
    out.model=model;out.parts=parts;
    if(nativeExists(itemSlot)){
        for(auto p:parts){
            auto slot=native::call<uint32_t>(itemSlot,uint64_t(p));
            if(!slot||slot==p)continue;
            auto it=out.filledSlots.find(slot);
            if(it!=out.filledSlots.end()&&it->second!=p){out.ambiguous=true;}
            else out.filledSlots[slot]=p;
        }
    }
    if(out.ambiguous)out.filledSlots.clear(); // all parts remain in the raw snapshot; never choose between conflicting slot candidates.
    return true;
}
inline bool write(const std::filesystem::path& p,const Snapshot& s){
    if(!s.model||s.parts.empty())return false;
    std::error_code ec;
    if(std::filesystem::exists(p,ec)||ec)return false;
    auto tmp=p;tmp+=".tmp";
    if(std::filesystem::exists(tmp,ec)||ec)return false;
    std::ofstream o(tmp);if(!o)return false;
    o<<"{\n\"schema\":\"redfox.vehicle.capture.v1\",\n\"model\":\""<<std::hex<<std::setw(16)<<std::setfill('0')<<s.model<<"\",\n\"kit\":null,\n\"preset\":null,\n\"filled_slots\":{";
    bool first=true;for(auto kv:s.filledSlots){if(!first)o<<',';first=false;o<<'"'<<std::setw(8)<<kv.first<<"\":\""<<std::setw(8)<<kv.second<<'"';}
    o<<"},\n\"parts\":[";first=true;
    for(auto v:s.parts){if(!first)o<<',';first=false;o<<'"'<<std::setw(8)<<v<<'"';}
    o<<"],\n\"complete\":false,\n\"ambiguous_slots\":"<<(s.ambiguous?"true":"false")<<"\n}\n";
    o.flush();o.close();if(!o)return false;
    std::filesystem::rename(tmp,p,ec);return !ec;
}
}

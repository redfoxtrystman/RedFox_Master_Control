#pragma once
#include <array>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <ctime>
#include <filesystem>
#include <fstream>
#include <iomanip>
#include <string>
#include <sstream>
#include <system_error>

namespace rf {
constexpr int capacity=8;
struct Ref { uint64_t a=0,b=0; bool valid() const {return a||b;} bool operator==(const Ref& o) const {return a==o.a&&b==o.b;} };
struct Pos { float x=0,y=0,z=0,pad=0; };
static_assert(sizeof(Ref)==16 && sizeof(Pos)==16,"two VM cells");
inline bool good(Pos p) { return (p.x!=0||p.y!=0||p.z!=0)&&std::isfinite(p.x)&&std::isfinite(p.y)&&std::isfinite(p.z)&&std::abs(p.x)<1000000&&std::abs(p.y)<1000000&&std::abs(p.z)<1000000; }
inline double dist(Pos a,Pos b) { return std::hypot(std::hypot(double(a.x)-b.x,double(a.y)-b.y),double(a.z)-b.z); }
enum class State { Empty, Live, Last };
struct Tag {
    State state=State::Empty; Ref ref{}; uint64_t model=0; Pos pos{};
    int64_t observed=0; int blip=0; double retry=0;
};
struct Store {
    std::array<Tag,capacity> tags{};
    int find(Ref r) const { for(int i=0;i<capacity;++i) if(tags[i].state==State::Live&&tags[i].ref==r) return i; return -1; }
    int empty() const { for(int i=0;i<capacity;++i) if(tags[i].state==State::Empty) return i; return -1; }
    int count() const { int n=0; for(const auto& t:tags) n+=t.state!=State::Empty; return n; }
    bool mark(int i,Ref r,uint64_t model,Pos p,int64_t at) {
        if(i<0||i>=capacity||tags[i].state!=State::Empty||!r.valid()||!model||!good(p)||find(r)>=0) return false;
        tags[i]={State::Live,r,model,p,at,0,0}; return true;
    }
    bool update(int i,Ref r,uint64_t model,Pos p,int64_t at) {
        if(i<0||i>=capacity) return false;
        auto& t=tags[i]; if(t.state!=State::Live||!(t.ref==r)||!model||model!=t.model||!good(p)) return false;
        t.pos=p; t.observed=at; return true;
    }
    void lose(int i) {
        auto& t=tags[i]; if(t.state==State::Live) { t.state=State::Last; t.ref={}; t.retry=0; }
    }
    void erase(int i) { tags[i]={}; }
    // Persist coordinates and model only. Handles and game-owned blip IDs never cross a process boundary.
    bool save(const std::filesystem::path& p) const {
        auto tmp=p; tmp += ".tmp";
        std::ofstream o(tmp,std::ios::trunc);
        if(!o) return false;
        o<<"REDFOX_TRACKER_V1\n"<<std::setprecision(9);
        for(int i=0;i<capacity;++i) {
            const auto& t=tags[i]; if(t.state==State::Empty) continue;
            o<<i+1<<' '<<t.model<<' '<<t.pos.x<<' '<<t.pos.y<<' '<<t.pos.z<<' '<<t.observed<<'\n';
        }
        o.flush(); o.close(); if(!o) return false;
        std::error_code ec; std::filesystem::rename(tmp,p,ec); return !ec;
    }
    bool load(const std::filesystem::path& p) {
        std::error_code ec; bool exists=std::filesystem::exists(p,ec);
        if(ec) return false;
        if(!exists) { tags={}; return true; }
        std::ifstream in(p); std::string header;
        if(!std::getline(in,header)||header!="REDFOX_TRACKER_V1") return false;
        Store next;
        std::string line; int rows=0;
        while(std::getline(in,line)) {
            if(line.empty()||++rows>capacity) return false;
            std::istringstream ss(line); int i=0; Tag t; std::string extra;
            if(!(ss>>i>>t.model>>t.pos.x>>t.pos.y>>t.pos.z>>t.observed)||ss>>extra) return false;
            if(i<1||i>capacity||!t.model||!good(t.pos)||t.observed<0||next.tags[i-1].state!=State::Empty) return false;
            t.state=State::Last; next.tags[i-1]=t;
        }
        if(in.bad()) return false;
        tags=next.tags; return true;
    }
};
}

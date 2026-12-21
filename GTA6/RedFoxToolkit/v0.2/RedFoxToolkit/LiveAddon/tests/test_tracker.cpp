#include "../src/tracker.hpp"
#include <cassert>
#include <iostream>
#include <limits>
int main(int argc,char** argv) {
    using namespace rf; assert(argc==2);
    auto p=std::filesystem::path(argv[1])/"core.txt";
    Store s;
    for(int i=0;i<capacity;++i) assert(s.mark(i,{uint64_t(i+1),99},0x12345678DEADBEEFull,{float(i+1),20,5},500));
    assert(s.count()==8&&s.empty()==-1);
    Store dupe;assert(dupe.mark(0,{1,2},3,{1,2,3},50));assert(!dupe.mark(1,{1,2},3,{1,2,3},50));
    assert(!s.mark(0,{100,99},5,{1,2,3},100));
    assert(!s.update(0,{1,98},s.tags[0].model,{2,4,5},501));
    assert(!s.update(0,{1,99},4,{2,4,5},501));
    assert(!s.update(0,{1,99},s.tags[0].model,{NAN,4,5},501));
    assert(s.update(0,{1,99},s.tags[0].model,{2,4,5},501));
    s.lose(0);assert(s.tags[0].state==State::Last&&!s.tags[0].ref.valid());
    assert(!s.update(0,{1,99},s.tags[0].model,{3,4,5},502));
    s.tags[1].blip=123;assert(s.save(p));
    Store restored;assert(restored.load(p));assert(restored.count()==8);
    for(auto& t:restored.tags)assert(t.state==State::Last&&!t.ref.valid()&&!t.blip&&t.model==0x12345678DEADBEEFull);
    assert(restored.tags[0].pos.x==2);
    restored.erase(0);assert(restored.save(p));Store next;assert(next.load(p)&&next.count()==7);
    {std::ofstream o(p);o<<"REDFOX_TRACKER_V1\n1 broken";} 
    assert(!next.load(p)&&next.count()==7);
    std::cout<<"PASS: 8 slots, duplicate protection, handle/model checks, invalid data, lost state, restart, removal, corrupt file protection.\n";
}

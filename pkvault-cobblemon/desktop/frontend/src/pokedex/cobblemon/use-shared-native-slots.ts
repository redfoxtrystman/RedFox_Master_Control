import React from 'react';
import { customInstance, type ResponseBack } from '../../data/mutator/custom-instance';
import { useSettingsGet } from '../../data/sdk/settings/settings.gen';
export type SharedEntry={id:string;speciesId:string;sharedBoxId:string;sharedSlot:number;worldPath:string;playerId:string;pending?:boolean;level?:number;shiny?:boolean;iconKey?:string;storedIcon?:{url:string;pixels:number};storedIconFile?:string};
export const useSharedNativeSlots=(enabled:boolean)=>{
    const desktop=useSettingsGet().data?.data.isDesktop===true;
    const [entries,setEntries]=React.useState<SharedEntry[]>([]);
    React.useEffect(()=>{
        if(!enabled||!desktop)return;
        let active=true;
        let timer:ReturnType<typeof setTimeout>|undefined;
        const controller=new AbortController();
        const poll=async()=>{
            try{
                const response=await customInstance<ResponseBack<string>>('/api/cobblemon/shared-bank',{method:'GET',signal:controller.signal});
                const rows:unknown=JSON.parse(response.data);
                if(active&&Array.isArray(rows))setEntries(rows.filter((v):v is SharedEntry=>!!v&&typeof v.id==='string'&&typeof v.sharedBoxId==='string'&&Number.isSafeInteger(v.sharedSlot)));
            }catch{/* Keep last verified occupancy; backend remains authoritative. */}
            finally{if(active)timer=setTimeout(poll,2500);}
        };
        void poll();
        return ()=>{active=false;controller.abort();if(timer)clearTimeout(timer);};
    },[enabled,desktop]);
    return enabled&&desktop?entries:[];
};

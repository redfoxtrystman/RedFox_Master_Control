import React from 'react';
import { Stack, Text } from '@mantine/core';
import { customInstance, type ResponseBack } from '../../data/mutator/custom-instance';
import { useSettingsGet } from '../../data/sdk/settings/settings.gen';
import { UIStorageItemBase } from '../../ui/storage/storage-item/base/ui-storage-item-base';
import { CobblemonDexIcon } from './cobblemon-dex-icon';
import { useCobblemonDex } from './cobblemon-dex-state';
type SharedEntry={id:string;speciesId:string;sharedBoxId:string;sharedSlot:number;worldPath:string;playerId:string;pending?:boolean;level?:number;shiny?:boolean;iconKey?:string};
const PcMime='application/x-pkvault-cobblemon-pc';
const BankMime='application/x-pkvault-cobblemon-bank';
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
export const CobblemonSharedCell:React.FC<{entry:SharedEntry}>=({entry})=>{
    const {snapshot,worldPath,selection,setSelection,moving}=useCobblemonDex();
    const compatible=worldPath===entry.worldPath&&snapshot?.playerId===entry.playerId&&!!snapshot?.offlineBankEnabled&&!entry.pending;
    const name=snapshot?.species.find(s=>s.id===entry.speciesId)?.name??entry.speciesId;
    return <UIStorageItemBase label={name+' · Cobblemon only'} selected={selection?.origin==='bank'&&selection.id===entry.id}
        draggable={compatible&&!moving}
        onDragStart={e=>{if(compatible){setSelection({origin:'bank',id:entry.id});e.dataTransfer.setData(BankMime,entry.id);}}}
        onClick={()=>{if(compatible)setSelection({origin:'bank',id:entry.id});}}>
        <Stack align='center' gap={0}><CobblemonDexIcon icon={snapshot?.icons.get(entry.iconKey??entry.speciesId)} revealed/>
            <Text size='xs'>Lv. {entry.level??'?'} {entry.shiny?'★':''}</Text><Text size='xs' c='dimmed'>Cobblemon</Text></Stack>
    </UIStorageItemBase>;
};
export const CobblemonSharedDropTarget:React.FC<React.PropsWithChildren<{boxId:string;slot:number}>>=({boxId,slot,children})=>{
    const {snapshot,selection,bankTransfer,moving}=useCobblemonDex();
    const deposit=(id:string)=>{
        const source=snapshot?.entries.find(e=>e.id===id&&e.box>=0);
        if(source&&snapshot?.offlineBankEnabled&&!moving)void bankTransfer('DEPOSIT',id,source.box,source.slot,boxId,slot);
    };
    return <div style={{display:'contents'}}
        onDragOverCapture={e=>{if(e.dataTransfer.types.includes(PcMime)&&snapshot?.offlineBankEnabled&&!moving){e.preventDefault();e.stopPropagation();}}}
        onDropCapture={e=>{const id=e.dataTransfer.getData(PcMime);if(id){e.preventDefault();e.stopPropagation();deposit(id);}}}
        onClickCapture={e=>{if(selection?.origin==='pc'&&snapshot?.offlineBankEnabled&&!moving){e.preventDefault();e.stopPropagation();deposit(selection.id);}}}>
        {children}
    </div>;
};

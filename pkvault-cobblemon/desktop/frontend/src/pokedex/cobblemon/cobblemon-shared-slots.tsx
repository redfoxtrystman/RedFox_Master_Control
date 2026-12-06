import React from 'react';
import { CobblemonStorageItem } from './cobblemon-storage-item';
import { useCobblemonDex } from './cobblemon-dex-state';
import type { SharedEntry } from './use-shared-native-slots';
export const CobblemonSharedCell:React.FC<{entry:SharedEntry}>=({entry})=>{
    const {selection,setSelection}=useCobblemonDex();
    return <CobblemonStorageItem entry={entry} container={{type:'main-item',boxId:entry.sharedBoxId}} slot={entry.sharedSlot}
        selected={selection?.origin==='bank'&&selection.id===entry.id}
        onClick={()=>setSelection(selection?.id===entry.id?undefined:{origin:'bank',id:entry.id})}/>;
};
export const CobblemonSharedDropTarget:React.FC<React.PropsWithChildren<{boxId:string;slot:number}>>=({boxId,slot,children})=>
    <div style={{display:'contents'}} data-native-box={boxId} data-native-slot={slot}>{children}</div>;

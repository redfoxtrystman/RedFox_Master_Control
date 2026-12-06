import React from 'react';
import { UIStorageItem } from '../../ui/storage/storage-item/ui-storage-item';
import { UIStorageItemIcons } from '../../ui/storage/storage-item/ui-storage-item-icons';
import { UIStorageItemPlaceholder } from '../../ui/storage/storage-item/placeholder/ui-storage-item-placeholder';
import { useCurrentStorage } from '../../storage/panel/storage-panel-context';
import type { MoveContainerValue } from '../../storage/move/move-container-fns';
import { nativeId } from './native-move-adapter';
import { CobblemonDexIcon } from './cobblemon-dex-icon';
import { useCobblemonDex, type PcEntry } from './cobblemon-dex-state';
type DisplayEntry=Pick<PcEntry,'id'|'speciesId'|'level'|'iconKey'|'shiny'> & {storedIcon?:{url:string;pixels:number};storedIconFile?:string;worldPath?:string};
export const CobblemonStorageItem:React.FC<{entry:DisplayEntry;container:MoveContainerValue;slot:number;selected?:boolean;onClick:()=>void}>=({entry,container,slot,selected,onClick})=>{
    const {snapshot}=useCobblemonDex();
    const {storageIndex}=useCurrentStorage();
    const name=snapshot?.species.find(s=>s.id===entry.speciesId)?.name??entry.speciesId.split(':').pop()??entry.speciesId;
    return <div style={{display:'contents'}} data-native-box={container.boxId} data-native-slot={slot} data-native-occupied='true'>
        <UIStorageItem id={nativeId(entry.id)} nodeId={'storage-item-'+storageIndex+'-'+slot} container={container}
            slot={slot} globalOrder={storageIndex*1000+slot} name={name.toUpperCase()} level={entry.level??0}
            selected={selected} onClick={onClick} selectFromPreviousSelected={()=>{}}
            icons={<UIStorageItemIcons level={entry.level} isShiny={entry.shiny}/>}>
            <CobblemonDexIcon icon={entry.storedIcon??snapshot?.icons.get(entry.iconKey??'owned:'+entry.id)} file={entry.storedIconFile??snapshot?.iconFiles.get(entry.iconKey??'owned:'+entry.id)} world={entry.worldPath} revealed/>
        </UIStorageItem>
    </div>;
};
export const CobblemonEmptySlot:React.FC<{container:MoveContainerValue;slot:number}>=({container,slot})=>{
    const {storageIndex}=useCurrentStorage();
    return <div style={{display:'contents'}} data-native-box={container.boxId} data-native-slot={slot}>
        <UIStorageItemPlaceholder nodeId={'storage-item-'+storageIndex+'-'+slot} container={container} slot={slot} globalOrder={storageIndex*1000+slot}/>
    </div>;
};

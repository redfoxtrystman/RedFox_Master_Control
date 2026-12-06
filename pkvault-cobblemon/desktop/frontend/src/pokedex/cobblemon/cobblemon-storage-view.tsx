import React from 'react';
import { Alert, Button, EmptyState, Group, Stack, Tabs, Text } from '@mantine/core';
import { PackageOpenIcon } from 'lucide-react';
import { BoxType } from '../../data/sdk/model';
import { StoragePanelGameList } from '../../storage/panel/game-list/storage-panel-game-list';
import { UIStoragePanelBoxList } from '../../ui/storage/storage-panel/box-list/ui-storage-panel-box-list';
import { UIStoragePanel } from '../../ui/storage/storage-panel/ui-storage-panel';
import { UIStoragePanelFooter } from '../../ui/storage/storage-panel/ui-storage-panel-footer';
import { UIStorageItemBase } from '../../ui/storage/storage-item/base/ui-storage-item-base';
import { useCobblemonDex } from './cobblemon-dex-state';
import { CobblemonDexIcon } from './cobblemon-dex-icon';

export const CobblemonStorageView: React.FC<{path:string}> = ({path}) => {
    const {snapshot:loaded,error,worldPath,connect,selection,setSelection,movePokemon,bankTransfer,moving,moveError}=useCobblemonDex();
    const snapshot=worldPath===path?loaded:undefined;
    const [box,setBox]=React.useState('-1');
    React.useEffect(()=>{if(worldPath!==path)connect(path);},[path,worldPath,connect]);
    const current=snapshot?.boxes.find(b=>String(b.index)===box)??snapshot?.boxes[0];
    const entries=snapshot?.entries.filter(e=>e.box===current?.index)??[];
    const selected=snapshot?.entries.find(e=>selection?.origin==='pc'&&e.id===selection.id);
    const place=(slot:number,origin:'pc'|'bank',id:string)=>{
        if(!snapshot||!current||moving||entries.some(e=>e.slot===slot)||(!snapshot.pcAvailable&&current.index>=0))return;
        if(origin==='bank'){
            if(current.index>=0&&snapshot.offlineBankEnabled)void bankTransfer('WITHDRAW',id,current.index,slot);
            return;
        }
        const source=snapshot.entries.find(x=>x.id===id);
        if(source)void movePokemon(source,current.index,slot);
    };
    return <UIStoragePanel
        gameTabs={<StoragePanelGameList />}
        header={<UIStoragePanelBoxList
            value={current?String(current.index):''}
            data={snapshot?.boxes.map(b=>({id:String(b.index),label:b.name,type:b.index===-1?BoxType.Party:BoxType.Box}))??[]}
            onSelect={setBox}
            renderTab={({item,selected},{reduce})=><Tabs.Tab key={item.id} value={item.id} py={0} onClick={reduce}><Text component={selected?'b':undefined} textWrap='nowrap'>{item.label}</Text></Tabs.Tab>}
            renderExpanded={(data,{reduce})=>data.map(({item,selected})=><Button key={item.id} variant={selected?'filled':'default'} onClick={()=>{setBox(item.id);reduce();}}>{item.label}</Button>)}
            advancedActionSort={<Text size='sm'>Native sorting is not implemented yet.</Text>}
            advancedDexSync={<Text size='sm'>Cobblemon Pokédex refreshes from the world.</Text>}/>}
        footer={<Stack gap={2}><UIStoragePanelFooter boxSize={current?.index===-1?6:30} pkmCount={entries.length} pkmTotalCount={snapshot?.entries.length??0}/>
            <Text size='xs' truncate title={worldPath}>{snapshot?.worldLive?'Live world':'Saved PC'} · {worldPath}</Text></Stack>}>
        {snapshot?.worldNotice && <Alert color='blue'>{snapshot.worldNotice}</Alert>}
        {worldPath===path && error && <Alert color='red'>{error}</Alert>}
        {moveError && <Alert color='red'>{moveError}</Alert>}
        {!snapshot && !error && <Text>Select a Minecraft world in Saves.</Text>}
        {snapshot && <>
            <Group gap='sm' mx='auto' pos='relative' w='fit-content' style={{display:'grid',gridTemplateColumns:'repeat(6,1fr)'}}>
                {Array.from({length:current?.index===-1?6:30},(_,slot)=>{
                    const entry=entries.find(e=>e.slot===slot);
                    const species=snapshot.species.find(s=>s.id===entry?.speciesId);
                    return <UIStorageItemBase key={slot} label={entry?species?.name??entry.speciesId:undefined}
                        selected={!!entry&&selection?.origin==='pc'&&selection.id===entry.id}
                        draggable={!!entry&&!moving}
                        onDragStart={e=>{if(entry){setSelection({origin:'pc',id:entry.id});e.dataTransfer.setData('application/x-pkvault-cobblemon-pc',entry.id);}}}
                        onDragOver={e=>{if(!entry&&!moving)e.preventDefault();}}
                        onDrop={e=>{e.preventDefault();const bank=e.dataTransfer.getData('application/x-pkvault-cobblemon-bank');const pc=e.dataTransfer.getData('application/x-pkvault-cobblemon-pc');if(bank)place(slot,'bank',bank);else if(pc)place(slot,'pc',pc);}}
                        onClick={()=>{if(entry)setSelection({origin:'pc',id:entry.id});else if(selection)place(slot,selection.origin,selection.id);}}
                        aria-label={entry?species?.name??entry.speciesId:'Empty slot '+(slot+1)}>
                        {entry?<Stack align='center' gap={0}><CobblemonDexIcon icon={snapshot.icons.get(entry.iconKey??entry.speciesId)} revealed/><Text size='xs'>Lv. {entry.level??'?'} {entry.shiny?'★':''}</Text></Stack>:null}
                    </UIStorageItemBase>;
                })}
                {entries.length===0&&<EmptyState size='sm' icon={<PackageOpenIcon/>} title='Box is empty' style={{position:'absolute',left:'50%',top:'50%',transform:'translate(-50%,-50%)',pointerEvents:'none'}}/>}
            </Group>
            {snapshot.nativeBank.length>0&&<Alert color='yellow'>There are {snapshot.nativeBank.length} Pokémon in the previous native custody store. Existing payloads are retained; shared-bank migration is not enabled yet.</Alert>}
            {selected && <Stack mt='sm' gap={2}><Text fw={600}>{snapshot.species.find(s=>s.id===selected.speciesId)?.name??selected.speciesId}</Text><Text size='xs'>Level {selected.level??'?'} · {selected.form??'Standard'} · {selected.gender??'Unknown'}{selected.shiny?' · Shiny':''}</Text><Text size='xs' c='dimmed'>{selected.id}</Text></Stack>}
        </>}
    </UIStoragePanel>;
};

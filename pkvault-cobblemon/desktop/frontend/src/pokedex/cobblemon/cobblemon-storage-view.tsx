import React from 'react';
import { Alert, Button, EmptyState, Group, Stack, Tabs, Text } from '@mantine/core';
import { PackageOpenIcon } from 'lucide-react';
import { BoxType, Gender } from '../../data/sdk/model';
import { StoragePanelGameList } from '../../storage/panel/game-list/storage-panel-game-list';
import { UIStoragePanelBoxList } from '../../ui/storage/storage-panel/box-list/ui-storage-panel-box-list';
import { UIStoragePanel } from '../../ui/storage/storage-panel/ui-storage-panel';
import { UIStoragePanelFooter } from '../../ui/storage/storage-panel/ui-storage-panel-footer';
import { CobblemonStorageItem, CobblemonEmptySlot } from './cobblemon-storage-item';
import { nativeContainer } from './native-move-adapter';
import { getBoxColumns } from '../../ui/storage/storage-panel/get-box-columns';
import { UIStoragePanelWrapperDetails } from '../../ui/storage/storage-panel/ui-storage-panel-wrapper-details';
import { useCurrentStorage } from '../../storage/panel/storage-panel-context';
import { UIDetailsMain } from '../../ui/storage/storage-details/ui-details-main';
import { useMoveContext } from '../../ui/interaction/move/context/use-move-context';
import { useCobblemonDex } from './cobblemon-dex-state';
import { CobblemonDexIcon } from './cobblemon-dex-icon';

export const CobblemonStorageView: React.FC<{path:string}> = ({path}) => {
    const {snapshot:loaded,error,worldPath,connect,selection,setSelection,moveError}=useCobblemonDex();
    const snapshot=worldPath===path?loaded:undefined;
    const [box,setBox]=React.useState('-1');
    React.useEffect(()=>{if(worldPath!==path)connect(path);},[path,worldPath,connect]);
    const current=snapshot?.boxes.find(b=>String(b.index)===box)??snapshot?.boxes[0];
    const entries=snapshot?.entries.filter(e=>e.box===current?.index)??[];
    const selected=snapshot?.entries.find(e=>selection?.origin==='pc'&&e.id===selection.id);
    const {storageIndex}=useCurrentStorage();
    const slots=current?.index===-1?6:30;
    const cols=getBoxColumns(slots);
    const selectedHere=selected?.box===current?.index?selected:undefined;
    const dragging=useMoveContext().useMoveStore(({state})=>state.status==='dragging');
    const selectedSpecies=snapshot?.species.find(s=>s.id===selectedHere?.speciesId);
    const selectedName=selectedSpecies?.name??selectedHere?.speciesId.split(':').pop()??'';
    return <UIStoragePanelWrapperDetails opened={!!selectedHere} position={storageIndex?'left-start':'right-start'}
        seeThrough={dragging}
        setOpened={opened=>{if(!opened)setSelection(undefined);}}
        details={selectedHere&&<UIDetailsMain
            species={selectedSpecies?.nationalPokedexNumber}
            showDexLink={false}
            speciesName={selectedName}
            nickname={selectedName}
            level={selectedHere.level??0}
            gender={selectedHere.gender?.toUpperCase()==='MALE'?Gender.Male:selectedHere.gender?.toUpperCase()==='FEMALE'?Gender.Female:Gender.Genderless}
            isEnabled isShiny={selectedHere.shiny}
            types={selectedSpecies?.types?.map(t=><Text key={t} size='sm'>{t}</Text>)}
            markings={null} ball={null}>
            <CobblemonDexIcon icon={snapshot?.icons.get(selectedHere.iconKey??'owned:'+selectedHere.id)??snapshot?.icons.get(selectedHere.speciesId)} revealed/>
        </UIDetailsMain>}>
    <UIStoragePanel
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
        {snapshot?.worldNotice && current?.index!==-1 && <Text size='xs' c='dimmed' ta='center' mb='xs'>{snapshot.worldNotice}</Text>}
        {worldPath===path && error && <Alert color='red'>{error}</Alert>}
        {moveError && <Alert color='red'>{moveError}</Alert>}
        {!snapshot && !error && <Text>Select a Minecraft world in Saves.</Text>}
        {snapshot && <>
            <Group gap='sm' wrap='wrap' mx='auto' pos='relative' w='fit-content' style={cols?{display:'grid',gridTemplateColumns:'repeat('+cols+',1fr)'}:undefined}>
                {Array.from({length:slots},(_,slot)=>{
                    const entry=entries.find(e=>e.slot===slot);
                    const container=nativeContainer(current?.index??-1);
                    return entry?<CobblemonStorageItem key={slot} entry={entry} container={container} slot={slot}
                        selected={selection?.origin==='pc'&&selection.id===entry.id}
                        onClick={()=>setSelection(selection?.id===entry.id?undefined:{origin:'pc',id:entry.id})}/>
                        :<CobblemonEmptySlot key={slot} container={container} slot={slot}/>;
                })}
                {entries.length===0&&<EmptyState size='sm' icon={<PackageOpenIcon/>} title='Box is empty' style={{position:'absolute',left:'50%',top:'50%',transform:'translate(-50%,-50%)',pointerEvents:'none'}}/>}
            </Group>
            {snapshot.nativeBank.length>0&&<Alert color='yellow'>There are {snapshot.nativeBank.length} Pokémon in the previous native custody store. Existing payloads are retained; shared-bank migration is not enabled yet.</Alert>}
        </>}
    </UIStoragePanel></UIStoragePanelWrapperDetails>;
};

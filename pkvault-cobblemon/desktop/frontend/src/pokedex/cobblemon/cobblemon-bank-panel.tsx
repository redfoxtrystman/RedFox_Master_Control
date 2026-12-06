import React from 'react';
import { Alert, Group, Pagination, Stack, Text } from '@mantine/core';
import { UIStoragePanel } from '../../ui/storage/storage-panel/ui-storage-panel';
import { UIStoragePanelFooter } from '../../ui/storage/storage-panel/ui-storage-panel-footer';
import { UIStorageItemBase } from '../../ui/storage/storage-item/base/ui-storage-item-base';
import { useCobblemonDex } from './cobblemon-dex-state';
import { CobblemonDexIcon } from './cobblemon-dex-icon';

export const CobblemonBankPanel:React.FC=()=>{
    const {snapshot,selection,setSelection,moving,bankTransfer}=useCobblemonDex();
    const [page,setPage]=React.useState(1);
    const bank=snapshot?.nativeBank??[];
    const pages=Math.max(1,Math.ceil((bank.length+1)/30));
    const visible=bank.slice((Math.min(page,pages)-1)*30,Math.min(page,pages)*30);
    const selected=bank.find(e=>selection?.origin==='bank'&&e.id===selection.id);
    const deposit=(id:string)=>{
        if(!snapshot?.offlineBankEnabled||moving)return;
        const source=snapshot.entries.find(e=>e.id===id);
        if(source)void bankTransfer('DEPOSIT',source.id,source.box,source.slot);
    };
    return <UIStoragePanel
        gameTabs={<Group px='sm' py='xs'><Text fw={600}>PKVault</Text><Text size='xs' c='dimmed'>Cobblemon bank</Text></Group>}
        header={<Group justify='center'><Pagination size='sm' total={pages} value={Math.min(page,pages)} onChange={setPage}/></Group>}
        footer={<UIStoragePanelFooter boxSize={30} pkmCount={visible.length} pkmTotalCount={bank.length}/>}>
        {snapshot?.bankProblem&&<Alert color='red'>{snapshot.bankProblem}</Alert>}
        {snapshot?.worldLive&&<Text c='dimmed' size='xs' mb='sm'>Close Minecraft to deposit or withdraw native bank Pokémon. Live PC rearrangement remains available.</Text>}
        <Group gap='sm' mx='auto' w='fit-content' style={{display:'grid',gridTemplateColumns:'repeat(6,1fr)'}}>
            {Array.from({length:30},(_,slot)=>{
                const entry=visible[slot];
                const name=snapshot?.species.find(s=>s.id===entry?.speciesId)?.name??entry?.speciesId;
                return <UIStorageItemBase key={slot} label={name} selected={!!entry&&selection?.origin==='bank'&&entry.id===selection.id}
                    draggable={!!entry&&!!snapshot?.offlineBankEnabled&&!moving}
                    onDragStart={e=>{if(entry){setSelection({origin:'bank',id:entry.id});e.dataTransfer.setData('application/x-pkvault-cobblemon-bank',entry.id);}}}
                    onDragOver={e=>{if(!entry&&snapshot?.offlineBankEnabled&&!moving)e.preventDefault();}}
                    onDrop={e=>{e.preventDefault();if(!entry){const id=e.dataTransfer.getData('application/x-pkvault-cobblemon-pc');if(id)deposit(id);}}}
                    onClick={()=>{if(entry)setSelection({origin:'bank',id:entry.id});else if(selection?.origin==='pc')deposit(selection.id);}}
                    aria-label={name??'Empty bank slot'}>
                    {entry&&<Stack align='center' gap={0}><CobblemonDexIcon icon={snapshot?.icons.get(entry.iconKey??entry.speciesId)} revealed/><Text size='xs'>Lv. {entry.level??'?'} {entry.shiny?'★':''}</Text></Stack>}
                </UIStorageItemBase>;
            })}
        </Group>
        {selected&&<Stack mt='sm' gap={2}><Text fw={600}>{snapshot?.species.find(s=>s.id===selected.speciesId)?.name??selected.speciesId}</Text><Text size='xs'>Level {selected.level??'?'} · {selected.form??'Standard'} · {selected.gender??'Unknown'}</Text></Stack>}
    </UIStoragePanel>;
};

import React from 'react';
import { Alert, Box, Grid, Group, Select, Stack, Text } from '@mantine/core';
import { Route } from '../../routes/storage';
import { UIButton } from '../../ui/form/button/ui-button';
import { UIStoragePanel } from '../../ui/storage/storage-panel/ui-storage-panel';
import { useCobblemonDex } from './cobblemon-dex-state';
import { CobblemonDexIcon } from './cobblemon-dex-icon';

/** Native Cobblemon PC panel within the ordinary two-panel Storage page.
 * Do not pretend native Cobblemon UUIDs are PKHeX save IDs. */
export const CobblemonStorageView: React.FC = () => {
    const {snapshot,error,worldPath}=useCobblemonDex();
    const [box,setBox]=React.useState('0');
    const [selected,setSelected]=React.useState<string>();
    const navigate=Route.useNavigate();
    const current=snapshot?.boxes.find(b=>String(b.index)===box)??snapshot?.boxes[0];
    const entries=snapshot?.entries.filter(e=>e.box===current?.index)??[];
    const mon=snapshot?.entries.find(e=>e.id===selected);
    return <UIStoragePanel
        gameTabs={<Group px='sm' py='xs'><Text fw={600}>Minecraft / Cobblemon</Text>
            <UIButton name='normal-storage' controlLabel='Choose another save' variant='default' onClick={()=>navigate({search:s=>({...s,cobblemon:false,selected:undefined})})}>Other saves</UIButton>
        </Group>}
        header={<Group px='sm'><Select label='PC box' value={current?String(current.index):null} allowDeselect={false}
            data={snapshot?.boxes.map(b=>({value:String(b.index),label:b.name}))??[]} onChange={v=>{setBox(v??'0');setSelected(undefined);}}/></Group>}
        footer={<Stack gap={2}><Text size='xs'>{entries.length}/30 · {snapshot?.entries.length??0} in PC · {snapshot?.worldLive?'Live world':'Saved PC'}</Text>
            <Text size='xs' truncate title={worldPath}>{worldPath}</Text></Stack>}>
        {error && <Alert color='red'>{error}</Alert>}
        {!snapshot && !error && <Text>Select a Minecraft world in Saves.</Text>}
        {snapshot && <>
            <Grid columns={6} gap={4}>{Array.from({length:30},(_,slot)=>{
                const entry=entries.find(e=>e.slot===slot);
                const species=snapshot.species.find(s=>s.id===entry?.speciesId);
                return <Grid.Col span={1} key={slot}><Box component='button' type='button' onClick={()=>setSelected(entry?.id)}
                    aria-label={entry?species?.name??entry.speciesId:'Empty slot '+(slot+1)}
                    style={{width:'100%',minHeight:64,border:'1px solid var(--mantine-color-default-border)',borderRadius:4,background:selected&&selected===entry?.id?'var(--mantine-color-blue-light)':'transparent',color:'inherit',cursor:entry?'pointer':'default'}}>
                    {entry?<Stack align='center' gap={0}><CobblemonDexIcon icon={snapshot.icons.get(entry.iconKey??entry.speciesId)} revealed/><Text size='xs' truncate maw='100%'>{species?.name??entry.speciesId}</Text><Text size='xs'>Lv. {entry.level??'?'} {entry.shiny?'★':''}</Text></Stack>:<Text c='dimmed' size='xs'>{slot+1}</Text>}
                </Box></Grid.Col>;
            })}</Grid>
            {mon && <Stack mt='sm' gap={2}><Text fw={600}>{snapshot.species.find(s=>s.id===mon.speciesId)?.name??mon.speciesId}</Text><Text size='xs'>Level {mon.level??'?'} · {mon.form??'Standard'} · {mon.gender??'Unknown'}{mon.shiny?' · Shiny':''}</Text><Text size='xs' c='dimmed'>{mon.id}</Text></Stack>}
            <Text size='xs' c='dimmed' mt='sm'>Native PC data; ordinary Pokémon saves and banks are not modified by inspection.</Text>
        </>}
    </UIStoragePanel>;
};

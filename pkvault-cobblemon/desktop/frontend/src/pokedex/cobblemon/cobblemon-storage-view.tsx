import React from 'react';
import { Alert, Card, Grid, Group, Select, Stack, Text } from '@mantine/core';
import { Route } from '../../routes/storage';
import { UIButton } from '../../ui/form/button/ui-button';
import { useCobblemonDex } from './cobblemon-dex-state';
import { CobblemonDexIcon } from './cobblemon-dex-icon';

export const CobblemonStorageView: React.FC = () => {
    const {snapshot,error,worldPath}=useCobblemonDex();
    const [box,setBox]=React.useState('0');
    const navigate=Route.useNavigate();
    return <Stack w='100%' h='100%' p='sm' style={{overflow:'auto'}}>
        <Group><Text fw={600}>Minecraft PC</Text><Text size='xs'>{worldPath}</Text>
            <UIButton name='normal-storage' controlLabel='Standard storage' onClick={()=>navigate({search:s=>({...s,cobblemon:false})})}>Standard storage</UIButton></Group>
        {error && <Alert color='red'>{error}</Alert>}
        {!snapshot && <Text>Select a world in Saves.</Text>}
        {snapshot && <Grid>
            <Grid.Col span={6}><Card><Stack><Text fw={600}>PKVault</Text><Text c='dimmed'>Native Cobblemon custody and offline editing are not yet integrated with the normal bank.</Text></Stack></Card></Grid.Col>
            <Grid.Col span={6}><Card><Stack>
                <Select label='PC box' value={box} allowDeselect={false} data={snapshot.boxes.map(b=>({value:String(b.index),label:b.name}))} onChange={v=>setBox(v??'0')}/>
                <Grid columns={6}>{Array.from({length:30},(_,slot)=>{
                    const mon=snapshot.entries.find(e=>e.box===Number(box)&&e.slot===slot);
                    const species=snapshot.species.find(s=>s.id===mon?.speciesId);
                    return <Grid.Col span={1} key={slot}><Card p='xs' withBorder><Stack align='center' gap={0}>
                        {mon?<><CobblemonDexIcon icon={snapshot.icons.get(mon.iconKey??mon.speciesId)} revealed/><Text size='xs' truncate maw='100%'>{species?.name??mon.speciesId}</Text><Text size='xs'>Lv. {mon.level??'?'} {mon.shiny?'★':''}</Text></>:<Text c='dimmed' size='xs' py='lg'>{slot+1}</Text>}
                    </Stack></Card></Grid.Col>;
                })}</Grid>
            </Stack></Card></Grid.Col>
        </Grid>}
    </Stack>;
};

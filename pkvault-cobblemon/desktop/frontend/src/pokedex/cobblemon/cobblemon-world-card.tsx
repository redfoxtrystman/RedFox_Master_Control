import React from 'react';
import { Alert, Card, Group, Stack, Text, TextInput } from '@mantine/core';
import { DesktopMessageType } from '../../data/sdk/model';
import { useDesktopMessage } from '../../settings/globs-input/hooks/use-desktop-message';
import { UIButton } from '../../ui/form/button/ui-button';
import { Route } from '../../routes/saves';
import { useCobblemonDex } from './cobblemon-dex-state';

export const CobblemonWorldCard: React.FC = () => {
    const { worldPath, connect, disconnect, snapshot, error, bankTransfer, moving } = useCobblemonDex();
    const [path,setPath]=React.useState(worldPath??'');
    const desktop=useDesktopMessage();
    const navigate=Route.useNavigate();
    return <Card.Section inheritPadding withBorder py='sm'>
        <Stack gap='xs'>
            <Text fw={600}>Minecraft / Cobblemon</Text>
            <Group align='end'>
                <TextInput label='World folder' placeholder='Folder containing level.dat' value={path} onChange={e=>setPath(e.currentTarget.value)} style={{flex:1}}/>
                {desktop.fileExplore && <UIButton name='browse-minecraft-world' controlLabel='Browse world' onClick={async()=>{
                    const r=await desktop.fileExplore!({type:DesktopMessageType.FILE_EXPLORE,id:1,directoryOnly:true,basePath:path,multiselect:false});
                    const selected=r?.values?.[0]; if(selected){setPath(selected);connect(selected);}
                }}>Browse</UIButton>}
                <UIButton name='load-minecraft-world' controlLabel='Load world' disabled={!path.trim()} onClick={()=>connect(path)}>Load world</UIButton>
                {worldPath && <UIButton name='remove-minecraft-world' controlLabel='Remove world' variant='default' onClick={disconnect}>Remove</UIButton>}
            </Group>
            {snapshot && <Group><Text size='sm'>{snapshot.entries.length} Pokémon · {snapshot.worldLive?'Live world':'Saved PC'}</Text>
                <UIButton name='open-minecraft-storage' controlLabel='Open Storage' onClick={()=>navigate({to:'/storage',search:{cobblemon:true,storages:[{saveId:null},{saveId:null}],selected:undefined}})}>Open Storage</UIButton>
            </Group>}
            {snapshot?.bankProblem && <Alert color='yellow'>{snapshot.bankProblem}
                {!snapshot.worldLive && <UIButton name='recover-native-bank' controlLabel='Recover bank' loading={moving}
                  onClick={()=>void bankTransfer('RECOVER',snapshot.playerId,0,0)}>Recover bank</UIButton>}
            </Alert>}
            {error && <Alert color='red'>{error}</Alert>}
        </Stack>
    </Card.Section>;
};

import React from 'react';
import { Card, Group } from '@mantine/core';
import { customInstance, type ResponseBack } from '../../data/mutator/custom-instance';
import { useSettingsGet } from '../../data/sdk/settings/settings.gen';
import { UIGameExpanded } from '../../ui/storage/storage-panel/game-list/ui-game-expanded';
import { Route } from '../../routes/saves';
import { useCobblemonDex } from './cobblemon-dex-state';

export const CobblemonSaveEntries: React.FC = () => {
    const {worldPath,connect, snapshot}=useCobblemonDex();
    const settings=useSettingsGet();
    const navigate=Route.useNavigate();
    const [worlds,setWorlds]=React.useState<string[]>([]);
    React.useEffect(()=>{
        let active=true;
        const controller=new AbortController();
        const load=async()=>{
            try {
                const response=await customInstance<ResponseBack<string>>('/api/cobblemon/worlds',{method:'GET',signal:controller.signal});
                const paths:unknown=JSON.parse(response.data);
                if(active&&Array.isArray(paths))setWorlds(paths.filter((p):p is string=>typeof p==='string'));
            }catch{if(active)setWorlds([]);}
        };
        void load();
        return ()=>{active=false;controller.abort();};
    },[settings.data]);
    if(!worlds.length)return null;
    return <>
        <Card.Section inheritPadding withBorder><Group py='sm'>Minecraft / Cobblemon</Group></Card.Section>
        <Card.Section inheritPadding withBorder py='inherit'><Group>
            {worlds.map(path=><UIGameExpanded key={path} id={path} path={path} generation='Minecraft'
                label={path.split(/[\\/]/).filter(Boolean).pop()??path}
                imgSrc={snapshot?.grassBlockIconUrl??''}
                ownedCount={path===worldPath?snapshot?.entries.length:undefined}
                onSelect={()=>{connect(path);void navigate({to:'/storage',search:{cobblemon:true,storages:[{saveId:null},{saveId:null}],selected:undefined}});}}/>)}
        </Group></Card.Section>
    </>;
};

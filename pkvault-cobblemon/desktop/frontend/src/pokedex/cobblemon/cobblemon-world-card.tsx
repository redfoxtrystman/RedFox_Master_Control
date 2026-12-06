import React from 'react';
import { Alert, Card, Group } from '@mantine/core';
import { useCobblemonWorlds } from './use-cobblemon-worlds';
import { UIGameExpanded } from '../../ui/storage/storage-panel/game-list/ui-game-expanded';
import { Route } from '../../routes/saves';
import { useCobblemonDex } from './cobblemon-dex-state';

export const CobblemonSaveEntries: React.FC = () => {
    const {worldPath,connect, snapshot}=useCobblemonDex();
    const navigate=Route.useNavigate();
    const {worlds,error}=useCobblemonWorlds();
    if(error)return <Alert color='red'>{error}</Alert>;
    if(!worlds.length)return null;
    return <>
        <Card.Section inheritPadding withBorder><Group py='sm'>Minecraft / Cobblemon</Group></Card.Section>
        <Card.Section inheritPadding withBorder py='inherit'><Group>
            {worlds.map(path=><UIGameExpanded key={path} id={path} path={path} generation='Minecraft'
                label={path.split(/[\\/]/).filter(Boolean).pop()??path}
                imgSrc={snapshot?.grassBlockIconUrl??''}
                ownedCount={path===worldPath?snapshot?.entries.length:undefined}
                onSelect={()=>{connect(path);void navigate({to:'/storage',search:{nativeWorldLeft:undefined,nativeWorldRight:path,storages:[{saveId:null},{saveId:null}],selected:undefined}});}}/>)}
        </Group></Card.Section>
    </>;
};

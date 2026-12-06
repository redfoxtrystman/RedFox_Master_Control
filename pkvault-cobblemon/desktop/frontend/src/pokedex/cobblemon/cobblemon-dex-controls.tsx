import React, { startTransition } from 'react';
import { Alert, PasswordInput, Select, Stack, Text, TextInput } from '@mantine/core';
import { Route } from '../../routes/pokedex';
import { UIButton } from '../../ui/form/button/ui-button';
import { FilterDexToggle } from '../filters/components/filter-dex-toggle';
import { CobblemonTransferPanel } from './cobblemon-transfer-panel';
import { useCobblemonDex } from './cobblemon-dex-state';

export const CobblemonModeToggle: React.FC = () => {
    const mode = Route.useSearch({ select: s => s.dexMode ?? 'standard' });
    const navigate = Route.useNavigate();
    const { snapshot } = useCobblemonDex();
    return <FilterDexToggle value={mode} grassBlockIconUrl={snapshot?.grassBlockIconUrl}
        onChange={value => startTransition(() => navigate({ search: { dexMode: value, selected: undefined } }))} />;
};

export const CobblemonConnectionControls: React.FC = () => {
    const { snapshot, error, linking, linked, connect, disconnect, search, setSearch, status, setStatus, generation, setGeneration } = useCobblemonDex();
    const [port, setPort] = React.useState('');
    const [token, setToken] = React.useState('');
    return <Stack gap='xs'>
        <TextInput label='Species' value={search} onChange={e => setSearch(e.currentTarget.value)} />
        <Select label='Status' value={status} allowDeselect={false}
            data={[{value:'all',label:'All'},{value:'seen',label:'Seen'},{value:'caught',label:'Caught'},{value:'pc',label:'In PC'},{value:'shiny',label:'Shiny in PC'}]}
            onChange={v => setStatus(v === 'seen' || v === 'caught' || v === 'pc' || v === 'shiny' ? v : 'all')} />
        <Select label='Generations' value={generation} allowDeselect={false}
            data={[{ value: 'all', label: 'All' }, ...(snapshot?.groups ?? []).map(g => ({ value: g.key, label: (g.origin === 'addon' ? 'Modded — ' : '')+(g.generation ? 'Generation '+g.generation : 'Unassigned') }))]}
            onChange={v => setGeneration(v ?? 'all')} />
        <Text size='xs' c='dimmed'>Run /pkvault link in your single-player world. Enter the local port and private session token below.</Text>
        <TextInput label='Port' value={port} onChange={e => setPort(e.currentTarget.value)} disabled={linked} />
        <PasswordInput label='Private token' value={token} onChange={e => setToken(e.currentTarget.value)} disabled={linked} />
        {linked ? <UIButton name='cobblemon-unlink' controlLabel='Disconnect' variant='default' onClick={disconnect}>Disconnect</UIButton> :
            <UIButton name='cobblemon-link' controlLabel='Connect' loading={linking} onClick={() => { connect(port,token); setToken(''); }}>Connect</UIButton>}
        {snapshot && <Alert color='green'>Local PC connection active</Alert>}
        {linked && <CobblemonTransferPanel />}
        {error && <Text size='xs' c='red'>{error}</Text>}
    </Stack>;
};

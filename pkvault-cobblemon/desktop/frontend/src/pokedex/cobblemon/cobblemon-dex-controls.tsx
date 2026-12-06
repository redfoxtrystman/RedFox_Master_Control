import React, { startTransition } from 'react';
import { Route } from '../../routes/pokedex';
import { FilterDexToggle } from '../filters/components/filter-dex-toggle';
import { useCobblemonDex } from './cobblemon-dex-state';

export const CobblemonModeToggle: React.FC = () => {
    const mode = Route.useSearch({ select: s => s.dexMode ?? 'standard' });
    const navigate = Route.useNavigate();
    const { snapshot } = useCobblemonDex();
    return <FilterDexToggle value={mode} grassBlockIconUrl={snapshot?.grassBlockIconUrl}
        onChange={value => startTransition(() => navigate({ search: { dexMode: value, selected: undefined } }))} />;
};


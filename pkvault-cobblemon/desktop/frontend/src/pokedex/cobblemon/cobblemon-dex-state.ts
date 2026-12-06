import React from 'react';
import type { RegistrySpecies } from './registry-snapshot';
import type { DexGroup } from './group-cobblemon-dex';
export type Link = { port: number; token: string };
export type PcEntry = { id: string; speciesId: string; box: number; slot: number; form?: string; gender?: string; shiny?: boolean; level?: number; iconKey?: string };
export type Snapshot = { entries: PcEntry[]; groups: DexGroup[]; species: RegistrySpecies[]; counts: ReadonlyMap<string, number>; grassBlockIconUrl?: string; icons: ReadonlyMap<string, { url: string; pixels: number }> };
export type State = {
    snapshot?: Snapshot;
    error?: string;
    linking: boolean;
    linked: boolean;
    connect: (port: string, token: string) => void;
    disconnect: () => void;
    search: string;
    setSearch: (value: string) => void;
    status: 'all' | 'seen' | 'caught' | 'pc' | 'shiny';
    setStatus: (value: State['status']) => void;
    generation: string;
    setGeneration: (value: string) => void;
};
export const Context = React.createContext<State | undefined>(undefined);
export const useCobblemonDex = () => {
    const state = React.useContext(Context);
    if (!state) throw new Error('Cobblemon dex provider missing');
    return state;
};


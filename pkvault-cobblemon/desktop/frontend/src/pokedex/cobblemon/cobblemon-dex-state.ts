import React from 'react';
import type { RegistrySpecies } from './registry-snapshot';
import type { DexGroup } from './group-cobblemon-dex';
export type Link = { port: number; token: string };
export type Snapshot = { groups: DexGroup[]; species: RegistrySpecies[]; counts: ReadonlyMap<string, number>; grassBlockIconUrl?: string; icons: ReadonlyMap<string, { url: string; pixels: number }> };
export type State = {
    snapshot?: Snapshot;
    error?: string;
    linking: boolean;
    linked: boolean;
    connect: (port: string, token: string) => void;
    disconnect: () => void;
    search: string;
    setSearch: (value: string) => void;
    generation: string;
    setGeneration: (value: string) => void;
};
export const Context = React.createContext<State | undefined>(undefined);
export const useCobblemonDex = () => {
    const state = React.useContext(Context);
    if (!state) throw new Error('Cobblemon dex provider missing');
    return state;
};


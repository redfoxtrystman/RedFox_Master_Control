import React from 'react';
import type { RegistrySpecies } from './registry-snapshot';
import type { DexGroup } from './group-cobblemon-dex';
export type Link = { worldPath: string };
export type PcEntry = { id: string; speciesId: string; box: number; slot: number; form?: string; gender?: string; shiny?: boolean; level?: number; iconKey?: string; aspects?: string[] };
export type NativeBankEntry = Omit<PcEntry,'box'|'slot'> & {sourceBox:number;sourceSlot:number};
export type NativeSelection = { origin:'pc'|'bank'; id:string };
export type VaultEntry = { id: string; sourceBox: number; sourceSlot: number };
export type TransferRequest = { transaction: string; direction: 'DEPOSIT' | 'WITHDRAW'; pokemon: string; box: number; slot: number };
export type Snapshot = { pendingNativeEdit: boolean; worldNotice?: string; pcAvailable: boolean; partyAvailable: boolean; nativeBank: NativeBankEntry[]; offlineBankEnabled:boolean; bankProblem?:string; playerId: string; worldSession?: string; worldLive: boolean; vault: VaultEntry[]; boxes: {index: number; name: string}[]; transfersEnabled: boolean; transferProblem?: string; entries: PcEntry[]; groups: DexGroup[]; species: RegistrySpecies[]; counts: ReadonlyMap<string, number>; grassBlockIconUrl?: string; iconFiles: ReadonlyMap<string,string>; icons: ReadonlyMap<string, { url: string; pixels: number }> };
export type State = {
    snapshot?: Snapshot;
    error?: string;
    selection?: NativeSelection;
    setSelection: (selection:NativeSelection|undefined)=>void;
    bankTransfer: (direction:'DEPOSIT'|'WITHDRAW'|'RECOVER',id:string,box:number,slot:number,sharedBoxId?:string,sharedSlot?:number)=>Promise<void>;
    moving:boolean;
    moveError?:string;
    movePokemon: (pokemon: PcEntry, box: number, slot: number) => Promise<void>;
    transfer: (request: TransferRequest) => Promise<string>;
    linking: boolean;
    linked: boolean;
    worldPath?: string;
    connect: (worldPath: string) => void;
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


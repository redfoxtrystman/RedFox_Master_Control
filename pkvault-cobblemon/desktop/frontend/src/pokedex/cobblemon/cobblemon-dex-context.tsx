import React from 'react';
import { customInstance, type ResponseBack } from '../../../data/mutator/custom-instance';
import { parseRegistrySnapshot, type RegistrySpecies } from './registry-snapshot';
import { groupCobblemonDex, type DexGroup } from './group-cobblemon-dex';

type Link = { port: number; token: string };
type Snapshot = { groups: DexGroup[]; species: RegistrySpecies[]; counts: ReadonlyMap<string, number>; grassBlockIconUrl?: string; icons: ReadonlyMap<string, { url: string; pixels: number }> };
type State = {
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
const Context = React.createContext<State | undefined>(undefined);
export const useCobblemonDex = () => {
    const state = React.useContext(Context);
    if (!state) throw new Error('Cobblemon dex provider missing');
    return state;
};

function pngUrl(value: unknown): string | undefined {
    // Accept only PNG data from the local game; no arbitrary remote image URLs.
    if (typeof value !== 'string' || value.length > 1_400_000) return;
    if (/^data:image\/png;base64,iVBORw0KGgo[A-Za-z0-9+/]*={0,2}$/.test(value)) return value;
}
function parseSnapshot(raw: string): Snapshot {
    const data = JSON.parse(raw);
    if (!Array.isArray(data.canonicalSpecies) || !Array.isArray(data.boxes))
        throw new Error('Incomplete Minecraft snapshot');
    const species = parseRegistrySnapshot(data, data.canonicalSpecies);
    const known = new Set(species.map(s => s.id));
    const counts = new Map<string, number>();
    const uuids = new Set<string>();
    for (const box of data.boxes) {
        if (!Array.isArray(box.slots)) throw new Error('Invalid PC box');
        for (const slot of box.slots) {
            if (typeof slot.id !== 'string' || typeof slot.speciesId !== 'string' || uuids.has(slot.id))
                throw new Error('Invalid or duplicate PC record');
            uuids.add(slot.id);
            if (known.has(slot.speciesId)) counts.set(slot.speciesId, (counts.get(slot.speciesId) ?? 0) + 1);
        }
    }
    const icons = new Map<string, { url: string; pixels: number }>();
    if (Array.isArray(data.icons)) for (const icon of data.icons) {
        const url = pngUrl(icon?.url);
        if (typeof icon?.id === 'string' && url && Number.isSafeInteger(icon.pixels) && icon.pixels >= 16 && icon.pixels <= 512)
            icons.set(icon.id, { url, pixels: icon.pixels });
    }
    return { groups: groupCobblemonDex(species), species, counts, icons, grassBlockIconUrl: pngUrl(data.grassBlockIconUrl) };
}

export const CobblemonDexProvider: React.FC<React.PropsWithChildren> = ({ children }) => {
    const [link, setLink] = React.useState<Link>();
    const [snapshot, setSnapshot] = React.useState<Snapshot>();
    const [error, setError] = React.useState<string>();
    const [linking, setLinking] = React.useState(false);
    const [search, setSearch] = React.useState('');
    const [generation, setGeneration] = React.useState('all');
    const connect = (portText: string, token: string) => {
        const port = Number(portText.trim());
        if (!Number.isSafeInteger(port) || port < 1024 || port > 65535 || !/^[A-Za-z0-9_-]{43}$/.test(token.trim())) {
            setError('Enter the port and private token printed by /pkvault link.'); return;
        }
        setSnapshot(undefined); setError(undefined); setLinking(true);
        setLink({ port, token: token.trim() });
    };
    const disconnect = () => {
        setLink(undefined); setSnapshot(undefined); setError(undefined); setLinking(false);
    };
    React.useEffect(() => {
        if (!link) return;
        let active = true;
        let timer: ReturnType<typeof setTimeout> | undefined;
        const controller = new AbortController();
        const poll = async () => {
            try {
                const response = await customInstance<ResponseBack<string>>('/api/cobblemon/snapshot', {
                    method: 'POST', headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(link), signal: controller.signal,
                });
                const value = parseSnapshot(response.data);
                if (active) { setSnapshot(value); setError(undefined); }
            } catch {
                if (active) {
                    setSnapshot(undefined);
                    setError('Minecraft connection unavailable. Check that your world is open and the link has not expired.');
                }
            } finally {
                if (active) { setLinking(false); timer = setTimeout(poll, 2500); }
            }
        };
        void poll();
        return () => { active = false; controller.abort(); if (timer) clearTimeout(timer); };
    }, [link]);
    return <Context.Provider value={{ snapshot, error, linking, linked: !!link, connect, disconnect, search, setSearch, generation, setGeneration }}>{children}</Context.Provider>;
};

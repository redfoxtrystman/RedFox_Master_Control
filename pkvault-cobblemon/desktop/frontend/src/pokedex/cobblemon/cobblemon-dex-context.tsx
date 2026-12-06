import React from 'react';
import { customInstance, type ResponseBack } from '../../data/mutator/custom-instance';
import { parseRegistrySnapshot } from './registry-snapshot';
import { groupCobblemonDex } from './group-cobblemon-dex';

import { Context, type Link, type Snapshot, type PcEntry, type State, type TransferRequest, type VaultEntry } from './cobblemon-dex-state';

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
    const entries: PcEntry[] = [];
    const boxes: Snapshot['boxes'] = [];
    for (const box of data.boxes) {
        if (!Number.isSafeInteger(box.index) || box.index < 0 || boxes.some(b => b.index === box.index)) throw new Error('Invalid PC box');
        boxes.push({index:box.index,name:typeof box.name === 'string' ? box.name : `Box ${box.index+1}`});
        if (!Array.isArray(box.slots)) throw new Error('Invalid PC box');
        for (const slot of box.slots) {
            if (typeof slot.id !== 'string' || typeof slot.speciesId !== 'string' || uuids.has(slot.id))
                throw new Error('Invalid or duplicate PC record');
            uuids.add(slot.id);
            if (!Number.isSafeInteger(box.index) || box.index < 0 || !Number.isSafeInteger(slot.index) || slot.index < 0 || slot.index >= 30) throw new Error('Invalid PC position');
            entries.push({ id: slot.id, speciesId: slot.speciesId, box: box.index, slot: slot.index,
                form: typeof slot.form === 'string' ? slot.form : undefined, gender: typeof slot.gender === 'string' ? slot.gender : undefined,
                shiny: typeof slot.shiny === 'boolean' ? slot.shiny : undefined, level: Number.isSafeInteger(slot.level) ? slot.level : undefined,
                iconKey: typeof slot.iconKey === 'string' ? slot.iconKey : undefined });
            if (known.has(slot.speciesId)) counts.set(slot.speciesId, (counts.get(slot.speciesId) ?? 0) + 1);
        }
    }
    const icons = new Map<string, { url: string; pixels: number }>();
    if (Array.isArray(data.icons)) for (const icon of data.icons) {
        const url = pngUrl(icon?.url);
        if (typeof icon?.id === 'string' && url && Number.isSafeInteger(icon.pixels) && icon.pixels >= 16 && icon.pixels <= 512)
            icons.set(icon.id, { url, pixels: icon.pixels });
    }
    const vault: VaultEntry[] = [];
    if (Array.isArray(data.vault)) for (const item of data.vault) {
        if (typeof item.id !== 'string' || uuids.has(item.id) || !Number.isSafeInteger(item.sourceBox) || !Number.isSafeInteger(item.sourceSlot))
            throw new Error('Invalid or conflicting custody record');
        uuids.add(item.id);
        vault.push({ id:item.id,sourceBox:item.sourceBox,sourceSlot:item.sourceSlot });
    }
    return { vault, boxes, transfersEnabled:data.transfersEnabled === true, transferProblem:typeof data.transferProblem === 'string' ? data.transferProblem : undefined, entries, groups: groupCobblemonDex(species), species, counts, icons, grassBlockIconUrl: pngUrl(data.grassBlockIconUrl) };
}

export const CobblemonDexProvider: React.FC<React.PropsWithChildren> = ({ children }) => {
    const [link, setLink] = React.useState<Link>();
    const [snapshot, setSnapshot] = React.useState<Snapshot>();
    const [error, setError] = React.useState<string>();
    const [linking, setLinking] = React.useState(false);
    const [search, setSearch] = React.useState('');
    const [status, setStatus] = React.useState<State['status']>('all');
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
    const transfer = async (request: TransferRequest) => {
        if (!link) throw new Error('Not linked');
        const response = await customInstance<ResponseBack<string>>('/api/cobblemon/transfer', {
            method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({...link,...request}),
        });
        return response.data;
    };
    return <Context.Provider value={{ snapshot, transfer, error, linking, linked: !!link, connect, disconnect, search, setSearch, status, setStatus, generation, setGeneration }}>{children}</Context.Provider>;
};

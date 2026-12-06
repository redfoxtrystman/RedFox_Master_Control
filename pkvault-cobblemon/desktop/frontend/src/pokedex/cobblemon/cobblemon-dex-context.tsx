import React from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { getStorageGetActionsQueryKey } from '../../data/sdk/storage/storage.gen';
import { customInstance, type ResponseBack } from '../../data/mutator/custom-instance';
import { parseRegistrySnapshot } from './registry-snapshot';
import { groupCobblemonDex } from './group-cobblemon-dex';

import { Context, type Link, type Snapshot, type PcEntry, type State, type TransferRequest, type VaultEntry, type NativeBankEntry, type NativeSelection } from './cobblemon-dex-state';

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
    const allBoxes = [{index:-1,name:"Party",slots:Array.isArray(data.party)?data.party:[]}, ...data.boxes];
    for (const box of allBoxes) {
        if (!Number.isSafeInteger(box.index) || box.index < -1 || boxes.some(b => b.index === box.index)) throw new Error('Invalid PC box');
        boxes.push({index:box.index,name:typeof box.name === 'string' ? box.name : `Box ${box.index+1}`});
        if (!Array.isArray(box.slots)) throw new Error('Invalid PC box');
        for (const slot of box.slots) {
            if (typeof slot.id !== 'string' || typeof slot.speciesId !== 'string' || uuids.has(slot.id))
                throw new Error('Invalid or duplicate PC record');
            uuids.add(slot.id);
            if (!Number.isSafeInteger(box.index) || box.index < -1 || !Number.isSafeInteger(slot.index) || slot.index < 0 || slot.index >= (box.index === -1 ? 6 : 30)) throw new Error('Invalid PC position');
            entries.push({ id: slot.id, speciesId: slot.speciesId, box: box.index, slot: slot.index,
                form: typeof slot.form === 'string' ? slot.form : undefined, gender: typeof slot.gender === 'string' ? slot.gender : undefined,
                shiny: typeof slot.shiny === 'boolean' ? slot.shiny : undefined, level: Number.isSafeInteger(slot.level) ? slot.level : undefined,
                iconKey: typeof slot.iconKey === 'string' ? slot.iconKey : 'owned:'+slot.id, aspects:Array.isArray(slot.aspects)?slot.aspects.filter((a:unknown)=>typeof a==='string'):undefined });
            if (known.has(slot.speciesId)) counts.set(slot.speciesId, (counts.get(slot.speciesId) ?? 0) + 1);
        }
    }
    const icons = new Map<string, { url: string; pixels: number }>();
    if (Array.isArray(data.icons)) for (const icon of data.icons) {
        const url = pngUrl(icon?.url);
        if (typeof icon?.id === 'string' && url && Number.isSafeInteger(icon.pixels) && icon.pixels >= 16 && icon.pixels <= 512)
            icons.set(icon.id, { url, pixels: icon.pixels });
    }
    const iconFiles=new Map<string,string>();
    if(data.iconFiles&&typeof data.iconFiles==='object')for(const [key,file] of Object.entries(data.iconFiles))
        if(typeof file==='string'&&/^[a-f0-9]{64}$/.test(file))iconFiles.set(key,file);
    const vault: VaultEntry[] = [];
    if (Array.isArray(data.vault)) for (const item of data.vault) {
        if (typeof item.id !== 'string' || uuids.has(item.id) || !Number.isSafeInteger(item.sourceBox) || !Number.isSafeInteger(item.sourceSlot))
            throw new Error('Invalid or conflicting custody record');
        uuids.add(item.id);
        vault.push({ id:item.id,sourceBox:item.sourceBox,sourceSlot:item.sourceSlot });
    }
    const nativeBank:NativeBankEntry[]=[];
    if(Array.isArray(data.nativeBank))for(const item of data.nativeBank){
        if(typeof item?.id!=='string'||typeof item.speciesId!=='string'||nativeBank.some(x=>x.id===item.id))throw new Error('Invalid native bank record');
        nativeBank.push({id:item.id,speciesId:item.speciesId,sourceBox:item.sourceBox,sourceSlot:item.sourceSlot,
            form:typeof item.form==='string'?item.form:undefined,gender:typeof item.gender==='string'?item.gender:undefined,
            shiny:item.shiny===true,level:Number.isSafeInteger(item.level)?item.level:undefined,iconKey:typeof item.iconKey==='string'?item.iconKey:undefined});
    }
    return { pendingNativeEdit:data.pendingNativeEdit===true,worldNotice:typeof data.worldNotice==="string"?data.worldNotice:undefined,pcAvailable:data.pcAvailable!==false,partyAvailable:data.partyAvailable!==false, nativeBank,offlineBankEnabled:data.offlineBankEnabled===true,bankProblem:typeof data.bankProblem==='string'?data.bankProblem:undefined,playerId:typeof data.playerId==='string'?data.playerId:'', worldSession:typeof data.worldSession==='string'?data.worldSession:undefined, worldLive:data.worldLive === true, vault, boxes, transfersEnabled:data.transfersEnabled === true, transferProblem:typeof data.transferProblem === 'string' ? data.transferProblem : undefined, entries, groups: groupCobblemonDex(species), species, counts, icons, iconFiles, grassBlockIconUrl: pngUrl(data.grassBlockIconUrl) };
}

export const CobblemonDexProvider: React.FC<React.PropsWithChildren> = ({ children }) => {
    const queryClient=useQueryClient();
    const [link, setLink] = React.useState<Link | undefined>(() => { const worldPath=localStorage.getItem('pkvault-cobblemon-world'); return worldPath?{worldPath}:undefined; });
    const [snapshot, setSnapshot] = React.useState<Snapshot>();
    const [error, setError] = React.useState<string>();
    const [linking, setLinking] = React.useState(false);
    const [selection,setSelection]=React.useState<NativeSelection>();
    const [moving,setMoving]=React.useState(false);
    const [moveError,setMoveError]=React.useState<string>();
    const mutationRef=React.useRef(false);
    const [search, setSearch] = React.useState('');
    const [status, setStatus] = React.useState<State['status']>('all');
    const [generation, setGeneration] = React.useState('all');
    const connect = React.useCallback((worldPath: string) => {
        if (!worldPath.trim() || mutationRef.current) return;
        localStorage.setItem('pkvault-cobblemon-world',worldPath);
        setSelection(undefined);setMoveError(undefined);setSnapshot(undefined); setError(undefined); setLinking(true); setLink({worldPath});
    }, []);
    const disconnect = () => {
        localStorage.removeItem('pkvault-cobblemon-world');
        setSelection(undefined);setMoveError(undefined);setLink(undefined); setSnapshot(undefined); setError(undefined); setLinking(false);
    };
    React.useEffect(() => {
        if (!link) return;
        let active = true;
        let timer: ReturnType<typeof setTimeout> | undefined;
        const controller = new AbortController();
        const poll = async () => {
            try {
                const response = await customInstance<ResponseBack<string>>('/api/cobblemon/world', {
                    method: 'POST', headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(link), signal: controller.signal,
                });
                const value = parseSnapshot(response.data);
                if (active && !mutationRef.current) { setSnapshot(value); setError(undefined); }
            } catch (failure) {
                if (active && !mutationRef.current) {
                    setSnapshot(undefined);
                    setError(failure instanceof Error && 'errorMessage' in failure && typeof failure.errorMessage === 'string' ? failure.errorMessage : failure instanceof Error ? failure.message : 'Unable to read Minecraft world.');
                }
            } finally {
                if (active) { setLinking(false); timer = setTimeout(poll, 2500); }
            }
        };
        void poll();
        return () => { active = false; controller.abort(); if (timer) clearTimeout(timer); };
    }, [link]);
    const mutateNative=async(url:string,body:object)=>{
        if(mutationRef.current)return;
        mutationRef.current=true;setMoving(true);setMoveError(undefined);
        try{
            const response=await customInstance<ResponseBack<string>>(url,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)});
            setSnapshot(parseSnapshot(response.data));setSelection(undefined);
            await queryClient.invalidateQueries({queryKey:getStorageGetActionsQueryKey()});
        }catch(failure){
            setMoveError(failure instanceof Error&&'errorMessage' in failure&&typeof failure.errorMessage==='string'?failure.errorMessage:failure instanceof Error?failure.message:'Native move failed.');
        }finally{mutationRef.current=false;setMoving(false);}
    };
    const movePokemon = async (pokemon: PcEntry, box: number, slot: number) => {
        if (!link || !snapshot || snapshot.worldLive&&!snapshot.worldSession) return;
        if(!snapshot.worldLive&&(pokemon.box===-1||box===-1)){setMoveError("Party transfers currently require a running world with the updated bridge.");return;}
        await mutateNative(snapshot.worldLive?'/api/cobblemon/live-move':'/api/cobblemon/offline-move',
            {worldPath:link.worldPath,session:snapshot.worldSession,player:snapshot.playerId,pokemon:pokemon.id,sourceBox:pokemon.box,sourceSlot:pokemon.slot,targetBox:box,targetSlot:slot});
    };
    const bankTransfer=async(direction:'DEPOSIT'|'WITHDRAW'|'RECOVER',id:string,box:number,slot:number,sharedBoxId?:string,sharedSlot?:number)=>{
        if(!link||!snapshot||snapshot.worldLive||box< -1)return;
        await mutateNative('/api/cobblemon/bank',{worldPath:link.worldPath,player:snapshot.playerId,pokemon:id,direction,box,slot,sharedBoxId,sharedSlot});
    };
    const transfer = async (_request: TransferRequest): Promise<string> => { throw new Error('World-folder writes are not yet enabled.'); };
    return <Context.Provider value={{ snapshot, selection,setSelection,bankTransfer,moving,moveError,movePokemon, transfer, error, worldPath:link?.worldPath, linking, linked: !!link, connect, disconnect, search, setSearch, status, setStatus, generation, setGeneration }}>{children}</Context.Provider>;
};

import React from 'react';
import { Context } from './cobblemon-dex-state';
import { containerFns, type MoveContainerValue, type MoveParams } from '../../storage/move/move-container-fns';
import type { MoveSource, DraggingSlotsStates } from '../../ui/interaction/move/state/move-state';
import type { MoveTargetInput, MoveTargetOutput } from '../../ui/interaction/move/context/move-context';
import { useStorageMode } from '../../ui/inventory/context/storage-mode-context';

export const nativeId=(id:string)=>'cobblemon:'+id;
export const isNativeId=(id:string)=>id.startsWith('cobblemon:');
export const nativeContainer=(box:number):MoveContainerValue=>({type:'main-item',boxId:'cobblemon:'+box});
const isNativeContainer=(c:MoveContainerValue)=>c.type==='main-item'&&c.boxId.startsWith('cobblemon:');
const nativeBox=(c:MoveContainerValue)=>Number(c.boxId?.slice('cobblemon:'.length));
type Slot={container:MoveContainerValue;slot:number;occupied:boolean};
function slots():Slot[]{
    return Array.from(document.querySelectorAll<HTMLElement>('[data-native-slot][data-native-box]')).flatMap(el=>{
        const box=el.dataset.nativeBox;
        const slot=Number(el.dataset.nativeSlot);
        if(!box||!Number.isInteger(slot)||slot<0)return [];
        return [{container:{type:'main-item',boxId:box},slot,occupied:el.dataset.nativeOccupied==='true'}];
    });
}
export function useNativeDragFilter(container:MoveContainerValue,ids:string[]){
    const state=React.useContext(Context);
    const mode=useStorageMode().state;
    return (attached:boolean)=>{
        if(attached||mode!=='default'||!state?.snapshot||state.moving)return new Set<string>();
        const snap=state.snapshot;
        if(snap.pendingNativeEdit)return new Set<string>();
        const id=ids.find(isNativeId);
        if(!id)return new Set<string>();
        const raw=id.slice('cobblemon:'.length);
        if(isNativeContainer(container)){
            if(!snap.entries.some(e=>e.id===raw&&e.box===nativeBox(container)))return new Set<string>();
        }else if(container.type!=='main-item'||!snap.offlineBankEnabled||!snap.nativeBank.some(e=>e.id===raw))return new Set<string>();
        return new Set([id]);
    };
}
export function useNativeMoveAdapter(){
    const state=React.useContext(Context);
    const current=React.useRef(state);
    React.useEffect(()=>{current.current=state;},[state]);
    const canDrop=(source:MoveSource<MoveParams>,target:Slot)=>{
        const snap=current.current?.snapshot;
        if(!snap||snap.pendingNativeEdit||current.current?.moving||target.occupied||source.ids.size!==1||source.params?.attached)return false;
        const id=[...source.ids][0];
        if(!id||!isNativeId(id))return false;
        const uuid=id.slice('cobblemon:'.length);
        const from=containerFns.getContainerValue(source.containerId);
        const to=target.container;
        if(isNativeContainer(from)){
            const entry=snap.entries.find(e=>e.id===uuid&&e.box===nativeBox(from));
            if(!entry)return false;
            if(isNativeContainer(to)){
                const b=nativeBox(to);
                return (b===-1||snap.pcAvailable)&& (snap.worldLive?!!snap.worldSession:entry.box>=0&&b>=0&&snap.pcAvailable);
            }
            return to.type==='main-item'&&snap.offlineBankEnabled&&(entry.box===-1?snap.partyAvailable:snap.pcAvailable);
        }
        return from.type==='main-item'&&isNativeContainer(to)&&(nativeBox(to)===-1?snap.partyAvailable:snap.pcAvailable)&&snap.offlineBankEnabled&&snap.nativeBank.some(e=>e.id===uuid);
    };
    const validate=(source:MoveSource<MoveParams>,standard:()=>DraggingSlotsStates):DraggingSlotsStates=>{
        if(![...source.ids].some(isNativeId)){
            const result=standard();
            for(const target of slots().filter(s=>s.occupied)){
                const hash=containerFns.getContainerHash(target.container);
                if(result.items[hash])result.items[hash]![target.slot]={canDrop:false,helpText:'Cobblemon only'};
            }
            return result;
        }
        const result:DraggingSlotsStates={rootItems:{},items:{}};
        for(const target of slots()){
            const hash=containerFns.getContainerHash(target.container);
            (result.items[hash]??={})[target.slot]={canDrop:canDrop(source,target),helpText:canDrop(source,target)?undefined:target.occupied?'Slot occupied':current.current?.snapshot?.worldLive?'Close Minecraft for bank transfers, or select a valid live slot.':'Native store unavailable or incompatible Pokémon format.'};
        }
        return result;
    };
    const targetPositions=(source:MoveSource<MoveParams>,target:MoveTargetInput<MoveContainerValue>)=>{
        if(![...source.ids].some(isNativeId))return undefined;
        return Object.fromEntries([...source.ids].map(id=>[id,target.targetPosition]));
    };
    const drop=async(source:MoveSource<MoveParams>,target:MoveTargetOutput<MoveContainerValue>)=>{
        const to=target.targetContainer;
        const hash=containerFns.getContainerHash(to);
        const slot=slots().find(s=>s.slot===target.targetPosition&&containerFns.getContainerHash(s.container)===hash);
        if(![...source.ids].some(isNativeId))return isNativeContainer(to)||slot?.occupied===true;
        const state=current.current;
        if(!state||!slot||!canDrop(source,slot))return true;
        const id=[...source.ids][0]!.slice('cobblemon:'.length);
        const from=containerFns.getContainerValue(source.containerId);
        if(isNativeContainer(from)){
            const entry=state.snapshot?.entries.find(e=>e.id===id&&e.box===nativeBox(from));
            if(entry){
                if(isNativeContainer(to))await state.movePokemon(entry,nativeBox(to),target.targetPosition);
                else if(to.type==='main-item')await state.bankTransfer('DEPOSIT',id,entry.box,entry.slot,to.boxId,target.targetPosition);
            }
        }else if(isNativeContainer(to))await state.bankTransfer('WITHDRAW',id,nativeBox(to),target.targetPosition);
        return true;
    };
    return {validate,targetPositions,drop};
}

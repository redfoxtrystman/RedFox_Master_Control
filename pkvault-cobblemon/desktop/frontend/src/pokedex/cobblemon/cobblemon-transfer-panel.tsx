import React from 'react';
import { Alert, Select, Stack, Text } from '@mantine/core';
import { UIButton } from '../../ui/form/button/ui-button';
import { useCobblemonDex, type TransferRequest } from './cobblemon-dex-state';

/** Explicit user-operated transfer preview; no silent retry with a new UUID. */
export const CobblemonTransferPanel: React.FC = () => {
    const { snapshot, transfer, linked } = useCobblemonDex();
    const [direction,setDirection] = React.useState<'DEPOSIT'|'WITHDRAW'>('DEPOSIT');
    const [pokemon,setPokemon] = React.useState<string|null>(null);
    const [position,setPosition] = React.useState<string|null>(null);
    const [pending,setPending] = React.useState<TransferRequest>();
    const [busy,setBusy] = React.useState(false);
    const [message,setMessage] = React.useState<string>();
    const pc = snapshot?.entries ?? [];
    const vault = snapshot?.vault ?? [];
    const enabled = snapshot?.transfersEnabled === true;
    const occupied = new Set(pc.map(x=>x.box+':'+x.slot));
    const availableSlots=(snapshot?.boxes??[]).flatMap(b=>Array.from({length:30},(_,slot)=>({
        value:b.index+':'+slot,label:b.name+' — slot '+(slot+1),
    })).filter(s=>!occupied.has(s.value)));
    const options = direction==='DEPOSIT' ? pc.map(x=>({
        value:x.id,label:(snapshot?.species.find(s=>s.id===x.speciesId)?.name ?? x.speciesId)+' — '+(snapshot?.boxes.find(b=>b.index===x.box)?.name??'Box '+(x.box+1))+' / '+(x.slot+1),
    })) : vault.map(x=>({value:x.id,label:x.id+' (from box '+(x.sourceBox+1)+', slot '+(x.sourceSlot+1)+')'}));
    const submit = async () => {
        if(busy || !enabled || !linked) return;
        let request=pending;
        if(!request) {
            if(!pokemon)return;
            const source=pc.find(x=>x.id===pokemon);
            const target=availableSlots.find(x=>x.value===position);
            if(direction==='DEPOSIT'&&!source || direction==='WITHDRAW'&&(!target||!vault.some(x=>x.id===pokemon)))return;
            const [box,slot]=direction==='DEPOSIT'&&source?[source.box,source.slot]:(target?.value ?? '').split(':').map(Number);
            if(box===undefined || slot===undefined || !Number.isSafeInteger(box) || !Number.isSafeInteger(slot) || box<0 || slot<0 || slot>=30)return;
            request={transaction:crypto.randomUUID(),direction,pokemon,box,slot};
            setPending(request);
        }
        if(!request)return;
        setBusy(true);
        try {
            const result=await transfer(request);
            setMessage(result);
            if(result==='COMMITTED'||result==='REJECTED') {setPending(undefined);setPokemon(null);setPosition(null);}
        } catch {setMessage('UNKNOWN — check this exact request; do not create a replacement transfer.');}
        finally {setBusy(false);}
    };
    return <Stack gap='xs'>
        <Text fw={600}>PC / local vault ({vault.length})</Text>
        {!enabled && <Text c='dimmed' size='xs'>{snapshot?.transferProblem || 'Transfers are not enabled in this world.'}</Text>}
        <Select label='Direction' value={direction} allowDeselect={false} disabled={!enabled||!!pending||busy}
            data={[{value:'DEPOSIT',label:'Deposit from PC'},{value:'WITHDRAW',label:'Withdraw to PC'}]}
            onChange={v=>{setDirection(v==='WITHDRAW'?'WITHDRAW':'DEPOSIT');setPokemon(null);setPosition(null);setMessage(undefined);}}/>
        <Select label='Pokémon' value={pokemon} data={options} searchable disabled={!enabled||!!pending||busy} onChange={setPokemon}/>
        {direction==='WITHDRAW' && <Select label='Empty PC slot' value={position} data={availableSlots} searchable disabled={!enabled||!!pending||busy} onChange={setPosition}/>}
        <UIButton name='cobblemon-transfer-submit' controlLabel={pending?'Check transfer':'Transfer Pokémon'} loading={busy}
            disabled={!enabled||busy||(!pending&&(!pokemon||(direction==='WITHDRAW'&&!position)))} onClick={()=>void submit()}>
            {pending?'Check transfer':direction==='DEPOSIT'?'Deposit Pokémon':'Withdraw Pokémon'}
        </UIButton>
        {message && <Alert color={message==='COMMITTED'?'green':message==='PENDING'?'blue':'yellow'}>{message}</Alert>}
        {pending && <Text size='xs' c='dimmed'>Transaction: {pending.transaction}. Check the same request rather than making a new one. Uncertain transfers require recovery in the original world.</Text>}
    </Stack>;
};

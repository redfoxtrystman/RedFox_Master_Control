#!/usr/bin/env python3
"""Reviewed text-level conflict resolutions. Run only on the Alpha53n/v2.5.3 merge candidate.
Not a release gate: the remaining semantic conflicts and all compilation/tests still matter.
"""
from pathlib import Path
import re, sys, subprocess
root = Path(sys.argv[1]).resolve()
pattern = re.compile(r'^<<<<<<< HEAD\n(.*?)^=======\n(.*?)^>>>>>>> v2\.5\.3\n', re.M|re.S)
resolved = []
def edit(path, decisions, after=lambda s:s):
    p=root/path; s=p.read_text(); blocks=list(pattern.finditer(s))
    if len(blocks)!=len(decisions): raise RuntimeError(f'Unexpected conflict count {path}: {len(blocks)}')
    i=iter(decisions)
    def replace(m):
        a,b=m.group(1,2); d=next(i)
        return a if d=='ours' else b if d=='theirs' else a+b if d=='both' else d(a,b)
    s=after(pattern.sub(replace,s))
    if '<<<<<<< HEAD\n' in s: raise RuntimeError(path)
    p.write_text(s); subprocess.run(['git','-C',str(root),'add','--',path],check=True); resolved.append(path)
def once(s,old,new):
    if s.count(old)!=1: raise RuntimeError(f'Unexpected anchor {old[:100]}: {s.count(old)}')
    return s.replace(old,new,1)
edit('PKVault.Core/Program.cs',['both'])
edit('PKVault.Core/router/RouteJsonContext.cs',['both','ours'])
edit('PKVault.Core/storage/data-action/DataAction.cs',['ours'])
edit('PKVault.Core/storage/dto/PkmSaveDTO.cs',['ours'])
edit('PKVault.Core/storage/dto/PkmVariantDTO.cs',[lambda a,b:a.replace('Pkm.Form);','Pkm.GetRawForm());')])
edit('PKVault.Core/storage/services/PkmConvertService/PK2Converter.cs',[lambda a,b:a[:a.index('        utils.CopyHeldItemFrom')]+b])
edit('PKVault.Core/storage/wrapper/ImmutablePKM.cs',[lambda a,b:b[:b.index('    public bool IsSpeciesValid')]+a])
edit('PKVault.Core/save-infos/routes/SaveInfosRoute.cs',['ours','ours'],lambda s:once(s,'            await savesLoadersService.UploadSaveWithoutCheck(save.Metadata.FilePath, fileBytes);','            savePaths.Add(save.Metadata.FilePath);'))
edit('PKVault.Core/db/services/SessionService.cs',['ours','both'],lambda s:once(s,'    public string MainDbPath => Path.Combine(settingsService.GetSettings().GetDbPath(), "pkvault.db");','    private string DbFolderPath => GetDbFolderPathIfAndroid() ?? settingsService.GetSettings().GetDbPath();\n    public string MainDbPath => Path.Combine(DbFolderPath, "pkvault.db");'))
alias=[]
def capture(a,b):
    start=a.index('            // Some older'); end=a.index('            return item;',start)
    alias.append(a[start:end].replace('            ','        ',1))
    return b
def insert_alias(s):
    v=alias[0]; v='\n'.join(line[4:] if line.startswith('    ') else line for line in v.splitlines())+'\n'
    v=v.replace('    // Some older','        // Some older',1)
    v=v.replace('!item.sprite','!value.sprite').replace('{ ...item, sprite:', '{ ...value, sprite:')
    return once(s,'        if (!value)\n            console.warn(\'Item key not found\', { version, itemValue, key });\n        return value;',"        if (!value) {\n            console.warn('Item key not found', { version, itemValue, key });\n            return;\n        }\n"+v+'        return value;')
edit('frontend/src/hooks/use-static-data.ts',[capture],insert_alias)
edit('frontend/src/pages/__root.tsx',[lambda a,b:b.replace('            <FlatpakMigrateDialog />','            <FlatpakMigrateDialog />\n            <QuestToast />')])
edit('frontend/src/pokedex/list/hooks/use-pokedex-items.ts',['theirs'])
edit('frontend/src/settings/main/settings-main-left.tsx',[lambda a,b:b.replace('GlobeIcon, PenOffIcon','GlobeIcon, ListChecksIcon, PackageIcon, PenOffIcon, ShoppingBagIcon')])
edit('frontend/src/storage/details/details-attached-button.tsx',[lambda a,b:a.splitlines(keepends=True)[0]+''.join(b.splitlines(keepends=True)[1:])])
edit('frontend/src/storage/item/main/storage-main-item.tsx',[lambda a,b:a.replace("'isAlpha', 'isShiny'","'isAlpha', 'canGigantamax', 'isShiny'"),lambda a,b:a.replace('isAlpha, isShiny','isAlpha, canGigantamax, isShiny')+b[b.index('\n        const heldItemNode'):]])
edit('frontend/src/storage/item/save/storage-save-item.tsx',[lambda a,b:a.replace("'isAlpha', 'isShiny'","'isAlpha', 'canGigantamax', 'isShiny'"),lambda a,b:a.replace('isAlpha, isShiny','isAlpha, canGigantamax, isShiny')+b[b.index('\n        const heldItemNode'):]])
edit('frontend/src/storage/item/storage-item.tsx',[lambda a,b:a.replace("'icons'>","'icons' | 'heldItem'>")])
edit('frontend/src/storage/move/move-container-fns.ts',[lambda a,b:a+'        bankId?: undefined;\n    }\n    | {\n'+b,lambda a,b:a+'            };\n'+b])
edit('frontend/src/storage/move/validation/rules/validate-root.ts',['theirs'],lambda s:once(s,"'canHeldItem' | 'canEdit'>;","'canHeldItem' | 'canEdit' | 'romHackProfile' | 'romHackSpeciesName'>;"))
edit('frontend/src/storage/move/validation/rules/validate-save-to-main.ts',[lambda a,b:b.replace("'context'>","'context' | 'romHackProfile'>")])
edit('frontend/src/storage/move/validation/utils/get-help-text.ts',['both'])
edit('frontend/src/storage/panel/storage-panel.tsx',[lambda a,b:'        {isTrading ? <TradingStoragePanel /> : '+b.strip()[1:-1]+'}\n'])
edit('frontend/src/ui/storage/storage-details/ui-details-main.tsx',[lambda a,b:b.replace('species, speciesName, level','species, speciesName, speciesNameImage, level')])
print(f'Resolved {len(resolved)} reviewed paths; not compiled or regression-tested.')
subprocess.run(['git','-C',str(root),'diff','--name-only','--diff-filter=U'],check=True)


# Second-pass candidate: keep new 2.5.3 action contracts and carry exact
# attachment references, ROM-hack gates, item actions and trading back in.
def amend(path, fn):
    p=root/path; s=fn(p.read_text()); p.write_text(s)
    subprocess.run(['git','-C',str(root),'add','--',path],check=True)
def stage(path,n):
    return subprocess.check_output(['git','-C',str(root),'show',f':{n}:{path}'],text=True)
edit('PKVault.Core/storage/data-action/EditPkmSaveAction.cs',['theirs'],lambda s:s.replace('GetEntityBySave(pkmSave.SaveId, pkmSave.IdBase)','GetEntityBySave(pkmSave.SaveId, SavePkmLoader.GetAttachmentRef(pkmSave))').replace('new(pkmVariant.Id, pkmSave.IdBase, pkmSave.Id)','new(pkmVariant.Id, SavePkmLoader.GetAttachmentRef(pkmSave), pkmSave.Id)'))
edit('PKVault.Core/storage/data-action/EvolvePkmAction.cs',[lambda a,b:b.replace('dto.IdBase, dto.Id','beforeAttachmentRef, null'), 'theirs'])
edit('PKVault.Core/storage/data-action/MovePkmAction.cs',[
    'ours',
    lambda a,b:b.replace('switchedSourcePkmDto.IdBase','SavePkmLoader.GetAttachmentRef(switchedSourcePkmDto)'),
    lambda a,b:b.replace('sourcePkmDto.IdBase','SavePkmLoader.GetAttachmentRef(sourcePkmDto)'),
    lambda a,b:a+b.replace('savePkm.IdBase','SavePkmLoader.GetAttachmentRef(savePkm)'),
    'ours',
    lambda a,b:b.replace('pkmSaveDTO.IdBase','SavePkmLoader.GetAttachmentRef(pkmSaveDTO)')
])
edit('PKVault.Core/storage/data-action/SaveDeletePkmAction.cs',['ours'],lambda s:once(s,'                if (attachedSavePkms.Count < 2)\n                {\n                    attachedVariant.AttachedSaveId = null;\n                    attachedVariant.AttachedSavePkmIdBase = null;\n                    await pkmVariantLoader.UpdateEntity(attachedVariant);\n                }','                var exactRef = SavePkmLoader.GetAttachmentRef(dto);\n                if (attachedVariant.AttachedSavePkmIdBase != exactRef && saveLoaders.Pkms.GetDtosByIdBase(dto.IdBase).Count > 1)\n                    throw new InvalidOperationException("Ambiguous legacy attachment; resolve before deleting.");\n                attachedVariant.AttachedSaveId = null;\n                attachedVariant.AttachedSavePkmIdBase = null;\n                await pkmVariantLoader.UpdateEntity(attachedVariant);'))
edit('PKVault.Core/storage/data-action/SynchronizePkmAction.cs',['ours','both'])
amend('PKVault.Core/storage/data-action/TakeHeldItemAction.cs',lambda s:s.replace('ExecuteForMain(input.PkmId)','ExecuteForMain(input.PkmId, flags)').replace('ExecuteForMain(string pkmId)','ExecuteForMain(string pkmId, DataUpdateFlags flags)').replace('new([(attached.Id, SavePkmLoader.GetAttachmentRef(dto))])','new([new(attached.Id, SavePkmLoader.GetAttachmentRef(dto), dto.Id)])').replace('new([(attachedEntity.Id, attachedEntity.AttachedSavePkmIdBase!)])','new([new(attachedEntity.Id, attachedEntity.AttachedSavePkmIdBase!, null)]), flags'))
edit('PKVault.Core/storage/routes/StorageRoute.cs',[lambda a,b:a[:a.index('    [HttpPut("pkm/evolve")]')]+b])
edit('PKVault.Core/storage/services/ActionService.cs',[
    lambda a,b:a[:a.index('    public async Task<DataUpdateFlags> MovePkmBank(')]+b,
    lambda a,b:a[:a.index('    public async Task<DataUpdateFlags> EvolvePkms(')]+b,
    'theirs'
])
# Swagger is generated from compiled routes, not hand-merged. Upstream copy is
# temporary; CI must regenerate it before building the frontend.
p='PKVault.Core/swagger.json'
(root/p).write_text(stage(p,3))
subprocess.run(['git','-C',str(root),'add','--',p],check=True); resolved.append(p)
# Use upstream details layout and extract the two fork-only actions rather than
# resurrecting the old mutation flow.
p='frontend/src/storage/details/details-actions.tsx'
s=(root/p).read_text()
blocks=list(pattern.finditer(s))
assert len(blocks)==6
up=stage(p,3)
held=blocks[4].group(1).split('        {canEvolveList.length')[0].replace('pkms.length === 1','ids.length === 1').replace('pkms[ 0 ]?.heldItem','pkmIndexQuery.data?.heldItem').replace('pkms[ 0 ]?.canEdit','pkmIndexQuery.data?.canEdit')
item=blocks[5].group(1)
item=item[item.index('        {singlePkmId'):item.index('        <UIConfirmPopover\n            label={t(\'storage.actions.release\')}')]
dropdown=s[s.index('type ItemEvolutionDropdownProps ='):]
up=up.replace("import { Group }","import { Group, Stack, Text, Tooltip }").replace("import React from 'react';","""import React from 'react';
import { PackagePlusIcon, SparklesIcon } from 'lucide-react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { UIButton } from '../../ui/form/button/ui-button';
import { usePopover } from '../../ui/interaction/focus-controls/components/popover/hooks/use-popover';
import { UIPopoverCard } from '../../ui/popover/popover-card/ui-popover-card';
import { UIPopover } from '../../ui/popover/ui-popover';
import { evolveWithItem, loadItemEvolutionOptions, type ItemEvolutionOption } from './evolution-api';
import { takeHeldItem } from './held-item-api';""")
up=up.replace("pick(pkm, [ 'id', 'boxId' ])","pick(pkm, [ 'id', 'boxId', 'heldItem', 'canEdit' ])")
hooks=blocks[3].group(1)
hooks=hooks[hooks.index('    const queryClient'):hooks.index('    const container')]
hooks=hooks.replace('pkms.length === 1 ? pkms[ 0 ]?.id : undefined','!isInventory && ids.length === 1 ? firstId : undefined')
up=up.replace('    const container =',hooks+'    const container =')
up=up.replace('            <ReleasePkmButton',held+item+'            <ReleasePkmButton')
(root/p).write_text(up+'\n'+dropdown)
subprocess.run(['git','-C',str(root),'add','--',p],check=True); resolved.append(p)
amend('frontend/src/storage/details/evolution-api.ts',lambda s:s[:s.index('    const params =',s.index('export const evolveWithItem'))]+"""    return (await customInstance<{ data: unknown; status: number; headers: Headers }>(
        '/api/storage/pkm/evolve',
        { method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ ids: [id], saveId, itemKey }) },
    )).data;
};
""")
p='frontend/src/storage/move/move-select-impl-provider.tsx'
s=(root/p).read_text(); b=list(pattern.finditer(s)); assert len(b)==2
trade=b[1].group(1)
trade=trade[trade.index("            case 'trade':"):trade.index("            case 'bank':")]
trade=trade.replace("case 'trade': {","if (target.targetContainer.type === 'trade') {").replace("if (sourceContainer.type !== 'main-item')","if (storageMode !== 'default' || sourceContainer.type !== 'main-item')").replace('pkmIds','sourceIds').replace('                    break;','                    return;').replace('                break;\n            };','                return;\n            }')
edit(p,['both',lambda a,b:trade+'\n'+b])
edit('frontend/src/storage/move/validation/rules/validate-main-to-save.ts',[
 lambda a,b:b.replace("'compatibleWithVersions'>","'compatibleWithVersions' | 'romHackProfile'>"),
 lambda a,b:"      if (slotInfos.targetSave && slotInfos.sourcePkm && (slotInfos.sourcePkm.romHackProfile\n        ? slotInfos.sourcePkm.romHackProfile !== slotInfos.targetSave.romHackProfile\n        : !slotInfos.sourcePkm.compatibleWithVersions.includes(slotInfos.targetSave.displayedVersion))) {\n",
 'theirs'
])
print('Second pass candidate paths:',len(resolved))

# Compiler found the previous two-way session merge omitted the closing method
# brace before upstream's Android directory helper. Keep the legacy retry and
# lifetime behavior, with the complete upstream helper.
amend('PKVault.Core/db/services/SessionService.cs',lambda s:once(s,'        }\n    /// Android only: DB folder is always in BaseDirectory','        }\n    }\n\n    /// Android only: DB folder is always in BaseDirectory'))

# Adapt custom services to the compiled 2.5.3 data contracts.
amend('PKVault.Core/dex/services/gen/DexTmtService.cs', lambda s: s.replace('IsOwnedShiny: isOwnedShiny,','IsOwnedShiny: isOwnedShiny,\n            IsOwnedGigantamax: false,'))
amend('PKVault.Core/shop/ShopService.cs',lambda s:once(s,'versionItems.ComboItems.Values','versionItems.ComboInventoryItems.Values'))
amend('PKVault.Core/storage/services/ItemBankService.cs',lambda s:once(s,'?.ComboItems;','?.ComboInventoryItems.ToDictionary(x => (int)x.Key, x => x.Value);'))
amend('PKVault.Core/storage/data-action/SaveDeletePkmAction.cs',lambda s:once(s,'            foreach (var pkm in attachedSavePkms.Values)','            foreach (var pkm in saveLoaders.Pkms.GetDtosByIdBase(dto.IdBase).Values)'))

# Third pass: preserve both inventory interfaces. The generated SDK lost
# GetInventoryItems because the two GET methods shared the exact same route.
amend('PKVault.Core/storage/routes/StorageRoute.cs',lambda s:once(s,'[HttpGet("inventory")]\n    public async Task<ItemInventoryStateDTO> GetInventory()', '[HttpGet("inventory/state")]\n    public async Task<ItemInventoryStateDTO> GetInventory()'))
amend('frontend/src/inventory/inventory-api.ts',lambda s:once(s,"'/api/storage/inventory'","'/api/storage/inventory/state'"))
amend('frontend/src/pokedex/details/hooks/use-pokedex-details-select.ts',lambda s:once(s,'romHackProfile: null,','romHackProfile: undefined,'))
amend('frontend/src/settings/trading/settings-trading-left.tsx',lambda s:once(s,'value ?? null,\n                    { shouldDirty: true }','value ?? undefined,\n                    { shouldDirty: true }'))
def action_labels(s):
    s=once(s,'    MoveItem: () => {','    MoveCustomItem: () => {')
    s=once(s,'        [ DataActionType.MOVE_ITEM ]: ActionLabelMap.MoveItem,\n        [ DataActionType.CREATE_ITEM_PAGE ]','        [ DataActionType.CREATE_ITEM_PAGE ]')
    s=once(s,'        [ DataActionType.MOVE_ITEM ]: ActionLabelMap.MoveItem,','        [ DataActionType.MOVE_ITEM ]: typeof parameters[ 0 ] === "number" ? ActionLabelMap.MoveItem : ActionLabelMap.MoveCustomItem,')
    return once(s,'[ DataActionType.MOVE_ITEM_PAGE ]: ActionLabelMap.MoveItem','[ DataActionType.MOVE_ITEM_PAGE ]: ActionLabelMap.MoveCustomItem')
amend('frontend/src/storage/actions/action-label.tsx',action_labels)
def action_description(s):
    marker='            [ DataActionType.MOVE_ITEM ]: () => {'
    start=s.index(marker); end=s.index('            [ DataActionType.CREATE_ITEM_PAGE ]:',start)
    custom=s[start:end]
    body=custom[len(marker):custom.rindex('            },')]
    s=s[:start]+s[end:]
    old='            [ DataActionType.MOVE_ITEM ]: () =>\n                t('
    s=once(s,old,'            [ DataActionType.MOVE_ITEM ]: () => {\n                if (typeof parameters[ 0 ] !== "number") {'+body+'                }\n                return t(')
    return once(s,"                    targetPkm: typeof parameters[ 5 ] === 'string' ? parameters[ 5 ] : '',\n                }),","                    targetPkm: typeof parameters[ 5 ] === 'string' ? parameters[ 5 ] : '',\n                });\n            },")
amend('frontend/src/storage/actions/hooks/use-action-description.ts',action_description)
amend('frontend/src/storage/move/__tests__/utils/setup-test-data-server.ts',lambda s:s.replace('        canGigantamax: false,','        canGigantamax: false,\n        romHackReadOnly: false,'))
amend('frontend/src/storage/move/hooks/use-droppable-validation.ts',lambda s:once(s,'        const sourceContainer = containerFns.getContainerValue(source.containerId);\n        const tradeItems','        const tradeItems'))
def move_guard(s):
    # Trading is not an inventory destination. Reject it before the inventory
    # switch, and guard the box-bearing destination rather than inventing an ID.
    old="                        if (sourceContainer.type === 'bank')\n                            throw new Error();"
    new="                        if (sourceContainer.type === 'bank' || typeof sourceContainer.boxId !== 'string' || typeof target.targetContainer.boxId !== 'string')\n                            throw new Error('Invalid inventory destination');"
    return once(s,old,new)
amend('frontend/src/storage/move/move-select-impl-provider.tsx',move_guard)

# The upstream inventory move action now shares the existing custom MOVE_ITEM
# color. Keep the first case (its original color) and remove only the duplicate.
def deduplicate_move_item_color(s):
    pattern=r'(?m)^\s*case DataActionType\.MOVE_ITEM:\s*\n'
    hits=list(re.finditer(pattern,s))
    if len(hits)!=2: raise RuntimeError(f'Expected two MOVE_ITEM color cases, got {len(hits)}')
    second=hits[1]
    # A case with its own statement cannot be removed safely without review.
    following=s[second.end():].lstrip()
    if not following.startswith('case ') and not following.startswith('return '): raise RuntimeError('Unexpected move color case body')
    if following.startswith('return '):
        tail=re.match(r"[ \t]*return '[^']+';\n",s[second.end():])
        if not tail: raise RuntimeError('Unexpected move color return')
        previous=s[:second.start()].rstrip()
        if previous.endswith(':'): return s[:second.start()]+s[second.end():]
        return s[:second.start()]+s[second.end()+tail.end():]
    return s[:second.start()]+s[second.end():]
amend('frontend/src/ui/actions-panel/utils/get-action-color.ts',deduplicate_move_item_color)

# Preserve all explicit JSON registrations from both sides, including custom
# fan-game Dex DTOs. This is source-generation metadata, not a reflection fallback.
def restore_json_registrations(s):
    path='PKVault.Core/router/RouteJsonContext.cs'
    baseline=subprocess.check_output(['git','-C',str(root),'show','HEAD:'+path],text=True)
    upstream=subprocess.check_output(['git','-C',str(root),'show','v2.5.3:'+path],text=True)
    attr=r'(?m)^\s*(\[JsonSerializable\(typeof\([^\n]+\)\)\])\s*$'
    existing=set(re.findall(attr,s))
    missing=[]
    for src in (baseline,upstream):
        for value in re.findall(attr,src):
            if value not in existing:
                missing.append(value)
                existing.add(value)
    # Explicitly retain the two custom dex responses used by the storage router.
    for name in ('UraniumDexStateDTO','InsurgenceDexStateDTO'):
        if re.search(r'\b(?:record|class)\s+'+name+r'\b','\n'.join(p.read_text(errors='replace') for p in (root/'PKVault.Core').rglob('*.cs'))):
            if not re.search(r'\[JsonSerializable\(typeof\((?:[\w.]+\.)?'+name+r'\)\)\]',s+'\n'+'\n'.join(missing)):
                missing.append('[JsonSerializable(typeof(PKVault.Core.storage.routes.'+name+'))]')
    if missing:
        s=once(s,'public partial class RouteJsonContext', '\n'.join(missing)+'\npublic partial class RouteJsonContext')
    print('Restored JSON attributes:',missing)
    return s
amend('PKVault.Core/router/RouteJsonContext.cs',restore_json_registrations)

# Capture the actual Gen-II DV conversion before generic personal-data repair.
# For I/V, prefer an already-valid vanilla result, rather than allowing the
# expanded Silver shiny predicate to treat a different DV signature as final.
def normalize_unown_backward(s):
    s=once(s,'        pk2.SetIVs(ConvertIVsToG2(utils.GetAllIVs(pk3)));',
        '        pk2.SetIVs(ConvertIVsToG2(utils.GetAllIVs(pk3)));\n        var convertedDV = pk2.DV16;')
    old='            Gen2ExtendedUnownShinyBridge.ApplySilverShiny(pk2, desiredForm);'
    new='''            if (Gen2ExtendedUnownShinyBridge.CanVanillaGen2RepresentForm(desiredForm))
            {
                // Retain the directly converted original stats whenever they
                // already encode the requested vanilla shiny letter.
                pk2.DV16 = convertedDV;
                if (!ShinyUtil.GetIsShinyGB(pk2.DV16) || pk2.Form != desiredForm)
                    Gen2ExtendedUnownShinyBridge.ApplyVanillaGen2Shiny(pk2, desiredForm);
                if (!ShinyUtil.GetIsShinyGB(pk2.DV16) || pk2.Form != desiredForm)
                    throw new InvalidOperationException("Vanilla shiny Unown conversion failed.");
            }
            else
                Gen2ExtendedUnownShinyBridge.ApplySilverShiny(pk2, desiredForm);'''
    return once(s,old,new)
amend('PKVault.Core/storage/services/PkmConvertService/PK3Converter.cs',normalize_unown_backward)

# Guard the final legality pass against changing a valid native DV signature.
# This also protects stock shiny Unown from changes caused by the extended rule.
def preserve_final_unown_dv(s):
    return once(s,'        pkmConverterUtils.FixCommonLegalityIssues(result, ctx);','''        ushort? protectedUnownDV = result is PK2 gbUnown &&
            gbUnown.Species == (ushort)Species.Unown && gbUnown.IsShiny
            ? gbUnown.DV16 : null;
        pkmConverterUtils.FixCommonLegalityIssues(result, ctx);
        if (protectedUnownDV.HasValue && result is PK2 repairedUnown)
            repairedUnown.DV16 = protectedUnownDV.Value;''')
amend('PKVault.Core/storage/services/PkmConvertService/PkmConvertService.cs',preserve_final_unown_dv)

# Alpha53i deliberately changed ApplySilverShiny to ALWAYS emit the exact
# mGBA extension table, even for I/V. Never use that function as the fallback
# for vanilla conversions. Add a separate stock DV selector.
def add_vanilla_gen2_selector(s):
    anchor='    public static void ApplySilverShiny(PK2 pk2, byte form)'
    return once(s,anchor,'''    public static void ApplyVanillaGen2Shiny(PK2 pk2, byte form)
    {
        if (pk2.Species != (ushort)Species.Unown || !CanVanillaGen2RepresentForm(form))
            throw new InvalidOperationException("Cannot encode that form as vanilla Gen-II shiny Unown.");
        var preferred = pk2.DV16;
        ushort? best = null;
        int bestDistance = int.MaxValue;
        // Exactly eight vanilla shiny DV signatures. Preserve the closest
        // four native DVs, without considering the custom Silver signatures.
        foreach (var attack in new[] { 2, 3, 6, 7, 10, 11, 14, 15 })
        {
            ushort candidate = (ushort)((attack << 12) | 0xAAA);
            pk2.DV16 = candidate;
            if (!ShinyUtil.GetIsShinyGB(candidate) || pk2.Form != form)
                continue;
            int distance = 0;
            for (int shift = 0; shift < 16; shift += 4)
                distance += Math.Abs(((preferred >> shift) & 15) - ((candidate >> shift) & 15));
            if (distance < bestDistance)
            {
                best = candidate;
                bestDistance = distance;
            }
        }
        if (best is null)
        {
            pk2.DV16 = preferred;
            throw new InvalidOperationException("No vanilla Gen-II shiny signature for the requested form.");
        }
        pk2.DV16 = best.Value;
    }

'''+anchor)
amend('PKVault.Core/storage/services/PkmConvertService/Gen2ExtendedUnownShinyBridge.cs',add_vanilla_gen2_selector)

# Explicit Silver destination retains the exact extension encoding for every
# letter, while generic conversion and Gold/Crystal use vanilla I/V.
amend('PKVault.Core/storage/services/PkmConvertService/PK3Converter.cs',lambda s:once(s,
    '            if (Gen2ExtendedUnownShinyBridge.CanVanillaGen2RepresentForm(desiredForm))',
    '            if (targetVersion != GameVersion.SI && Gen2ExtendedUnownShinyBridge.CanVanillaGen2RepresentForm(desiredForm))'))
# Same-format synchronization must make the same distinction.
def normalize_sync_destination(s):
    return once(s,'            Gen2ExtendedUnownShinyBridge.ApplySilverShiny(resultPk2ForTarget, desiredForm);','''            if (targetVersion != GameVersion.SI && Gen2ExtendedUnownShinyBridge.CanVanillaGen2RepresentForm(desiredForm))
                Gen2ExtendedUnownShinyBridge.ApplyVanillaGen2Shiny(resultPk2ForTarget, desiredForm);
            else
                Gen2ExtendedUnownShinyBridge.ApplySilverShiny(resultPk2ForTarget, desiredForm);''')
amend('PKVault.Core/storage/services/PkmConvertService/PkmSharePropertiesService.cs',normalize_sync_destination)

test_path='PKVault.Core.Tests/storage/Gen2VanillaUnownConversionTests.cs'
(root/test_path).write_text('''using PKHeX.Core;
using PKVault.Core;

public class Gen2VanillaUnownConversionTests
{
    [Theory]
    [InlineData(8)]
    [InlineData(21)]
    public void EveryPreferredSignatureCanResolveToNativeShiny(byte form)
    {
        var pk2 = new PK2 { Species = (ushort)Species.Unown };
        for (int raw = 0; raw <= ushort.MaxValue; raw += 97)
        {
            pk2.DV16 = (ushort)raw;
            Gen2ExtendedUnownShinyBridge.ApplyVanillaGen2Shiny(pk2, form);
            Assert.True(ShinyUtil.GetIsShinyGB(pk2.DV16));
            Assert.Equal(form, pk2.Form);
        }
    }

    [Fact]
    public void NativeSignatureIsPreserved()
    {
        var pk2 = new PK2 { Species = (ushort)Species.Unown, DV16 = 0xBAAA };
        Gen2ExtendedUnownShinyBridge.ApplyVanillaGen2Shiny(pk2, 8);
        Assert.Equal((ushort)0xBAAA, pk2.DV16);
    }
}
''')
subprocess.run(['git','-C',str(root),'add','--',test_path],check=True)

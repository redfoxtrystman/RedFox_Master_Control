#!/usr/bin/env python3
"""Apply desktop read-only integration to the 2.5.3 candidate; separate from release."""
from pathlib import Path
import shutil, sys
root = Path(sys.argv[1]).resolve()
source = Path(__file__).resolve().parent / 'desktop'
for top in ('PKVault.Core','frontend/src'):
    for p in (source / top).rglob('*'):
        if p.is_file():
            dest=root/p.relative_to(source)
            dest.parent.mkdir(parents=True,exist_ok=True)
            shutil.copyfile(p,dest)
def edit(path, old, new):
    p=root/path; s=p.read_text(encoding='utf-8-sig')
    if s.count(old)!=1: raise RuntimeError(f'Anchor mismatch: {path}: {old}')
    p.write_text(s.replace(old,new,1),encoding='utf-8')
edit('PKVault.Core/Program.cs','        services.AddScoped<StaticDataController>();','        services.AddScoped<StaticDataController>();\n        services.AddScoped<CobblemonSnapshotController>();')
edit('PKVault.Core/router/CoreRouter.cs','        typeof(StaticDataController),','        typeof(StaticDataController),\n        typeof(CobblemonSnapshotController),')
edit('PKVault.Core/router/RouteJsonContext.cs','[JsonSerializable(typeof(SettingsDTO))]','[JsonSerializable(typeof(CobblemonBankRequest))]\n[JsonSerializable(typeof(CobblemonLiveMoveRequest))]\n[JsonSerializable(typeof(CobblemonOfflineMoveRequest))]\n[JsonSerializable(typeof(CobblemonWorldRequest))]\n[JsonSerializable(typeof(CobblemonIconRequest))]\n[JsonSerializable(typeof(CobblemonSnapshotRequest))]\n[JsonSerializable(typeof(CobblemonTransferRequest))]\n[JsonSerializable(typeof(SettingsDTO))]')
edit('PKVault.Desktop/Program.cs','        Core.Program.Initialize();','        Core.Program.Initialize();\n        CobblemonSnapshotController.DesktopEnabled = true;')
edit('frontend/src/routes/pokedex.tsx','  selected: z.number().optional(),','  dexMode: z.enum([ "standard", "cobblemon" ]).optional(),\n  selected: z.number().optional(),')
edit('frontend/src/routes/pokedex.tsx','    selected: undefined,','    dexMode: undefined,\n    selected: undefined,')
edit('frontend/src/pages/pokedex.tsx','export const PokedexPage: React.FC = withErrorCatcher(\'default\', () => {', '''import { CobblemonDexProvider } from '../pokedex/cobblemon/cobblemon-dex-context';
import { CobblemonDexList } from '../pokedex/cobblemon/cobblemon-dex-list';
import { Route } from '../routes/pokedex';
const Content: React.FC = () => {
  const mode = Route.useSearch({ select: s => s.dexMode ?? 'standard' });''')
p=root/'frontend/src/pages/pokedex.tsx'; s=p.read_text()
old='<PokedexMainWrapperDetails>\n          <PokedexList />\n        </PokedexMainWrapperDetails>'
# 2.5.3 contains two responsive branches with different indentation.
import re
s,n=re.subn(r'<PokedexMainWrapperDetails>\s*<PokedexList />\s*</PokedexMainWrapperDetails>',"{mode === 'cobblemon' ? <CobblemonDexList /> : <PokedexMainWrapperDetails><PokedexList /></PokedexMainWrapperDetails>}",s)
if n!=2: raise RuntimeError(f'Expected two responsive dex branches, got {n}')
if not s.rstrip().endswith('});'): raise RuntimeError('Unexpected dex page ending')
s=s.rstrip()[:-3]+"};\nexport const PokedexPage: React.FC = withErrorCatcher('default', () => <CobblemonDexProvider><Content /></CobblemonDexProvider>);\n"
p.write_text(s)
edit('frontend/src/pokedex/filters/filters-card.tsx','export const FiltersCard:',"import { CobblemonModeToggle } from '../cobblemon/cobblemon-dex-controls';\n\nexport const FiltersCard:")
edit('frontend/src/pokedex/filters/filters-card.tsx',"    </InputWrapper>\n\n    <Stack gap='sm'>","    </InputWrapper>\n    <CobblemonModeToggle />\n\n    <Stack gap='sm'>")
edit('frontend/src/ui/pokedex/pokedex-item/ui-pokedex-item-raw.tsx','    species: number;','    species?: number;')
edit('frontend/src/ui/pokedex/pokedex-item/ui-pokedex-item-raw.tsx',"""                <Box className={classes.species} p='xs' fz='md'>
                    #{species}
                </Box>""","""                {species !== undefined && <Box className={classes.species} p='xs' fz='md'>
                    #{species}
                </Box>}""")
print('Applied local Cobblemon read-only desktop integration; no transfer mutation endpoints.')

# Keep the exported page wrapper and its render component in separate modules
# so React Fast Refresh retains the normal PKVault development semantics.
page=root/'frontend/src/pages/pokedex.tsx'
s=page.read_text()
wrapper="export const PokedexPage: React.FC = withErrorCatcher('default', () => <CobblemonDexProvider><Content /></CobblemonDexProvider>);"
if s.count(wrapper)!=1: raise RuntimeError('Unexpected Pokédex wrapper')
content=s.replace(wrapper,'').replace("import { withErrorCatcher } from '../error/with-error-catcher';\n",'').replace("import { CobblemonDexProvider } from '../pokedex/cobblemon/cobblemon-dex-context';\n",'').replace('const Content: React.FC =','export const CobblemonPokedexContent: React.FC =')
(page.parent/'pokedex-content.tsx').write_text(content)
page.write_text("""import React from 'react';
import { withErrorCatcher } from '../error/with-error-catcher';
import { CobblemonPokedexContent } from './pokedex-content';

export const PokedexPage: React.FC = withErrorCatcher('default', () => <CobblemonPokedexContent />);
""")

# World selection and connection state are application-wide, not part of Dex.
edit('frontend/src/pages/__root.tsx','export const RootPage:',"import { CobblemonDexProvider } from '../pokedex/cobblemon/cobblemon-dex-context';\n\nexport const RootPage:")
edit('frontend/src/pages/__root.tsx','    <HistoryContext.Provider>','    <CobblemonDexProvider><HistoryContext.Provider>')
edit('frontend/src/pages/__root.tsx','    </HistoryContext.Provider>','    </HistoryContext.Provider></CobblemonDexProvider>')
edit('frontend/src/pages/saves.tsx','export const SavesPage:',"import { CobblemonSaveEntries } from '../pokedex/cobblemon/cobblemon-world-card';\n\nexport const SavesPage:")
edit('frontend/src/pages/saves.tsx',"      <Card.Section inheritPadding withBorder py='inherit'>\n        <Group justify='center'>","      <CobblemonSaveEntries />\n      <Card.Section inheritPadding withBorder py='inherit'>\n        <Group justify='center'>")
# Select a Minecraft world per existing panel, not a page-wide mode.
edit('frontend/src/routes/storage.tsx','const searchSchema = z.object({','const searchSchema = z.object({\n  nativeWorldLeft: z.string().optional(),\n  nativeWorldRight: z.string().optional(),')
edit('frontend/src/pages/saves.tsx','                    storages: [','                    nativeWorldLeft: undefined,\n                    nativeWorldRight: undefined,\n                    storages: [')
# Keep the actual storage page and both ordinary wrappers. The wrapper selects
# the native content only for its own panel; the other panel is unchanged.
p=root/'frontend/src/storage/panel/storage-panel-wrapper-details.tsx'
s=p.read_text()
anchor='export const StoragePanelWrapperDetails: React.FC = () => {'
if s.count(anchor)!=1: raise RuntimeError('Storage wrapper changed')
s=s.replace(anchor,"import { CobblemonStorageView } from '../../pokedex/cobblemon/cobblemon-storage-view';\n\nconst StandardStoragePanelWrapperDetails: React.FC = () => {",1)
s+="""
export const StoragePanelWrapperDetails: React.FC = () => {
    const {storageIndex}=useCurrentStorage();
    const path=Route.useSearch({select:s=>storageIndex===0?s.nativeWorldLeft:s.nativeWorldRight});
    return path?<CobblemonStorageView key={path} path={path}/>:<StandardStoragePanelWrapperDetails/>;
};
"""
p.write_text(s)
# Do not expose PKHeX's ordinary cross-panel move controls for native records.
edit('frontend/src/pages/storage.tsx','export const StoragePage:',"import { Route as StorageRoute } from '../routes/storage';\n\nexport const StoragePage:")
edit('frontend/src/pages/storage.tsx',"  console.log('page storage')","  const native=StorageRoute.useSearch({select:s=>!!(s.nativeWorldLeft||s.nativeWorldRight)});\n  console.log('page storage')")
edit('frontend/src/pages/storage.tsx','middle={<StorageContentMiddle />}','middle={native ? null : <StorageContentMiddle />}')

# The existing Settings save-directory result list recognizes Minecraft worlds.
# Do not pass level.dat to PKHeX's file scanner or change its matcher.
edit('PKVault.Core/settings/routes/SettingsRoute.cs', '        var results = fileIOService.Matcher.SearchPaths(globs);', '''        var results = fileIOService.Matcher.SearchPaths(globs);
        if (CobblemonSnapshotController.DesktopEnabled)
            foreach (var world in CobblemonSnapshotController.DiscoverWorlds(globs))
            {
                var path = world!.GetValue<string>();
                if (!results.Contains(path)) results.Add(path);
            }''')

# Add native world entries to the existing Storage game selector, too.
p=root/'frontend/src/storage/panel/game-list/storage-panel-game-list.tsx'
s=p.read_text()
def swap(old,new):
    global s
    if s.count(old)!=1: raise RuntimeError('Storage game selector anchor: '+old)
    s=s.replace(old,new,1)
swap("import { GameExpanded }", "import { useCobblemonWorlds } from '../../../pokedex/cobblemon/use-cobblemon-worlds';\nimport { useCobblemonDex } from '../../../pokedex/cobblemon/cobblemon-dex-state';\nimport { UIGameExpanded } from '../../../ui/storage/storage-panel/game-list/ui-game-expanded';\nimport { GameExpanded }")
swap("    const staticData = useStaticData();","    const staticData = useStaticData();\n    const {worlds}=useCobblemonWorlds();\n    const {connect,snapshot}=useCobblemonDex();")
# The customized selector starts with a Trading branch, upstream starts
# with saveId. Prepend the native case without changing either expression.
value_anchor="    const value = "
swap(value_anchor,"    const storageIndex=useCurrentStorage().storageIndex;\n    const nativePath=Route.useSearch({select:s=>storageIndex===0?s.nativeWorldLeft:s.nativeWorldRight});\n    const value = nativePath ? 'minecraft:'+nativePath : ")
swap("    const onChange = (id: string) => {","""    const onChange = (id: string) => {
        if(id.startsWith('minecraft:')){
            const path=id.slice('minecraft:'.length);
            connect(path);
            void navigate({search:s=>({...s,
                nativeWorldLeft:storageIndex===0?path:s.nativeWorldLeft===path?path:undefined,
                nativeWorldRight:storageIndex===1?path:s.nativeWorldRight===path?path:undefined,
                selected:undefined})});
            return;
        }
        """)
# Both branches use setStorage; the fork adds trade and boxId fields.
swap("                    storages: setStorage(search.storages, {", """                    ...(storageIndex===0?{nativeWorldLeft:undefined}:{nativeWorldRight:undefined}),
                    storages: setStorage(search.storages, {""")
swap("            ...saveInfos.map", r"""            ...worlds.map((path): UIGameData=>({id:'minecraft:'+path,imgSrc:snapshot?.grassBlockIconUrl??'',label:path.split(/[\\/]/).filter(Boolean).pop()??path})),
            ...saveInfos.map""")
# Keep the original fork's Trading and other conditional branches exactly
# as they are. Replace only the ordinary save-card component binding.
swap("import { GameExpanded } from './game-expanded';", "import { GameExpanded as StandardGameExpanded } from './game-expanded';")
swap("type SavesSort =", """const GameExpanded: React.FC<React.ComponentProps<typeof StandardGameExpanded>> = props =>
    props.id.startsWith('minecraft:') ? <UIGameExpanded {...props} generation='Minecraft' path={props.id.slice('minecraft:'.length)}/> : <StandardGameExpanded {...props}/>;

type SavesSort =""")
p.write_text(s)

# Native custody occupies existing bank coordinates, never a fake PKHeX PKM.
# Guard regular insertion, update, deletion and resize at the common loaders.
p=root/'PKVault.Core/db/loader/PkmVariantLoader.cs'
s=p.read_text()
def replace_once(old,new):
    global s
    if s.count(old)!=1: raise RuntimeError('Shared bank guard anchor: '+old)
    s=s.replace(old,new,1)
replace_once('    private readonly string appPath;','    private readonly string appPath;\n    private readonly string nativeStoragePath;')
replace_once('        appPath = settings.AppDirectory;','        appPath = settings.AppDirectory;\n        nativeStoragePath = settings.GetStoragePath();')
replace_once('        var box = payload.Box;','        var box = payload.Box;\n        await Cobblemon.CobblemonOfflineBank.GuardSharedSlot(nativeStoragePath,box.Id,payload.BoxSlot);')
replace_once('    public async Task UpdateEntity(PkmVariantEntity entity, BoxDTO? box = null)\n    {','    public async Task UpdateEntity(PkmVariantEntity entity, BoxDTO? box = null)\n    {\n        await Cobblemon.CobblemonOfflineBank.GuardSharedSlot(nativeStoragePath,entity.BoxId,entity.BoxSlot);')
p.write_text(s)
p=root/'PKVault.Core/db/loader/BoxLoader.cs'
s=p.read_text()
replace_once('    public override async Task DeleteEntity(BoxEntity entity)\n    {','''    public override async Task UpdateEntity(BoxEntity entity)
    {
        var settings=sp.GetService<ISettingsService>();
        if(settings!=null)await Cobblemon.CobblemonOfflineBank.GuardSharedBox(settings.GetSettings().GetStoragePath(),entity.Id,entity.Type==BoxType.Box?entity.SlotCount:null);
        await base.UpdateEntity(entity);
    }

    public override async Task DeleteEntity(BoxEntity entity)
    {
        var settings=sp.GetService<ISettingsService>();
        if(settings!=null)await Cobblemon.CobblemonOfflineBank.GuardSharedBox(settings.GetSettings().GetStoragePath(),entity.Id);''')
p.write_text(s)
# Serialize desktop mutation routes so a normal staged move cannot race the
# native bank occupancy check. GET requests stay concurrent.
p=root/'PKVault.Core/router/CoreRouter.cs'
s=p.read_text()
replace_once('    public readonly IEnumerable<CoreRoute> Routes = GetAllRoutes();','    public readonly IEnumerable<CoreRoute> Routes = GetAllRoutes();\n    private static readonly SemaphoreSlim NativeMutationGate = new(1,1);')
replace_once('        var queries = HttpUtility.ParseQueryString(queriesString);','        var queries = HttpUtility.ParseQueryString(queriesString);\n        bool gate = CobblemonSnapshotController.DesktopEnabled && httpMethod != "GET";\n        if(gate)await NativeMutationGate.WaitAsync();')
replace_once('            sw.Stop();','            if(gate)NativeMutationGate.Release();\n            sw.Stop();')
p.write_text(s)

# Insert native cells into the *actual* main-box grid, with ordinary
# StorageMainItem and StorageItemPlaceholder behavior retained.
p=root/'frontend/src/storage/panel/items/storage-panel-items.tsx'
s=p.read_text()
replace_once("import { StorageItemPlaceholder }", "import { CobblemonSharedCell, CobblemonSharedDropTarget } from '../../../pokedex/cobblemon/cobblemon-shared-slots';\nimport { useSharedNativeSlots } from '../../../pokedex/cobblemon/use-shared-native-slots';\nimport { StorageItemPlaceholder }")
replace_once("    const selectCtx = useSelectContext();","    const sharedNative=useSharedNativeSlots(saveId===null);\n    const selectCtx = useSelectContext();")
replace_once("        if (!id)\n            return <StorageItemPlaceholder", """        const native=saveId===null?sharedNative.find(e=>e.sharedBoxId===String(boxId)&&e.sharedSlot===i):undefined;
        if(!id&&native)return <CobblemonSharedCell key={nodeId} entry={native}/>;
        if(!id&&saveId===null&&boxId!==undefined)return <CobblemonSharedDropTarget key={nodeId} boxId={String(boxId)} slot={i}>
            <StorageItemPlaceholder nodeId={nodeId} saveId={saveId} boxId={String(boxId)} slot={i} loading={isPending}/>
        </CobblemonSharedDropTarget>;
        if (!id)
            return <StorageItemPlaceholder""")
replace_once("    const emptyBox = pkmIds.every(id => !id);","    const emptyBox = pkmIds.every(id => !id) && !sharedNative.some(e=>e.sharedBoxId===String(boxId));")
p.write_text(s)
p=root/'frontend/src/storage/panel/footer/storage-panel-footer.tsx'
s=p.read_text()
replace_once("import { usePkmIndex }","import { useSharedNativeSlots } from '../../../pokedex/cobblemon/use-shared-native-slots';\nimport { usePkmIndex }")
replace_once("    const { saveId = null, boxId, box } = storage.data ?? {};","    const { saveId = null, boxId, box } = storage.data ?? {};\n    const shared=useSharedNativeSlots(saveId===null);")
replace_once("pkmCount={pkmCountQuery.data ?? 0}","pkmCount={(pkmCountQuery.data ?? 0)+shared.filter(e=>e.sharedBoxId===String(boxId)).length}")
replace_once("pkmTotalCount={pkmTotalCountQuery.data ?? 0}","pkmTotalCount={(pkmTotalCountQuery.data ?? 0)+shared.length}")
p.write_text(s)

# A native panel does not occupy the normal bank box selected by the
# other panel. Preserve the ordinary fallback and duplicate-box rules.
p=root/'frontend/src/storage/panel/hooks/use-current-storage-with-fallback.ts'
s=p.read_text()
replace_once('                otherStorage.getStorage(search.storages),','                (storageIndex===0?search.nativeWorldRight:search.nativeWorldLeft)?undefined:otherStorage.getStorage(search.storages),')
replace_once('            const storage = otherStorage.getStorage(search.storages);','            if(storageIndex===0?search.nativeWorldRight:search.nativeWorldLeft)return;\n            const storage = otherStorage.getStorage(search.storages);')
p.write_text(s)

# Native records use the same gesture/selection engine as every cartridge.
# The adapter is called before ordinary PKHeX routing, with no fake PKM.
p=root/'frontend/src/storage/move/move-select-impl-provider.tsx'
s=p.read_text()
replace_once("import { useCanMove }", "import { useNativeDragFilter, useNativeMoveAdapter, isNativeId } from '../../pokedex/cobblemon/native-move-adapter';\nimport { useCanMove }")
replace_once("    const canMoveFn = useCanMove(container, ids);","    const canMoveFn = useCanMove(container, ids);\n    const nativeFilter=useNativeDragFilter(container,ids);")
replace_once("    return params => canMoveFn(params?.attached ?? false);","    return params => ids.some(isNativeId)?nativeFilter(params?.attached??false):canMoveFn(params?.attached ?? false);")
replace_once("    const onDrop = useOnDrop();","    const onDrop = useOnDrop();\n    const native=useNativeMoveAdapter();")
replace_once("            getTargetAllPositions={getTargetAllPositions}","            getTargetAllPositions={(source,target)=>native.targetPositions(source,target)??getTargetAllPositions(source,target)}")
replace_once("            dragStartComputeSlotStates={dragStartComputeSlotStates}","            dragStartComputeSlotStates={source=>native.validate(source,()=>dragStartComputeSlotStates(source))}")
replace_once("            onDrop={onDrop}","            onDrop={async(source,target)=>{if(!await native.drop(source,target))await onDrop(source,target);}}")
p.write_text(s)

# The same details component supports namespaced species that have no official
# Pokédex number. Do not link them to unrelated PKHeX dex records.
edit('frontend/src/ui/storage/storage-details/ui-details-main.tsx','    species: number;','    species?: number;\n    showDexLink?: boolean;')
edit('frontend/src/ui/storage/storage-details/ui-details-main.tsx','    species, speciesName,','    species, showDexLink = true, speciesName,')
edit('frontend/src/ui/storage/storage-details/ui-details-main.tsx',"<Text component='b' size='lg'>#{getSpeciesNO(species)}</Text>","{species !== undefined && <Text component='b' size='lg'>#{getSpeciesNO(species)}</Text>}")
edit('frontend/src/ui/storage/storage-details/ui-details-main.tsx','                <UIButton\n                    component={StorageRoute.Link}','                {showDexLink && species !== undefined && <UIButton\n                    component={StorageRoute.Link}')
edit('frontend/src/ui/storage/storage-details/ui-details-main.tsx',"                    {t('details.dex')}\n                </UIButton>","                    {t('details.dex')}\n                </UIButton>}")

# Native moves enter the existing session action history. Do not auto-write
# them on drag. Save executes the native action, and Undo resets the preview.
edit('PKVault.Core/db/services/SessionService.cs','        Actions.Clear();\n\n        StartTask = Task.Run','        Cobblemon.CobblemonEditSession.Reset();\n        Actions.Clear();\n\n        StartTask = Task.Run')
edit('PKVault.Core/storage/services/ActionService.cs','        Log.Information("SAVING IN PROGRESS");','''        if(Cobblemon.CobblemonEditSession.HasPending)
        {
            if(sessionService.Actions.Count!=1)throw new InvalidOperationException("Native and standard edits must be saved separately.");
            // The standard backup restore does not cover native world
            // custody files. Native writers use their own exact backups and
            // journal; never roll back unrelated cartridge/DB files on error.
            await Cobblemon.CobblemonEditSession.Commit();
            await sessionService.StartNewSession(checkInitialActions:false,flags);
            return flags;
        }

        Log.Information("SAVING IN PROGRESS");''')
edit('PKVault.Core/storage/services/ActionService.cs','        async Task<DataActionPayload> applyFn(IServiceScope scope, DataUpdateFlags flags)','        if(Cobblemon.CobblemonEditSession.HasPending)throw new InvalidOperationException("Save or discard the pending Cobblemon move first.");\n        async Task<DataActionPayload> applyFn(IServiceScope scope, DataUpdateFlags flags)')
edit('frontend/src/storage/actions/hooks/use-action-description.ts','        return switchUtil(type, {','''        if(type===DataActionType.MOVE_PKM&&parameters[7]==='COBBLEMON_NATIVE')
            return String(parameters[0])+' · '+String(parameters[8])+' → '+String(parameters[9])+' / '+String(parameters[3])+' '+String(parameters[4]);
        return switchUtil(type, {''')

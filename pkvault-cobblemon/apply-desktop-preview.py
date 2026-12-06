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
edit('PKVault.Core/router/RouteJsonContext.cs','[JsonSerializable(typeof(SettingsDTO))]','[JsonSerializable(typeof(CobblemonBankRequest))]\n[JsonSerializable(typeof(CobblemonLiveMoveRequest))]\n[JsonSerializable(typeof(CobblemonOfflineMoveRequest))]\n[JsonSerializable(typeof(CobblemonWorldRequest))]\n[JsonSerializable(typeof(CobblemonSnapshotRequest))]\n[JsonSerializable(typeof(CobblemonTransferRequest))]\n[JsonSerializable(typeof(SettingsDTO))]')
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
swap("    const value = saveId !== undefined","    const storageIndex=useCurrentStorage().storageIndex;\n    const nativePath=Route.useSearch({select:s=>storageIndex===0?s.nativeWorldLeft:s.nativeWorldRight});\n    const value = nativePath ? 'minecraft:'+nativePath : saveId !== undefined")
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
        if(nativePath)void navigate({search:s=>({...s,
            ...(storageIndex===0?{nativeWorldLeft:undefined}:{nativeWorldRight:undefined}),
            selected:undefined})});
        """)
swap("            ...saveInfos.map", r"""            ...worlds.map((path): UIGameData=>({id:'minecraft:'+path,imgSrc:snapshot?.grassBlockIconUrl??'',label:path.split(/[\\/]/).filter(Boolean).pop()??path})),
            ...saveInfos.map""")
# Keep the original fork's Trading and other conditional branches exactly
# as they are. Replace only the ordinary save-card component binding.
swap("import { GameExpanded } from './game-expanded';", "import { GameExpanded as StandardGameExpanded } from './game-expanded';")
swap("type SavesSort =", """const GameExpanded: React.FC<React.ComponentProps<typeof StandardGameExpanded>> = props =>
    props.id.startsWith('minecraft:') ? <UIGameExpanded {...props} generation='Minecraft' path={props.id.slice('minecraft:'.length)}/> : <StandardGameExpanded {...props}/>;

type SavesSort =""")
p.write_text(s)

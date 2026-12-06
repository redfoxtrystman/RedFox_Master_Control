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
edit('frontend/src/pages/saves.tsx','export const SavesPage:',"import { CobblemonWorldCard } from '../pokedex/cobblemon/cobblemon-world-card';\n\nexport const SavesPage:")
edit('frontend/src/pages/saves.tsx','      {!isLoading && saveInfos.length === 0','      <CobblemonWorldCard />\n      {!isLoading && saveInfos.length === 0')
edit('frontend/src/routes/storage.tsx','const searchSchema = z.object({','const searchSchema = z.object({\n  cobblemon: z.boolean().optional(),')
edit('frontend/src/pages/storage.tsx','export const StoragePage:',"import { CobblemonStorageView } from '../pokedex/cobblemon/cobblemon-storage-view';\nimport { Route as StorageRoute } from '../routes/storage';\n\nexport const StoragePage:")
edit('frontend/src/pages/storage.tsx',"  console.log('page storage')","  const cobblemon = StorageRoute.useSearch({select:s=>s.cobblemon ?? false});\n  console.log('page storage')")
edit('frontend/src/pages/storage.tsx','right={<StoragePanelWrapperDetails />}','right={cobblemon ? <CobblemonStorageView /> : <StoragePanelWrapperDetails />}')

# Restore normal game navigation even when a previous world selection is retained.
edit('frontend/src/pages/saves.tsx','                    storages: [','                    cobblemon: false,\n                    storages: [')
# Allow returning to Minecraft from the existing game selection row.
edit('frontend/src/storage/panel/game-list/storage-panel-game-list.tsx','export const StoragePanelGameList:',"import { useCobblemonDex } from '../../../pokedex/cobblemon/cobblemon-dex-state';\n\nexport const StoragePanelGameList:")
edit('frontend/src/storage/panel/game-list/storage-panel-game-list.tsx','    const t', '    const t') if False else None
edit('frontend/src/storage/panel/game-list/storage-panel-game-list.tsx','    const { t } = useTranslate();','    const { t } = useTranslate();\n    const { worldPath, snapshot } = useCobblemonDex();\n    const { storageIndex } = useCurrentStorage();')
# One native world is currently selected, on the right panel only.
edit('frontend/src/storage/panel/game-list/storage-panel-game-list.tsx','        const saveId = id === pkvaultStorageId ? null : Number(id);','''        if (id === 'cobblemon') {
            navigate({ search: search => ({...search, cobblemon:true,selected:undefined}) });
            return;
        }
        const saveId = id === pkvaultStorageId ? null : Number(id);''')
edit('frontend/src/storage/panel/game-list/storage-panel-game-list.tsx','                    storages: setStorage(search.storages, { saveId }),','                    cobblemon: storageIndex === 1 ? false : search.cobblemon,\n                    storages: setStorage(search.storages, { saveId }),')
edit('frontend/src/storage/panel/game-list/storage-panel-game-list.tsx','            ...saveInfos.map','            ...(worldPath && storageIndex === 1 ? [{id:"cobblemon",imgSrc:snapshot?.grassBlockIconUrl ?? "/logo.svg",label:"Minecraft / Cobblemon"}] : []),\n            ...saveInfos.map')
edit('frontend/src/storage/panel/game-list/storage-panel-game-list.tsx','renderHoverCard={({ item, selected }, { reduce }) => item.id === pkvaultStorageId','renderHoverCard={({ item, selected }, { reduce }) => item.id === "cobblemon" ? <UIButton name="open-cobblemon" controlLabel="Minecraft" onClick={()=>{onChange(item.id);reduce();}}>Minecraft / Cobblemon</UIButton> : item.id === pkvaultStorageId')
edit('frontend/src/storage/panel/game-list/storage-panel-game-list.tsx','            item.id === pkvaultStorageId\n                ? <GamePkvaultExpanded','            item.id === "cobblemon" ? <UIButton key={item.id} name="open-cobblemon-expanded" controlLabel="Minecraft" onClick={()=>{onChange(item.id);reduce();}}>Minecraft / Cobblemon</UIButton> : item.id === pkvaultStorageId\n                ? <GamePkvaultExpanded')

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
edit('PKVault.Core/router/RouteJsonContext.cs','[JsonSerializable(typeof(SettingsDTO))]','[JsonSerializable(typeof(CobblemonSnapshotRequest))]\n[JsonSerializable(typeof(CobblemonTransferRequest))]\n[JsonSerializable(typeof(SettingsDTO))]')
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
edit('frontend/src/pokedex/filters/filters-card.tsx','export const FiltersCard:',"import { Route } from '../../routes/pokedex';\nimport { CobblemonConnectionControls, CobblemonModeToggle } from '../cobblemon/cobblemon-dex-controls';\n\nexport const FiltersCard:")
edit('frontend/src/pokedex/filters/filters-card.tsx','  return <UIPokedexFilters','  const mode = Route.useSearch({ select: s => s.dexMode ?? "standard" });\n  return <UIPokedexFilters')
edit('frontend/src/pokedex/filters/filters-card.tsx','    <FilterSpecies />','    {mode === "standard" && <>\n    <FilterSpecies />')
edit('frontend/src/pokedex/filters/filters-card.tsx',"    </InputWrapper>\n\n    <Stack gap='sm'>","    </InputWrapper>\n    </>}\n    <CobblemonModeToggle />\n    {mode === 'cobblemon' ? <CobblemonConnectionControls /> : <Stack gap='sm'>")
edit('frontend/src/pokedex/filters/filters-card.tsx','    </Stack>\n  </UIPokedexFilters>;','    </Stack>}\n  </UIPokedexFilters>;')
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
import { CobblemonDexProvider } from '../pokedex/cobblemon/cobblemon-dex-context';
import { CobblemonPokedexContent } from './pokedex-content';

export const PokedexPage: React.FC = withErrorCatcher('default', () => <CobblemonDexProvider><CobblemonPokedexContent /></CobblemonDexProvider>);
""")

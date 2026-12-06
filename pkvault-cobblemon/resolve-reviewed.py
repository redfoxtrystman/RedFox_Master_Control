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

#!/usr/bin/env python3
"""Keep upstream inventory management optional without changing custom item storage."""
import re, sys
from pathlib import Path
root=Path(sys.argv[1]).resolve()
def edit(path, fn):
    p=root/path;s=p.read_text(encoding='utf-8-sig');n=fn(s)
    if n==s: raise RuntimeError('No change: '+path)
    p.write_text(n,encoding='utf-8')
def once(s,old,new):
    if s.count(old)!=1: raise RuntimeError(f'Expected one anchor ({s.count(old)}): {old}')
    return s.replace(old,new,1)
def settings(s):
    start=s.index('public record SettingsMutableDTO(')
    end=s.index('\n);',start)
    return s[:end].rstrip()+',\n    bool EnableOfficialItemSupport = true'+s[end:]
edit('PKVault.Core/settings/dto/SettingsDTO.cs',settings)
# A settings switch cannot be committed while native actions are staged.
edit('PKVault.Core/settings/routes/SettingsRoute.cs',lambda s:once(s,
    '        DataUpdateFlags flags = new();',
    '''        if (settingsMutable.EnableOfficialItemSupport != settingsService.GetSettings().SettingsMutable.EnableOfficialItemSupport
            && !sessionService.HasEmptyActionList())
            throw new InvalidOperationException("Save or cancel pending actions before changing official item support.");

        DataUpdateFlags flags = new();'''))
# Block only the official typed MoveItem actions. The custom item bank has
# its own endpoints and methods; do not block the shared held-item API.
def actions(s):
    for name,typ in [('MoveItem','MoveItemActionInput'),('MoveItemBank','MoveItemBankActionInput')]:
        anchor=f'    public async Task<DataUpdateFlags> {name}({typ} input)\n    {{'
        s=once(s,anchor,anchor+'''
        if (!settingsService.GetSettings().SettingsMutable.EnableOfficialItemSupport)
            throw new InvalidOperationException("Official item support is disabled.");''')
    anchor='    public async Task<DataUpdateFlags> MainUpdateBox(MainUpdateBoxActionInput input)\n    {\n        using var scope = sp.CreateScope();'
    s=once(s,anchor,anchor+'''
        if (!settingsService.GetSettings().SettingsMutable.EnableOfficialItemSupport)
        {
            var original = await scope.ServiceProvider.GetRequiredService<IBoxLoader>().GetEntityRequired(input.boxId);
            if (input.type == BoxType.Inventory || original.Type == BoxType.Inventory)
                throw new InvalidOperationException("Official item boxes are disabled.");
        }''')
    anchor='    public async Task<DataUpdateFlags> MainDeleteBox(string boxId)\n    {\n        using var scope = sp.CreateScope();'
    s=once(s,anchor,anchor+'''
        if (!settingsService.GetSettings().SettingsMutable.EnableOfficialItemSupport)
        {
            var original = await scope.ServiceProvider.GetRequiredService<IBoxLoader>().GetEntityRequired(boxId);
            if (original.Type == BoxType.Inventory)
                throw new InvalidOperationException("Re-enable official item support before deleting an item box.");
        }''')
    anchor='    public async Task<DataUpdateFlags> MainDeleteBank(string bankId)\n    {\n        using var scope = sp.CreateScope();'
    return once(s,anchor,anchor+'''
        if (!settingsService.GetSettings().SettingsMutable.EnableOfficialItemSupport)
        {
            var boxes = await scope.ServiceProvider.GetRequiredService<IBoxLoader>().GetEntitiesByBank(bankId);
            var inventory = scope.ServiceProvider.GetRequiredService<IInventoryLoader>();
            foreach (var box in boxes.Values.Where(b => b.Type == BoxType.Inventory))
                if ((await inventory.GetEntitiesForBox(box.IdInt)).Count > 0)
                    throw new InvalidOperationException("This bank contains hidden official items. Re-enable official item support before deleting it.");
        }''')
edit('PKVault.Core/storage/services/ActionService.cs',actions)

# Native settings UI; keep SHOW_INVENTORY, SHOW_SHOP and SHOW_QUESTS unchanged.
edit('frontend/src/settings/main/settings-main-left.tsx',lambda s:once(s,
    "                <UIInputLabel leftSection={<Gamepad2Icon />} forInput='enable-gamepad'",
    """                <UIInputLabel forInput='enableOfficialItemSupport'
                    label='Official PKVault item support'
                    description='Show upstream item boxes and backpack mode. Turning this off keeps their stored items safe and leaves the custom inventory, Shop and Quests available.'
                />
                <UISwitch
                    {...form.register('enableOfficialItemSupport')}
                    defaultChecked={form.getValues('enableOfficialItemSupport') ?? true}
                    disabled={!settings?.canUpdateSettings}
                    controlLabel='Official PKVault item support'
                    ml='auto'
                    mt='sm'
                />

                <UIInputLabel leftSection={<Gamepad2Icon />} forInput='enable-gamepad'"""))
# Use a shared setting accessor and filter at the view layer, not DB or save
# loaders. This keeps the hidden items intact when saving other changes.
helper=root/'frontend/src/hooks/use-official-item-support.ts'
helper.write_text("""import { BoxType } from '../data/sdk/model';
import { useSettingsGet } from '../data/sdk/settings/settings.gen';
import type { storageGetBoxesResponseSuccess } from '../data/sdk/storage/storage.gen';

export const useOfficialItemSupport = () =>
    useSettingsGet().data?.data.settingsMutable.enableOfficialItemSupport ?? true;

export const visibleOfficialBoxes = (data: storageGetBoxesResponseSuccess | undefined, enabled: boolean) =>
    !data || enabled ? data : { ...data, data: data.data.filter(box => box.type !== BoxType.Inventory) };
""")
def filtered(s):
    s="import { useOfficialItemSupport, visibleOfficialBoxes } from '../../../hooks/use-official-item-support';\n"+s
    return once(s,'    const { data } = query;','    const enabled = useOfficialItemSupport();\n    const data = visibleOfficialBoxes(query.data, enabled);')
edit('frontend/src/storage/panel/hooks/use-filtered-boxes.ts',filtered)
def bank(s):
    s="import { useOfficialItemSupport, visibleOfficialBoxes } from '../../hooks/use-official-item-support';\n"+s
    s=s.replace('        const boxesQuery = useStorageGetBoxes();','        const boxesQuery = useStorageGetBoxes();\n        const officialEnabled = useOfficialItemSupport();')
    s=once(s,'                boxesQuery.data,','                visibleOfficialBoxes(boxesQuery.data, officialEnabled),')
    return once(s,'                boxesQuery.data?.data.find(box => box.bankId === bank.id)?.idInt,','                visibleOfficialBoxes(boxesQuery.data, officialEnabled)?.data.find(box => box.bankId === bank.id)?.idInt,')
edit('frontend/src/storage/bank/bank-context.tsx',bank)
# A saved layout pointing to an invisible inventory box falls back to a
# visible Pokemon box. Never mutate the remembered bank layout on toggle.
edit('frontend/src/storage/panel/hooks/utils/get-final-box.ts',lambda s:once(s,
    '        if (boxIdRaw !== undefined)\n            return boxes?.data.find(box => box.idInt === boxIdRaw);',
    '        if (boxIdRaw !== undefined) {\n            const selected = boxes?.data.find(box => box.idInt === boxIdRaw);\n            if (selected) return selected;\n        }'))
# Prevent the global mode staying in inventory after disabling it.
def mode(s):
    s="import { useOfficialItemSupport } from '../../../hooks/use-official-item-support';\n"+s
    return once(s,"    return <storageModeContext.Provider",'''    const officialEnabled = useOfficialItemSupport();
    React.useEffect(() => {
        if (!officialEnabled && useStorageModeStore.getState().state === 'inventory')
            useStorageModeStore.getState().dispatch('default');
    }, [ officialEnabled, useStorageModeStore ]);

    return <storageModeContext.Provider''')
edit('frontend/src/ui/inventory/context/storage-mode-provider.tsx',mode)
def mode_button(s):
    s="import { useOfficialItemSupport } from '../../../../hooks/use-official-item-support';\n"+s
    s=once(s,'    const enableStorageMode =','    const officialEnabled = useOfficialItemSupport();\n    const enableStorageMode =')
    return once(s,'            left={enableStorageMode','            left={!officialEnabled ? undefined : enableStorageMode')
edit('frontend/src/ui/storage/storage-panel/box-list/ui-storage-panel-box-list.tsx',mode_button)
def box_edit(s):
    s="import { useOfficialItemSupport } from '../../../../hooks/use-official-item-support';\n"+s
    s=once(s,'    const { t } = useTranslate();','    const { t } = useTranslate();\n    const officialEnabled = useOfficialItemSupport();')
    return once(s,'data={Object.entries(BoxType).map(([ key, value ]) => ({','data={Object.entries(BoxType).filter(([, value]) => officialEnabled || value !== BoxType.Inventory).map(([ key, value ]) => ({')
edit('frontend/src/ui/storage/storage-panel/box-list/ui-box-edit.tsx',box_edit)

test=root/'PKVault.Core.Tests/settings/OfficialItemSupportSettingsTests.cs'
test.parent.mkdir(parents=True,exist_ok=True)
test.write_text("""using System.Text.Json;
using PKVault.Core;

public class OfficialItemSupportSettingsTests
{
    [Fact]
    public void ExistingConfigDefaultsToEnabledAndDisabledRoundTrips()
    {
        var original = new SettingsMutableDTO("", [], [], "", "", false, false);
        Assert.True(original.EnableOfficialItemSupport);
        var json = JsonSerializer.Serialize(original with { EnableOfficialItemSupport = false }, SettingsMutableDTOJsonContext.Default.SettingsMutableDTO);
        var read = JsonSerializer.Deserialize(json, SettingsMutableDTOJsonContext.Default.SettingsMutableDTO)!;
        Assert.False(read.EnableOfficialItemSupport);
        var legacy = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        legacy.Remove("EnableOfficialItemSupport");
        var migrated = JsonSerializer.Deserialize(legacy.ToJsonString(), SettingsMutableDTOJsonContext.Default.SettingsMutableDTO)!;
        Assert.True(migrated.EnableOfficialItemSupport);
    }
}
""")
print('Official item support toggle installed; custom inventory endpoints untouched.')

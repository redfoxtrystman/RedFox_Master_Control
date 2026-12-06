import React from 'react';
import { Alert, Badge, Card, Group, Stack, Text, Title } from '@mantine/core';
import { useCobblemonDex } from './cobblemon-dex-state';
import { CobblemonDexIcon } from './cobblemon-dex-icon';
import { Route } from '../../routes/pokedex';
import { UIPokedexMain } from '../../ui/pokedex/main/ui-pokedex-main';
import { UIPokedexMainSection } from '../../ui/pokedex/main/section/ui-pokedex-main-section';
import { UIPokedexItemRaw } from '../../ui/pokedex/pokedex-item/ui-pokedex-item-raw';

export const CobblemonDexList: React.FC = () => {
    const { snapshot, error } = useCobblemonDex();
    const [selected, setSelected] = React.useState<string>();
    const showForms = Route.useSearch({ select: s => s.showForms ?? false });
    const showGenders = Route.useSearch({ select: s => s.showGenders ?? false });
    const filters = Route.useSearch();
    const typeNames=['normal','fighting','flying','poison','ground','rock','bug','ghost','steel','fire','water','grass','electric','psychic','ice','dragon','dark','fairy'];
    const status = filters.filterOwnedShiny === true ? 'shiny' : 'all';
    const groups = (snapshot?.groups ?? []).filter(g => !filters.filterGenerations?.length || (g.generation !== undefined && filters.filterGenerations.includes(g.generation)));
    const query = (filters.filterSpeciesName ?? '').trim().toLowerCase();
    return <Stack h='100%' style={{ flexGrow: 1, overflow: 'hidden' }}>
        <UIPokedexMain mah='100%'>
            {error && <Alert color='red'>{error}</Alert>}
            {!snapshot && !error && <Text p='md'>Select a Minecraft world in Saves to view its Pokédex.</Text>}
            {groups.map((group, index) => {
                const entries = group.species.filter(s => {
                    const details = snapshot?.species.find(v => v.id === s.id);
                    const pc = snapshot?.entries.filter(v => v.speciesId === s.id) ?? [];
                    const bank = snapshot?.nativeBank.filter(v=>v.speciesId===s.id)??[];
                    const owned=[...pc,...bank];
                    const seen=details?.knowledge === 'SEEN' || details?.knowledge === 'OWNED' || owned.length>0;
                    const caught=details?.knowledge === 'OWNED' || owned.length>0;
                    if(filters.filterTypes?.length && !filters.filterTypes.every(t=>[...(details?.types??[]),...(details?.forms.flatMap(f=>f.types??[])??[])].some(n=>n.toLowerCase()===typeNames[t])))return false;
                    if(filters.filterAlpha!==undefined && owned.some(v=>v.aspects?.includes('alpha'))!==filters.filterAlpha)return false;
                    if (filters.filterSeen !== undefined && seen !== filters.filterSeen) return false;
                    if (filters.filterCaught !== undefined && caught !== filters.filterCaught) return false;
                    if (filters.filterOwned !== undefined && (owned.length>0) !== filters.filterOwned) return false;
                    if (filters.filterOwnedShiny !== undefined && owned.some(v => v.shiny) !== filters.filterOwnedShiny) return false;
                    return !query || s.name.toLowerCase().includes(query) || s.id.includes(query) || String(s.nationalPokedexNumber ?? '').startsWith(query);
                });
                if (!entries.length) return null;
                return <React.Fragment key={group.key}>
                    <Card.Section withBorder inheritPadding>
                        <Group justify='space-between' py='sm'>
                            <Title order={5}>{group.origin === 'addon' ? 'Modded Pokémon — ' : ''}{group.generation ? 'Generation '+group.generation : 'Unassigned generation'}</Title>
                            <Badge variant='default'>{entries.length} species</Badge>
                        </Group>
                    </Card.Section>
                    <Card.Section withBorder inheritPadding>
                        <UIPokedexMainSection isFirstSection={index === 0} minSpecies={0} maxSpecies={0}>
                            {entries.flatMap(s => {
                                const details = snapshot?.species.find(v => v.id === s.id);
                                const forms = showForms ? details?.forms ?? [] : [];
                                const base = forms.length ? forms : [undefined];
                                return base.flatMap((form, formIndex) => {
                                    const genders = showGenders ? form?.genders ?? details?.forms[0]?.genders ?? [] : [];
                                    return (genders.length ? genders : [undefined]).map(gender => {
                                        const key = s.id+':'+formIndex+':'+(gender ?? '');
                                        const matching = snapshot?.entries.filter(v => v.speciesId === s.id && (!form || v.form === form.name) && (!gender || v.gender === gender)) ?? [];
                                        const owned = matching.length;
                                        const knowledge = form ? form.knowledge : details?.knowledge;
                                        const reveal = owned > 0 || knowledge === 'SEEN' || knowledge === 'OWNED';
                                        // Variant icons must match their exact native key. Never show a
                                        // different form/gender's render as a substitute.
                                        const ownedIcon = matching.find(v => v.iconKey && (status !== 'shiny' || v.shiny))?.iconKey;
                                        const displayKey=(form || gender ? key : s.id)+(status==='shiny'&&form?':shiny':'');
                                        const icon = (ownedIcon ? snapshot?.icons.get(ownedIcon) : undefined) ?? snapshot?.icons.get(displayKey);
                                        const file=(ownedIcon?snapshot?.iconFiles.get(ownedIcon):undefined)??snapshot?.iconFiles.get(displayKey);
                                        return <UIPokedexItemRaw key={key} id={'cobblemon-'+key}
                                            species={s.nationalPokedexNumber} label={s.name}
                                            form={[form?.name, gender].filter(Boolean).join(' ') || undefined}
                                            selected={selected === key} onClick={() => setSelected(key)}>
                                            <Stack gap={0} align='center'>
                                                <CobblemonDexIcon icon={icon} file={file} revealed={reveal} />
                                                <Text size='xs' maw='100%' truncate>{s.name}</Text>
                                                <Text size='xs' c='dimmed'>{knowledge === 'OWNED' ? 'Caught' : knowledge === 'SEEN' ? 'Seen' : 'Unregistered'} · PC: {owned}</Text>
                                            </Stack>
                                        </UIPokedexItemRaw>;
                                    });
                                });
                            })}
                        </UIPokedexMainSection>
                    </Card.Section>
                </React.Fragment>;
            })}
        </UIPokedexMain>
    </Stack>;
};

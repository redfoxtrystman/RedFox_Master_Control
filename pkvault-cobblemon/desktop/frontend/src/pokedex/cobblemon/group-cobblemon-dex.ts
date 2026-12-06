/** The Minecraft bridge must derive origin from canonical species identity and registry metadata,
 * not from namespace alone (add-ons may use the cobblemon namespace).
 */
export type CobblemonSpecies = {
  id: string;
  name: string;
  origin: 'official' | 'addon';
  nationalPokedexNumber?: number;
  generation?: number;
  labels?: readonly string[];
};

export type DexGroup = {
  key: string;
  origin: CobblemonSpecies['origin'];
  generation?: number;
  species: CobblemonSpecies[];
};

const validGeneration = (value: unknown): value is number =>
  typeof value === 'number' && Number.isSafeInteger(value) && value > 0;

export function getGeneration(species: CobblemonSpecies): number | undefined {
  if (validGeneration(species.generation)) return species.generation;
  const labels = new Set((species.labels ?? []).flatMap(label => {
    const match = /^gen(?:eration)?[\s_-]*(\d+)$/i.exec(label.trim());
    const value = match ? Number(match[1]) : undefined;
    return validGeneration(value) ? [value] : [];
  }));
  return labels.size === 1 ? [...labels][0] : undefined;
}

const dexNumber = (s: CobblemonSpecies): number =>
  typeof s.nationalPokedexNumber === 'number' && Number.isSafeInteger(s.nationalPokedexNumber) && s.nationalPokedexNumber > 0
    ? s.nationalPokedexNumber : Number.MAX_SAFE_INTEGER;

const compareText = (a: string, b: string) => a < b ? -1 : a > b ? 1 : 0;

export function groupCobblemonDex(entries: readonly CobblemonSpecies[]): DexGroup[] {
  const groups = new Map<string, DexGroup>();
  const ids = new Set<string>();
  for (const species of entries) {
    if (!species.id || ids.has(species.id)) throw new Error('Invalid or duplicate species ID: '+species.id);
    ids.add(species.id);
    const generation = getGeneration(species);
    const key = species.origin+':'+(generation ?? 'unknown');
    let group = groups.get(key);
    if (!group) {
      group = { key, origin: species.origin, generation, species: [] };
      groups.set(key, group);
    }
    group.species.push(species);
  }
  const unknown = Number.MAX_SAFE_INTEGER;
  const originRank = (origin: DexGroup['origin']) => origin === 'official' ? 0 : 1;
  return [...groups.values()].sort((a,b) => originRank(a.origin)-originRank(b.origin) ||
    (a.generation ?? unknown)-(b.generation ?? unknown)).map(group => ({
      ...group,
      species: group.species.sort((a,b) => dexNumber(a)-dexNumber(b) || compareText(a.id,b.id)),
    }));
}

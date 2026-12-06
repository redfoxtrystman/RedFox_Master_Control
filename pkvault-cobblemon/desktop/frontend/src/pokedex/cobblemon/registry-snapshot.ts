import { groupCobblemonDex, type CobblemonSpecies, type DexGroup } from './group-cobblemon-dex';

type OfficialSpecies = { id: string; nationalPokedexNumber: number; generation: number };
export type Knowledge = 'UNREGISTERED' | 'SEEN' | 'OWNED';
export type RegistryForm = { name: string; aspects: string[]; genders: string[]; types?: string[]; knowledge?: Knowledge };
export type RegistrySpecies = CobblemonSpecies & { implemented: boolean; types?: string[]; forms: RegistryForm[]; knowledge?: Knowledge };
const object = (value: unknown): Record<string, unknown> => {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new Error('Expected an object');
  return value as Record<string, unknown>;
};
const text = (v: unknown): string => {
  if (typeof v !== 'string' || !v.trim()) throw new Error('Expected nonempty text');
  return v;
};
const strings = (v: unknown): string[] => {
  if (!Array.isArray(v)) throw new Error('Expected list');
  return v.map(text);
};
const knowledge = (v: unknown): Knowledge | undefined => {
  if (v === undefined) return undefined;
  if (v === 'UNREGISTERED' || v === 'SEEN' || v === 'OWNED') return v;
  throw new Error('Invalid Pokédex knowledge');
};
const positive = (v: unknown): v is number => typeof v === 'number' && Number.isSafeInteger(v) && v > 0;
const id = (v: unknown): string => {
  const s = text(v);
  if (!/^[a-z0-9_.-]+:[a-z0-9_./-]+$/.test(s)) throw new Error('Invalid resource identifier: '+s);
  return s;
};
/** Official species must be provided by PKVault's authoritative canonical species mapping.
 * No assumption that a cobblemon namespace or a National Dex number proves origin.
 * Unknown/new entries are retained as addon entries, not collapsed by number.
 */
export function parseRegistrySnapshot(input: unknown, official: readonly OfficialSpecies[]): RegistrySpecies[] {
  const root = object(input);
  if (root.schema !== 1 || root.mode !== 'read-only' || !Array.isArray(root.speciesRegistry)) throw new Error('Unsupported registry snapshot');
  const canonical = new Map<string, OfficialSpecies>();
  for (const species of official) {
    // Older PKVault builds used the accented PKHeX enum spelling.
    const key = id(species.id === 'cobblemon:flabébé' && species.nationalPokedexNumber === 669 ? 'cobblemon:flabebe' : species.id);
    if (canonical.has(key) || !positive(species.nationalPokedexNumber) || !positive(species.generation)) throw new Error('Invalid canonical mapping: '+key);
    canonical.set(key, species);
  }
  const seen = new Set<string>();
  return root.speciesRegistry.map((entry: unknown): RegistrySpecies => {
    const raw = object(entry);
    const key = id(raw.id);
    if (seen.has(key)) throw new Error('Duplicate species: '+key);
    seen.add(key);
    const number = positive(raw.nationalPokedexNumber) ? raw.nationalPokedexNumber : undefined;
    const known = canonical.get(key);
    const match = known && known.nationalPokedexNumber === number ? known : undefined;
    if (typeof raw.implemented !== 'boolean' || !Array.isArray(raw.forms)) throw new Error('Invalid species registry metadata');
    return { id: key, name: text(raw.name), origin: match ? 'official' : 'addon', nationalPokedexNumber: number,
      generation: match?.generation, labels: strings(raw.labels), types:raw.types===undefined?undefined:strings(raw.types), implemented: raw.implemented, knowledge: knowledge(raw.knowledge),
      forms: raw.forms.map((entry: unknown) => { const f = object(entry); return { name: typeof f.name==='string'&&f.name.trim()?f.name:'Standard', types:f.types===undefined?undefined:strings(f.types), aspects: strings(f.aspects), genders: strings(f.genders), knowledge: knowledge(f.knowledge) }; }) };
  });
}
export function groupRegistrySnapshot(input: unknown, official: readonly OfficialSpecies[]): DexGroup[] {
  return groupCobblemonDex(parseRegistrySnapshot(input, official));
}

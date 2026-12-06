import { InputWrapper } from '@mantine/core';
import type React from 'react';
import { UISegmentedControl } from '../../../ui/form/select/ui-segmented-control';
import { UIPokedexIcons } from '../../../ui/pokedex/icons/ui-pokedex-icons';

export type DexMode = 'standard' | 'cobblemon';

/** Mount only when the actual Cobblemon dex provider is available.
 * grassBlockIconUrl must be the real Minecraft inventory render, supplied by the bridge.
 */
export const FilterDexToggle: React.FC<{
  value: DexMode;
  onChange: (value: DexMode) => void;
  grassBlockIconUrl?: string;
}> = ({ value, onChange, grassBlockIconUrl }) => (
  <InputWrapper label='Toggle'>
    <UISegmentedControl<DexMode>
      name='dex-mode'
      controlLabel='Toggle Pokédex'
      size='sm'
      style={{ flexGrow: 1 }}
      value={value}
      onChange={onChange}
      data={[
        { value: 'standard', label: <span title='Standard Pokédex' aria-label='Standard Pokédex'><UIPokedexIcons.Caught size='xs' fz='1rem' /></span> },
        { value: 'cobblemon', label: grassBlockIconUrl ? <img src={grassBlockIconUrl} alt='Cobblemon Pokédex' title='Cobblemon Pokédex' style={{ width: '1rem', height: '1rem', objectFit: 'contain', imageRendering: 'pixelated' }} /> : <span>Cobblemon</span> },
      ]}
    />
  </InputWrapper>
);

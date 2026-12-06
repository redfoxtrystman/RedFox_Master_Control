import type React from 'react';
import { UISpriteImg } from '../../ui/sprite-img/ui-sprite-img';
import speciesClasses from '../../ui/sprite-img/species-img/ui-species-img.module.css';
import { UISpeciesImgSkeleton } from '../../ui/sprite-img/species-img/ui-species-img-skeleton';

/** An actual square transparent icon exported by the client, never a mainline sprite. */
export type CobblemonIcon = { url: string; pixels: number };

export const CobblemonDexIcon: React.FC<{
  icon?: CobblemonIcon;
  revealed: boolean;
}> = ({ icon, revealed }) => {
  if (!icon || !icon.url || !Number.isSafeInteger(icon.pixels) || icon.pixels <= 0)
    return <UISpeciesImgSkeleton animate={false} />;

  return <UISpriteImg
    className={speciesClasses.uiSpeciesImg}
    sheetUrl={icon.url}
    spriteInfos={{ x: 0, y: 0, width: icon.pixels, height: icon.pixels }}
    sourceRealHeight={icon.pixels}
    style={{ filter: revealed ? undefined : 'brightness(0)' }}
  />;
};

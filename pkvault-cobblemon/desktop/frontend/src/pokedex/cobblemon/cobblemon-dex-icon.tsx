import React from 'react';
import { useQuery } from '@tanstack/react-query';
import { customInstance, type ResponseBack } from '../../data/mutator/custom-instance';
import { UISpriteImg } from '../../ui/sprite-img/ui-sprite-img';
import speciesClasses from '../../ui/sprite-img/species-img/ui-species-img.module.css';
import { UISpeciesImgSkeleton } from '../../ui/sprite-img/species-img/ui-species-img-skeleton';
import { useCobblemonDex } from './cobblemon-dex-state';

export type CobblemonIcon = { url: string; pixels: number };
export const CobblemonDexIcon: React.FC<{
  icon?: CobblemonIcon;
  file?: string;
  world?: string;
  revealed: boolean;
}> = ({ icon, file, world, revealed }) => {
  const {worldPath}=useCobblemonDex();
  const path=world??worldPath;
  const host=React.useRef<HTMLDivElement>(null);
  const [visible,setVisible]=React.useState(false);
  React.useEffect(()=>{
      if(!host.current||!file||icon)return;
      const observer=new IntersectionObserver(rows=>{
          if(rows.some(row=>row.isIntersecting)){setVisible(true);observer.disconnect();}
      },{rootMargin:'120px'});
      observer.observe(host.current);
      return ()=>observer.disconnect();
  },[file,icon]);
  const query=useQuery({
      queryKey:['cobblemon-native-icon',path,file],
      enabled:!!path&&!!file&&!icon&&visible,
      staleTime:Infinity,
      retry:false,
      queryFn:async()=>{
          const response=await customInstance<ResponseBack<string>>('/api/cobblemon/icon',{
              method:'POST',headers:{'Content-Type':'application/json'},
              body:JSON.stringify({worldPath:path,fileKey:file}),
          });
          return typeof response.data==='string'&&/^data:image\/png;base64,iVBORw0KGgo[A-Za-z0-9+/]*={0,2}$/.test(response.data)
              ?{url:response.data,pixels:96}:null;
      },
  });
  const image=icon??query.data;
  return <div ref={host} style={{display:'inline-flex',alignItems:'center',justifyContent:'center'}}>
      {image&&Number.isSafeInteger(image.pixels)&&image.pixels>0
          ?<UISpriteImg className={speciesClasses.uiSpeciesImg}
              sheetUrl={image.url} spriteInfos={{x:0,y:0,width:image.pixels,height:image.pixels}}
              sourceRealHeight={image.pixels} style={{filter:revealed?undefined:'brightness(0)'}}/>
          :<UISpeciesImgSkeleton animate={false}/>}
  </div>;
};

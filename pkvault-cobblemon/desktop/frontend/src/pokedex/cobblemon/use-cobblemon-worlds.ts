import React from 'react';
import { customInstance, type ResponseBack } from '../../data/mutator/custom-instance';
import { useSettingsGet } from '../../data/sdk/settings/settings.gen';
export function useCobblemonWorlds(){
    const settings=useSettingsGet();
    const [worlds,setWorlds]=React.useState<string[]>([]);
    const [error,setError]=React.useState<string>();
    React.useEffect(()=>{
        let active=true;
        const controller=new AbortController();
        const load=async()=>{
            try {
                const response=await customInstance<ResponseBack<string>>('/api/cobblemon/worlds',{method:'GET',signal:controller.signal});
                const paths:unknown=JSON.parse(response.data);
                if(active&&Array.isArray(paths)){setWorlds(paths.filter((p):p is string=>typeof p==='string'));setError(undefined);}
            }catch(e){if(active){setError(e instanceof Error&&'errorMessage' in e&&typeof e.errorMessage==='string'?e.errorMessage:'Could not discover Minecraft saves.');}}
        };
        void load();
        return ()=>{active=false;controller.abort();};
    },[settings.data]);
    return {worlds,error};
}

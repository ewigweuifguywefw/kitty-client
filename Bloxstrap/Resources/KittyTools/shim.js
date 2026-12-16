window.browser=window.chrome=window.browser||{};
(function(){
const store={
 get(keys){return new Promise(res=>{let out={};let list=Array.isArray(keys)?keys:(keys&&typeof keys==='object'?Object.keys(keys):[keys]);for(const k of list){try{let v=localStorage.getItem('kitty:'+k);if(v!==null)out[k]=JSON.parse(v);else if(keys&&typeof keys==='object'&&!Array.isArray(keys))out[k]=keys[k];}catch(e){}}res(out);});},
 set(obj){return new Promise(res=>{for(const k in obj){try{localStorage.setItem('kitty:'+k,JSON.stringify(obj[k]));}catch(e){}}res();});},
 remove(keys){return new Promise(res=>{(Array.isArray(keys)?keys:[keys]).forEach(k=>localStorage.removeItem('kitty:'+k));res();});}
};
browser.storage={local:store,onChanged:{addListener(){}}};
browser.cookies={get:async()=>null,set:async()=>null,remove:async()=>null};
browser.permissions={request:async()=>true,contains:async()=>true};
browser.tabs={query:async()=>[],reload:async()=>{},create:async o=>{window.open(o.url);}};
browser.runtime={getURL:p=>p,sendMessage:async()=>null,onMessage:{addListener(){}}};
})();

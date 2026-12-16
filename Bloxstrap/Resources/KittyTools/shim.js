window.browser=window.browser||{};const kittyWebview=window.chrome&&window.chrome.webview;
(function(){
let seq=0;const pending={};
function host(type,data){return new Promise(res=>{
 if(!kittyWebview){res(null);return;}
 const id=++seq;pending[id]=res;
 kittyWebview.postMessage(Object.assign({id,type},data||{}));
 setTimeout(()=>{if(pending[id]){delete pending[id];res(null);}},type==='fetch'?45000:8000);
});}
if(kittyWebview){
 kittyWebview.addEventListener('message',e=>{
  const m=e.data;if(m&&pending[m.id]){pending[m.id](m.result);delete pending[m.id];}
 });
}
const store={
 get(keys){return new Promise(async res=>{
  let list=Array.isArray(keys)?keys:(keys&&typeof keys==='object'?Object.keys(keys):[keys]);
  let out={};
  for(const k of list){
   if(k==='kittyAlts'){const alts=await host('alts.get');if(Array.isArray(alts))out[k]=alts;continue;}
   try{let v=localStorage.getItem('kitty:'+k);if(v!==null)out[k]=JSON.parse(v);else if(keys&&typeof keys==='object'&&!Array.isArray(keys))out[k]=keys[k];}catch(e){}
  }
  res(out);
 });},
 set(obj){return new Promise(async res=>{
  for(const k in obj){
   if(k==='kittyAlts'){await host('alts.set',{alts:obj[k]});continue;}
   if(k==='kittyTheme'){host('customize.set',{theme:obj[k]});}
   try{localStorage.setItem('kitty:'+k,JSON.stringify(obj[k]));}catch(e){}
  }
  res();
 });},
 remove(keys){return new Promise(res=>{(Array.isArray(keys)?keys:[keys]).forEach(k=>localStorage.removeItem('kitty:'+k));res();});}
};
browser.storage={local:store,onChanged:{addListener(){}}};
browser.cookies={
 get:async()=>host('cookies.get'),
 set:async o=>host('cookies.set',{value:o&&o.value}),
 remove:async()=>host('cookies.remove')
};
browser.permissions={request:async()=>true,contains:async()=>true};
browser.tabs={query:async()=>[],reload:async()=>{},create:async o=>{window.open(o.url);}};
browser.runtime={getURL:p=>p,sendMessage:async()=>null,onMessage:{addListener(){}}};
window.kittyCurrentServer=()=>host('server.current');
window.kittyLaunchAccount=id=>host('account.launch',{accountId:id});
window.kittyOpenExternal=url=>host('open.external',{url});
window.kittyHostFetch=(url,opts)=>host('fetch',{url,method:(opts&&opts.method)||'GET',body:(opts&&opts.body)||null,csrf:(opts&&opts.headers&&opts.headers['x-csrf-token'])||'',cookie:(opts&&opts.cookie)||''});
})();

const $ = (id) => document.getElementById(id);
const fmt = (n) => n == null ? "no rap" : Math.round(n).toLocaleString("en-US");
const usd = (rap) => rap == null ? "" : "$" + (rap / 1000 * 3.5).toLocaleString("en-US", {minimumFractionDigits: 2, maximumFractionDigits: 2});
const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({"&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"}[c]));

async function fetchPost(url, body) {
  const ctl = new AbortController();
  const timer = setTimeout(() => ctl.abort(), 10000);
  try {
    const res = await fetch(url, {method: "POST", headers: {"Content-Type": "text/plain;charset=UTF-8"}, body: JSON.stringify(body), signal: ctl.signal});
    if (!res.ok) throw new Error(res.status);
    return await res.json();
  } finally { clearTimeout(timer); }
}
async function fetchJson(url) {
  const ctl = new AbortController();
  const timer = setTimeout(() => ctl.abort(), 10000);
  try {
    const res = await fetch(url, {signal: ctl.signal});
    if (!res.ok) throw new Error(res.status);
    return await res.json();
  } finally {
    clearTimeout(timer);
  }
}

function resolveName(q) {
  const key = q.trim().toLowerCase();
  if (!key) return null;
  if (KITTY_ABBR[key]) return KITTY_ABBR[key];
  return q.trim();
}

function snapshotFor(name) {
  const row = KITTY_SNAPSHOT[String(name).toLowerCase()];
  if (!row) return null;
  return {id: row[0], name: row[1], rap: row[2], img: row[3], saved: true};
}

async function liveRap(id) {
  try {
    const data = await fetchJson("https://economy.roproxy.com/v1/assets/" + id + "/resale-data");
    return data.recentAveragePrice != null ? data.recentAveragePrice : null;
  } catch (e) {
    return null;
  }
}

async function lookupLimited(q) {
  const name = resolveName(q);
  if (!name) return null;
  const snap = snapshotFor(name);
  if (snap) {
    const rap = await liveRap(snap.id);
    if (rap != null) return {...snap, rap, saved: false};
    return snap;
  }
  const found = await searchLimiteds(name);
  return found.length ? found[0] : null;
}

async function searchLimiteds(q) {
  const name = resolveName(q);
  const snap = snapshotFor(name);
  const results = [];
  if (snap) results.push(snap);
  const key = name.toLowerCase();
  for (const row of Object.values(KITTY_SNAPSHOT)) {
    if (results.length >= 12) break;
    if (row[1].toLowerCase().includes(key) && !results.some((r) => r.id === row[0])) {
      results.push({id: row[0], name: row[1], rap: row[2], img: row[3], saved: true});
    }
  }
  try {
    const data = await fetchJson("https://catalog.roproxy.com/v1/search/items?keyword=" + encodeURIComponent(name) + "&limit=30&CreatorName=Roblox&includeNotForSale=true");
    const ids = (data.data || []).map((x) => x.id).filter((id) => !results.some((r) => r.id === id)).slice(0, 12);
    const checked = await Promise.all(ids.map(async (id) => {
      try {
        const d = await fetchJson("https://economy.roproxy.com/v2/assets/" + id + "/details");
        const creator = d.Creator || {};
        const isLimited = d.IsLimited || d.IsLimitedUnique || d.ProductType === "Collectible Item";
        if (!isLimited || !(creator.Id === 1 || creator.CreatorTargetId === 1 || creator.Name === "Roblox")) return null;
        const [rap, thumb] = await Promise.all([
          liveRap(id),
          fetchJson("https://thumbnails.roproxy.com/v1/assets?assetIds=" + id + "&size=420x420&format=Png&isCircular=false").catch(() => null)
        ]);
        const img = thumb && thumb.data && thumb.data[0] ? thumb.data[0].imageUrl : "";
        return {id, name: d.Name, rap, img, saved: false};
      } catch (e) {
        return null;
      }
    }));
    for (const item of checked) {
      if (item && results.length < 12) results.push(item);
    }
  } catch (e) {
    if (!results.length) throw e;
  }
  await Promise.all(results.map(async (r) => {
    if (r.saved) {
      const rap = await liveRap(r.id);
      if (rap != null) {
        r.rap = rap;
        r.saved = false;
      }
    }
  }));
  return results;
}

const trade = {give: [], get: []};

function renderTrade() {
  for (const side of ["give", "get"]) {
    const box = $(side + "Cards");
    box.innerHTML = trade[side].map((item, i) =>
      '<div class="card">' +
      (item.img ? '<img src="' + esc(item.img) + '" alt="">' : "") +
      '<div><div class="name">' + esc(item.name) + '</div>' +
      '<div class="rap">' + fmt(item.rap) + ' rap</div>' +
      '<div class="usd">' + usd(item.rap) + (item.saved ? " · saved price" : "") + "</div></div>" +
      '<button class="x" data-side="' + side + '" data-i="' + i + '">×</button></div>'
    ).join("");
    const total = trade[side].reduce((sum, item) => sum + (item.rap || 0), 0);
    $(side + "Total").textContent = fmt(total);
    $(side + "Usd").textContent = usd(total);
  }
  const give = trade.give.reduce((s, i) => s + (i.rap || 0), 0);
  const get = trade.get.reduce((s, i) => s + (i.rap || 0), 0);
  const verdict = $("verdict");
  if (!trade.give.length || !trade.get.length) {
    verdict.textContent = "add items to both sides";
  } else {
    const diff = get - give;
    const pct = give ? Math.abs(diff / give * 100).toFixed(1) : "0.0";
    if (Math.abs(diff) / Math.max(give, 1) < 0.02) verdict.textContent = "fair trade · " + fmt(Math.abs(diff)) + " rap apart";
    else if (diff > 0) verdict.textContent = "you win by " + fmt(diff) + " rap (" + pct + "%) · " + usd(diff);
    else verdict.textContent = "you overpay by " + fmt(-diff) + " rap (" + pct + "%) · " + usd(-diff);
  }
  document.querySelectorAll(".card .x").forEach((btn) => {
    btn.addEventListener("click", () => {
      trade[btn.dataset.side].splice(Number(btn.dataset.i), 1);
      renderTrade();
    });
  });
}

async function addToTrade(side, query) {
  const input = $(side + "Input");
  const q = query || input.value;
  if (!q.trim()) return;
  input.value = "";
  input.placeholder = "looking it up...";
  try {
    const item = await lookupLimited(q);
    if (item) trade[side].push(item);
    else input.placeholder = "could not find that limited";
  } catch (e) {
    input.placeholder = "could not reach roblox, try again";
  }
  if (input.placeholder === "looking it up...") input.placeholder = "sshf, pstf, item name...";
  renderTrade();
}

$("giveAdd").addEventListener("click", () => addToTrade("give"));
$("getAdd").addEventListener("click", () => addToTrade("get"));
for (const side of ["give", "get"]) {
  $(side + "Input").addEventListener("keydown", (e) => {
    if (e.key === "Enter") addToTrade(side);
  });
}

async function runLimitedSearch() {
  const q = $("limitedInput").value;
  if (!q.trim()) return;
  $("limitedNote").textContent = "looking...";
  $("limitedCards").innerHTML = "";
  try {
    const results = await searchLimiteds(q);
    $("limitedNote").textContent = results.length ? "" : "no roblox-made limiteds found";
    $("limitedCards").innerHTML = results.map((item, i) =>
      '<div class="card">' +
      (item.img ? '<img src="' + esc(item.img) + '" alt="">' : "") +
      '<div class="name">' + esc(item.name) + '</div>' +
      '<div class="rap">' + fmt(item.rap) + ' rap</div>' +
      '<div class="usd">' + usd(item.rap) + (item.saved ? " · saved price" : "") + "</div>" +
      '<div class="acts"><button data-add="give" data-i="' + i + '">+ give</button>' +
      '<button data-add="get" data-i="' + i + '">+ get</button></div></div>'
    ).join("");
    document.querySelectorAll("[data-add]").forEach((btn) => {
      btn.addEventListener("click", () => {
        trade[btn.dataset.add].push(results[Number(btn.dataset.i)]);
        renderTrade();
        switchTab("trade");
      });
    });
  } catch (e) {
    $("limitedNote").textContent = "could not reach roblox, try again";
  }
}

$("limitedSearch").addEventListener("click", runLimitedSearch);
$("limitedInput").addEventListener("keydown", (e) => {
  if (e.key === "Enter") runLimitedSearch();
});

function ageText(created) {
  const days = Math.floor((Date.now() - new Date(created).getTime()) / 86400000);
  if (days < 30) return days + " days";
  if (days < 365) return Math.floor(days / 30) + " months";
  return (days / 365).toFixed(1).replace(/\.0$/, "") + " years";
}
function row(k, v) { return '<div class="aRow"><span>' + esc(k) + '</span><b>' + esc(v) + "</b></div>"; }
function rowHtml(k, html) { return '<div class="aRow"><span>' + esc(k) + '</span><b>' + html + "</b></div>"; }
function section(title, inner) { return '<h2><span class="hash">##</span> ' + esc(title) + '</h2><div class="aBox">' + inner + "</div>"; }
async function thumbUrl(kind, ids) {
  try {
    const d = await fetchJson("https://thumbnails.roproxy.com/v1/" + kind + "?userIds=" + ids.join(",") + "&size=150x150&format=Png&isCircular=false");
    return (d.data || []).map((x) => x.imageUrl);
  } catch (e) { return []; }
}
async function assetThumbs(ids) {
  if (!ids.length) return {};
  try {
    const d = await fetchJson("https://thumbnails.roproxy.com/v1/assets?assetIds=" + ids.join(",") + "&size=110x110&format=Png&isCircular=false");
    const out = {};
    for (const x of d.data || []) out[x.targetId] = x.imageUrl;
    return out;
  } catch (e) { return {}; }
}
let accountSummary = "";
function profileRow(id){const url="https://www.roblox.com/users/"+id+"/profile";return '<div class="aRow aProfile"><span>profile</span><b><a href="'+url+'" target="_blank" rel="noreferrer">'+url+'</a><button type="button" id="aProfileCopy">copy</button></b></div>';}
async function lookupAccount() {
  const q = $("accountInput").value.trim();
  if (!q) return;
  $("accountNote").textContent = "looking...";
  $("accountResults").innerHTML = "";
  try {
    let userId = /^\d+$/.test(q) ? q : null;
    if (!userId) {
      const found = await fetchPost("https://users.roproxy.com/v1/usernames/users", {usernames: [q], excludeBannedUsers: false});
      if (!found.data || !found.data.length) { $("accountNote").textContent = "no account with that username"; return; }
      userId = found.data[0].id;
    }
    const user = await fetchJson("https://users.roproxy.com/v1/users/" + userId);
    const [headshot, avatar] = await Promise.all([thumbUrl("users/avatar-headshot", [userId]), thumbUrl("users/avatar", [userId])]);
    let html = '<div class="aHead">' + (avatar[0] || headshot[0] ? '<img src="' + esc(avatar[0] || headshot[0]) + '" alt="">' : "") +
      '<div><div class="aName">' + esc(user.displayName || user.name) + '</div><div class="aUser">@' + esc(user.name) + "</div>" +
      (user.hasVerifiedBadge ? '<div class="aUser">verified</div>' : "") + "</div></div>";
    html += section("value", rowHtml("rap", '<span id="aRap">loading</span>') + rowHtml("usd", '<span id="aUsd">loading</span>'));
    html += section("account", row("user id", user.id) + profileRow(user.id) + row("created", new Date(user.created).toLocaleDateString("en-US")) + row("age", ageText(user.created) + " old") + (user.isBanned ? row("status", "banned") : "") + (user.description ? '<div class="aBio">' + esc(user.description) + "</div>" : ""));
    accountSummary = user.displayName + " (@" + user.name + ") id " + user.id + ", https://www.roblox.com/users/" + user.id + "/profile" + ", created " + new Date(user.created).toLocaleDateString("en-US") + ", " + ageText(user.created) + " old";
    $("accountResults").innerHTML = html + '<div id="aRest"></div><button id="aCopy" class="wide">copy summary</button>';
    $("aCopy").addEventListener("click", async () => {
      try { await navigator.clipboard.writeText(accountSummary); $("accountNote").textContent = "copied"; }
      catch (e) { $("accountNote").textContent = accountSummary; }
    });
    const profileUrl = "https://www.roblox.com/users/" + user.id + "/profile";
    const profileLink = document.querySelector(".aProfile a");
    if (profileLink && window.kittyOpenExternal) profileLink.addEventListener("click", (e) => { e.preventDefault(); window.kittyOpenExternal(profileUrl); });
    $("aProfileCopy").addEventListener("click", async () => {
      try { await navigator.clipboard.writeText(profileUrl); $("accountNote").textContent = "copied"; }
      catch (e) { $("accountNote").textContent = profileUrl; }
    });
    $("accountNote").textContent = "";
    const rest = [];
    const counts = await Promise.allSettled([
      fetchJson("https://friends.roproxy.com/v1/users/" + userId + "/friends/count"),
      fetchJson("https://friends.roproxy.com/v1/users/" + userId + "/followers/count"),
      fetchJson("https://friends.roproxy.com/v1/users/" + userId + "/followings/count")
    ]);
    const cval = (i) => counts[i].status === "fulfilled" ? fmt(counts[i].value.count) : "hidden";
    rest.push(section("social", row("friends", cval(0)) + row("followers", cval(1)) + row("following", cval(2))));
    accountSummary += ", friends " + cval(0) + ", followers " + cval(1);
    try {
      const p = await fetchPost("https://presence.roproxy.com/v1/presence/users", {userIds: [Number(userId)]});
      const pr = (p.userPresences || [])[0];
      if (pr) {
        const states = ["offline", "online", "in game", "in studio", "invisible"];
        rest.push(section("presence", row("status", states[pr.userPresenceType] || "unknown") + (pr.lastLocation ? row("last location", pr.lastLocation) : "") + (pr.lastOnline ? row("last online", new Date(pr.lastOnline).toLocaleString("en-US")) : "")));
      }
    } catch (e) {}
    try {
      const inv = {rap: 0, items: []};
      let cursor = "";
      for (let page = 0; page < 10; page++) {
        let d;
        try {
          d = await fetchJson("https://inventory.roproxy.com/v1/users/" + userId + "/assets/collectibles?limit=100&sortOrder=Desc" + (cursor ? "&cursor=" + encodeURIComponent(cursor) : ""));
        } catch (e) {
          if (!window.kittyHostFetch) throw e;
          const hd = await window.kittyHostFetch("https://inventory.roblox.com/v1/users/" + userId + "/assets/collectibles?limit=100&sortOrder=Desc" + (cursor ? "&cursor=" + encodeURIComponent(cursor) : ""), {method: "GET"});
          if (!hd || hd.status < 200 || hd.status >= 300) throw e;
          d = JSON.parse(hd.text || "{}");
        }
        for (const it of d.data || []) { inv.items.push(it); inv.rap += it.recentAveragePrice || 0; }
        if (!d.nextPageCursor) break;
        cursor = d.nextPageCursor;
      }
      const top = [...inv.items].sort((a, b) => (b.recentAveragePrice || 0) - (a.recentAveragePrice || 0)).slice(0, 6);
      const thumbs = await assetThumbs(top.map((t) => t.assetId));
      rest.push(section("inventory", row("rap", fmt(inv.rap)) + row("usd", usd(inv.rap)) + row("limiteds", fmt(inv.items.length)) +
        (top.length ? '<div class="cards grid">' + top.map((t) => '<div class="card">' + (thumbs[t.assetId] ? '<img src="' + esc(thumbs[t.assetId]) + '" alt="">' : "") + '<div class="name">' + esc(t.name) + '</div><div class="rap">' + fmt(t.recentAveragePrice) + ' rap</div><div class="usd">' + usd(t.recentAveragePrice) + "</div></div>").join("") + "</div>" : "")));
      const rapEl = $("aRap"); if (rapEl) rapEl.textContent = fmt(inv.rap);
      const usdEl = $("aUsd"); if (usdEl) usdEl.textContent = usd(inv.rap);
      accountSummary += ", rap " + fmt(inv.rap) + " (" + usd(inv.rap) + "), " + inv.items.length + " limiteds";
    } catch (e) {
      const rapEl = $("aRap"); if (rapEl) rapEl.textContent = "private";
      const usdEl = $("aUsd"); if (usdEl) usdEl.textContent = "private";
      rest.push(section("inventory", row("inventory", "private")));
    }
    try {
      const wearing = await fetchJson("https://avatar.roproxy.com/v1/users/" + userId + "/currently-wearing");
      const ids = wearing.assetIds || [];
      const thumbs = await assetThumbs(ids.slice(0, 12));
      rest.push(section("currently wearing", ids.length ? '<div class="aWear">' + ids.slice(0, 12).map((id) => thumbs[id] ? '<img src="' + esc(thumbs[id]) + '" title="' + id + '" alt="">' : "").join("") + "</div>" + row("items", ids.length) : row("items", "none shown")));
    } catch (e) {}
    try {
      const g = await fetchJson("https://groups.roproxy.com/v2/users/" + userId + "/groups/roles");
      const groups = g.data || [];
      rest.push(section("groups (" + groups.length + ")", groups.length ? groups.slice(0, 15).map((x) => row(x.group.name, x.role.name + " · rank " + x.role.rank)).join("") : row("groups", "none")));
    } catch (e) {}
    try {
      let badges = [];
      let cursor = "";
      for (let page = 0; page < 5; page++) {
        const d = await fetchJson("https://badges.roproxy.com/v1/users/" + userId + "/badges?limit=100&sortOrder=Desc" + (cursor ? "&cursor=" + encodeURIComponent(cursor) : ""));
        badges = badges.concat(d.data || []);
        if (!d.nextPageCursor) break;
        cursor = d.nextPageCursor;
      }
      rest.push(section("badges (" + badges.length + (badges.length >= 500 ? "+" : "") + ")", badges.length ? badges.slice(0, 15).map((b) => row(b.name, b.statistics && b.statistics.awardedCount != null ? fmt(b.statistics.awardedCount) + " awarded" : "")).join("") : row("badges", "none")));
      accountSummary += ", " + badges.length + " badges";
    } catch (e) {}
    try {
      const games = await fetchJson("https://games.roproxy.com/v2/users/" + userId + "/games?accessFilter=2&limit=50&sortOrder=Asc");
      const list = games.data || [];
      rest.push(section("creations (" + list.length + (list.length >= 50 ? "+" : "") + ")", list.length ? list.slice(0, 10).map((x) => row(x.name, fmt(x.placeVisits || 0) + " visits")).join("") : row("games", "none public")));
    } catch (e) {}
    $("aRest").innerHTML = rest.join("");
  } catch (e) {
    $("accountNote").textContent = String(e && e.message) === "404" ? "no account with that name or id" : "could not reach roblox, try again";
  }
}
$("accountSearch").addEventListener("click", lookupAccount);
$("accountInput").addEventListener("keydown", (e) => { if (e.key === "Enter") lookupAccount(); });

async function scanInventory(userId){
  const inv={rap:0,items:[],capped:false};let cursor="";
  for(let page=0;page<10;page++){
    let d;
    try{d=await fetchJson("https://inventory.roproxy.com/v1/users/"+userId+"/assets/collectibles?limit=100&sortOrder=Desc"+(cursor?"&cursor="+encodeURIComponent(cursor):""));}
    catch(e){
      if(!window.kittyHostFetch){e.private=String(e&&e.message)==="403";throw e;}
      const hd=await window.kittyHostFetch("https://inventory.roblox.com/v1/users/"+userId+"/assets/collectibles?limit=100&sortOrder=Desc"+(cursor?"&cursor="+encodeURIComponent(cursor):""),{method:"GET"});
      if(!hd||hd.status<200||hd.status>=300){e.private=!!hd&&hd.status===403;throw e;}
      d=JSON.parse(hd.text||"{}");
    }
    for(const it of d.data||[]){inv.items.push(it);inv.rap+=it.recentAveragePrice||0;}
    if(!d.nextPageCursor)break;cursor=d.nextPageCursor;if(page===9)inv.capped=true;
  }
  inv.items.sort((a,b)=>(b.recentAveragePrice||0)-(a.recentAveragePrice||0));
  return inv;
}
async function scanServerInfo(placeId,jobId){
  let cursor="",lastErr="";
  for(let page=0;page<20;page++){
    const path="/v1/games/"+placeId+"/servers/Public?limit=100&sortOrder=Desc"+(cursor?"&cursor="+encodeURIComponent(cursor):"");
    let d=null;
    if(window.kittyHostFetch){try{const hd=await window.kittyHostFetch("https://games.roblox.com"+path,{method:"GET"});if(hd&&hd.status>=200&&hd.status<300)d=JSON.parse(hd.text||"{}");else lastErr="roblox "+(hd?hd.status:"no answer");}catch(e){lastErr=String(e&&e.message||e);}}
    if(!d){try{d=await fetchJson("https://games.roproxy.com"+path);}catch(e){throw new Error(lastErr||String(e&&e.message||e));}}
    const found=(d.data||[]).find(s=>!jobId||s.id.toLowerCase()===jobId.toLowerCase());
    if(found)return found;
    if(!d.nextPageCursor)break;cursor=d.nextPageCursor;
  }
  return null;
}
function scanParse(text){
  const place=(text.match(/games\/(\d+)/)||text.match(/placeId[=\/](\d+)/)||[])[1]||"";
  const job=(text.match(/gameInstanceId=([0-9a-f-]{36})/i)||text.match(/\b([0-9a-f]{8}-[0-9a-f-]{27})\b/i)||[])[1]||"";
  const clean=text.replace(/https?:\/\/\S+/gi," ");const names=[...new Set(clean.split(/[\s,;]+/).map(x=>x.trim().replace(/^@/,"")).filter(x=>/^[A-Za-z0-9_]{3,20}$/.test(x)&&!/^\d+$/.test(x)||/^\d{5,}$/.test(x)))].slice(0,100);
  return {place,job,names};
}
async function runScan(){
  const note=$("scanNote"),out=$("scanResults");if(!note)return;
  const parsed=scanParse($("scanInput").value);
  out.innerHTML="";
  if(parsed.place){
    note.textContent="checking server...";
    try{const s=await scanServerInfo(parsed.place,parsed.job);note.textContent=s?("server found · "+s.playing+"/"+s.maxPlayers+" players · roblox hides names, paste usernames to scan"):"server not found in public list";}
    catch(e){note.textContent="could not check server · "+(e&&e.message||e);}
    if(!parsed.names.length)return;
  }
  if(!parsed.names.length){note.textContent="paste usernames or user ids first";return;}
  note.textContent="resolving "+parsed.names.length+" players...";
  const ids=parsed.names.filter(x=>/^\d+$/.test(x)).map(Number);
  const names=parsed.names.filter(x=>!/^\d+$/.test(x));
  let users=ids.map(id=>({id,name:String(id),displayName:String(id)}));
  for(let i=0;i<names.length;i+=100){
    try{const d=await fetchPost("https://users.roproxy.com/v1/usernames/users",{usernames:names.slice(i,i+100),excludeBannedUsers:false});users=users.concat(d.data||[]);}catch(e){}
  }
  users=[...new Map(users.map(u=>[u.id,u])).values()];
  let presence={};
  try{const p=await fetchPost("https://presence.roproxy.com/v1/presence/users",{userIds:users.map(u=>u.id)});for(const x of p.userPresences||[])presence[x.userId]=x;}catch(e){}
  const results=[];let done=0;
  async function worker(queue){
    while(queue.length){
      const u=queue.shift();
      try{const inv=await scanInventory(u.id);results.push({...u,...inv,presence:presence[u.id]});}
      catch(e){results.push({...u,rap:null,private:!!e.private,items:[],presence:presence[u.id]});}
      done++;note.textContent="scanning "+done+"/"+users.length+"...";
    }
  }
  const queue=[...users];
  await Promise.all([worker(queue),worker(queue),worker(queue)]);
  results.sort((a,b)=>(b.rap||-1)-(a.rap||-1));
  const shown=$("scanOnly").checked?results.filter(r=>r.items.length):results;
  const heads=await thumbUrl("users/avatar-headshot",shown.map(r=>r.id));
  const topThumbs=await assetThumbs(shown.map(r=>r.items[0]&&r.items[0].assetId).filter(Boolean));
  out.innerHTML=shown.length?shown.map((r,i)=>{
    const top=r.items[0];const state=r.presence?(["offline","online","in game","in studio","invisible"][r.presence.userPresenceType]||""):"";
    return '<div class="scanCard">'+(heads[i]?'<img class="scanHead" src="'+esc(heads[i])+'" alt="">':"")+'<div class="scanMain"><div class="name">'+esc(r.displayName||r.name)+' <span class="aUser">@'+esc(r.name)+'</span></div><div class="rap">'+(r.rap==null?(r.private?"inventory private":"could not scan, try again"):fmt(r.rap)+" rap · "+usd(r.rap))+'</div><div class="usd">'+r.items.length+(r.capped?"+":"")+' limiteds'+(state?" · "+state:"")+(top?" · top: "+esc(top.name)+" "+fmt(top.recentAveragePrice)+" rap":"")+'</div></div>'+(top&&topThumbs[top.assetId]?'<img class="scanTop" src="'+esc(topThumbs[top.assetId])+'" alt="">':"")+'</div>';
  }).join(""):'<div class="note">no limiteds found</div>';
  note.textContent="scanned "+users.length+" players · richest first";
}
if($("scanRun")){
  $("scanRun").addEventListener("click",runScan);
  $("scanCurrent").addEventListener("click",async()=>{
    const note=$("scanNote");
    if(!window.kittyCurrentServer){note.textContent="current server scan is in kitty client, paste usernames here";return;}
    note.textContent="checking current server...";
    const s=await window.kittyCurrentServer();
    if(!s||!s.placeId){note.textContent="no current server found, join a game first";return;}
    $("scanInput").value="https://www.roblox.com/games/"+s.placeId+"?gameInstanceId="+s.jobId+"\n"+$("scanInput").value.replace(/https:\/\/www\.roblox\.com\/games\/\d+\?gameInstanceId=[0-9a-f-]+\n?/i,"");
    runScan();
  });
}

function switchTab(name) {
  document.querySelectorAll("nav button").forEach((b) => b.classList.toggle("on", b.dataset.tab === name));
  document.querySelectorAll(".tab").forEach((t) => t.classList.toggle("on", t.id === "tab-" + name));
}

document.querySelectorAll("nav button").forEach((b) => {
  b.addEventListener("click", () => switchTab(b.dataset.tab));
});
const kittyMode = new URLSearchParams(location.search).get("mode");
const kittyOrder = kittyMode === "menu"
  ? ["sandbox", "alts", "vault", "customize", "trade", "limiteds", "account", "scan"]
  : ["trade", "limiteds", "account", "scan", "sandbox", "alts", "vault", "customize"];
const kittyNav = document.querySelector("nav");
kittyOrder.forEach((name) => {
  const b = kittyNav.querySelector("[data-tab=" + name + "]");
  if (b) kittyNav.appendChild(b);
});
if (window.kittyLaunchAccount) {
  kittyNav.querySelector("[data-tab=vault]")?.remove();
  document.getElementById("tab-vault")?.remove();
}
switchTab(kittyOrder[0]);

renderTrade();

let theme = {...KITTY_DEFAULTS};
function paintThemeVars() {
  const root = document.documentElement.style;
  root.setProperty("--kitty-bg", theme.bg);
  root.setProperty("--kitty-surface", theme.surface);
  root.setProperty("--kitty-accent", theme.accent);
  root.setProperty("--kitty-text", theme.text);
  let el = document.getElementById("kitty-customize-style");
  if (!el) { el = document.createElement("style"); el.id = "kitty-customize-style"; document.head.appendChild(el); }
  if (!theme.enabled) { el.textContent = theme.customCss || ""; return; }
  const font = theme.font === "mono" ? '"JetBrains Mono",ui-monospace,Consolas,monospace' : theme.font === "rounded" ? '"Baloo 2","Quicksand",ui-rounded,system-ui,sans-serif' : "system-ui,sans-serif";
  const r = Math.max(0, Math.min(32, Number(theme.radius) || 0));
  const dim = Math.max(0, Math.min(95, Number(theme.dim) || 0)) / 100;
  let css = "body{font-family:" + font + "!important}";
  if (theme.bgImage && /^https:\/\//.test(theme.bgImage)) css += 'body{background-image:linear-gradient(rgba(0,0,0,' + dim + '),rgba(0,0,0,' + dim + ')),url("' + theme.bgImage.replace(/"/g,"") + '")!important;background-size:cover!important;background-attachment:fixed!important}';
  css += ".side,.aBox,.card,.aHead,.altCard,.outfitRow,.vaultCard,.ctl,.tog,#verdict,.sbPreview{border-radius:" + r + "px!important}input,textarea,select{border-radius:" + Math.min(r,16) + "px!important}";
  if (theme.compact) css += "body{font-size:12px!important}.side,.aBox{padding:8px!important}section.tab{padding-bottom:8px!important}";
  if (theme.kittyLogo === false) css += "header .prompt{display:none!important}";
  if (theme.hideChat) css += "[data-tab=account]{display:none!important}";
  if (theme.streamer) css += ".aHead h3,.aHead p,.altCard b,.altCard span{filter:blur(6px)!important}.aHead:hover h3,.aHead:hover p,.altCard:hover b,.altCard:hover span{filter:none!important}";
  el.textContent = css + "\n" + (theme.customCss || "");
}
function paintCustomize() {
  paintThemeVars();
  $("cBg").value = theme.bg; $("cSurface").value = theme.surface; $("cAccent").value = theme.accent; $("cText").value = theme.text;
  document.querySelectorAll("#fontSeg button").forEach((b) => b.classList.toggle("on", b.dataset.font === theme.font));
  $("cRadius").value = theme.radius; $("cBgImage").value = theme.bgImage || ""; $("cDim").value = theme.dim;
  $("tEnabled").checked = theme.enabled; $("tCompact").checked = theme.compact;
  $("tKittyLogo").checked = theme.kittyLogo !== false;
  $("tStreamer").checked = !!theme.streamer;
  $("tPinkTopbar").checked = theme.pinkTopbar !== false; $("tKittyCursor").checked = !!theme.kittyCursor;
  $("tPinkSky").checked = !!theme.pinkSky; $("tOldSounds").checked = !!theme.oldSounds;
  $("tAppFont").checked = !!theme.appFont;
  $("cCss").value = theme.customCss || "";
}
async function saveTheme(note) {
  paintThemeVars();
  await kittySave(theme);
  $("cNote").textContent = note || "saved";
}
kittyLoad().then((t) => { theme = t; paintCustomize(); });
document.addEventListener("click", (e) => {
  const f = e.target.closest("[data-font]");
  if (f) { theme.font = f.dataset.font; paintCustomize(); saveTheme(); }
});
[["cBg","bg"],["cSurface","surface"],["cAccent","accent"],["cText","text"]].forEach(([id,key]) => {
  document.addEventListener("input", (e) => { if (e.target.id === id) { theme[key] = e.target.value; saveTheme(); } });
});
[["cRadius","radius"],["cDim","dim"]].forEach(([id,key]) => {
  document.addEventListener("input", (e) => { if (e.target.id === id) { theme[key] = Number(e.target.value); saveTheme(); } });
});
[["tEnabled","enabled"],["tCompact","compact"],["tKittyLogo","kittyLogo"],["tStreamer","streamer"],["tPinkTopbar","pinkTopbar"],["tKittyCursor","kittyCursor"],["tPinkSky","pinkSky"],["tOldSounds","oldSounds"],["tAppFont","appFont"]].forEach(([id,key]) => {
  document.addEventListener("change", (e) => { if (e.target.id === id) { theme[key] = e.target.checked; saveTheme(); } });
});
document.addEventListener("input", (e) => {
  if (e.target.id === "cBgImage") { theme.bgImage = e.target.value.trim(); saveTheme(); }
  if (e.target.id === "cCss") { theme.customCss = e.target.value; saveTheme(); }
});
document.addEventListener("click", (e) => {
  if (e.target.id === "cReset") { theme = {...KITTY_DEFAULTS}; paintCustomize(); saveTheme("back to ascii kitty"); }
});

(() => {
  if (window.parent === window) return;
  let space = false;
  addEventListener("keydown", (e) => {
    if (e.code === "Space") space = true;
    if (e.key === "Escape") parent.postMessage("kitty-close", "*");
    if (e.key === "Tab" && space) {
      e.preventDefault();
      parent.postMessage("kitty-toggle", "*");
    }
  }, true);
  addEventListener("keyup", (e) => {
    if (e.code === "Space") space = false;
  }, true);
  addEventListener("blur", () => { space = false; });
})();
if (location.hash.length > 1) switchTab(location.hash.slice(1));

// custom kitty color picker
document.querySelectorAll("input[type=color]").forEach((input) => {
  const sw = document.createElement("button");
  sw.type = "button"; sw.className = "kittySwatch"; sw.style.background = input.value || "#ff8fab";
  input.after(sw);
  input.addEventListener("input", () => sw.style.background = input.value);
  sw.addEventListener("click", (e) => {
    e.preventDefault();
    document.querySelector(".kittyPicker")?.remove();
    const pop = document.createElement("div"); pop.className = "kittyPicker";
    pop.innerHTML = '<div class="sv"></div><div class="hue"></div><input spellcheck="false">';
    document.body.appendChild(pop);
    const r = sw.getBoundingClientRect();
    pop.style.left = Math.min(innerWidth - 232, Math.max(8, r.left)) + "px";
    pop.style.top = Math.min(innerHeight - 230, r.bottom + 8) + "px";
    const sv = pop.querySelector(".sv"), hue = pop.querySelector(".hue"), hex = pop.querySelector("input");
    let h = 340, sat = 0.45, val = 1;
    const hexToHsv = (hx) => { const n = parseInt(hx.slice(1), 16), rr = n >> 16 & 255, gg = n >> 8 & 255, bb = n & 255, mx = Math.max(rr,gg,bb), mn = Math.min(rr,gg,bb), d = mx - mn; val = mx/255; sat = mx ? d/mx : 0; h = d ? (mx===rr ? ((gg-bb)/d)%6 : mx===gg ? (bb-rr)/d+2 : (rr-gg)/d+4)*60 : 0; if (h<0) h+=360; };
    const apply = () => { const c = val*sat, x = c*(1-Math.abs(h/60%2-1)), m = val-c; let rgb=[0,0,0]; if(h<60)rgb=[c,x,0];else if(h<120)rgb=[x,c,0];else if(h<180)rgb=[0,c,x];else if(h<240)rgb=[0,x,c];else if(h<300)rgb=[x,0,c];else rgb=[c,0,x]; const hx="#"+rgb.map(v=>Math.round((v+m)*255).toString(16).padStart(2,"0")).join(""); input.value=hx; hex.value=hx; sw.style.background=hx; sv.style.background=`linear-gradient(transparent,#000),linear-gradient(90deg,#fff,hsl(${h},100%,50%))`; input.dispatchEvent(new Event("input",{bubbles:true})); input.dispatchEvent(new Event("change",{bubbles:true})); };
    hexToHsv(input.value || "#ff8fab"); apply();
    const pickSv = (ev) => { const b=sv.getBoundingClientRect(); sat=Math.min(1,Math.max(0,(ev.clientX-b.left)/b.width)); val=1-Math.min(1,Math.max(0,(ev.clientY-b.top)/b.height)); apply(); };
    sv.addEventListener("pointerdown", (ev) => { pickSv(ev); const mv=(e2)=>pickSv(e2); const up=()=>{removeEventListener("pointermove",mv);removeEventListener("pointerup",up)}; addEventListener("pointermove",mv); addEventListener("pointerup",up); });
    hue.addEventListener("pointerdown", (ev) => { const b=hue.getBoundingClientRect(); h=Math.min(359,Math.max(0,(ev.clientX-b.left)/b.width*360)); apply(); });
    hex.addEventListener("change", () => { if (/^#[0-9a-f]{6}$/i.test(hex.value)) { hexToHsv(hex.value); apply(); } });
    setTimeout(() => document.addEventListener("pointerdown", function close(ev){ if(!pop.contains(ev.target)&&ev.target!==sw){pop.remove();document.removeEventListener("pointerdown",close);} }), 0);
  });
});

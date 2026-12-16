(() => {
  const api = typeof browser !== "undefined" && browser.storage ? browser : (typeof chrome !== "undefined" ? chrome : null);
  const store = api && api.storage ? api.storage.local : null;
  const get = (key) => new Promise((resolve) => {
    if (!store) return resolve(null);
    try {
      const out = store.get(key);
      if (out && out.then) out.then((d) => resolve(d ? d[key] : null), () => resolve(null));
      else store.get(key, (d) => resolve(d ? d[key] : null));
    } catch (e) { resolve(null); }
  });
  const set = (obj) => new Promise((resolve) => {
    if (!store) return resolve();
    try {
      const out = store.set(obj);
      if (out && out.then) out.then(resolve, resolve);
      else store.set(obj, resolve);
    } catch (e) { resolve(); }
  });

  let csrfToken = "";
  let bridgeSeq = 0;
  const bridgeWait = {};
  addEventListener("message", (e) => {
    const d = e.data && e.data.kittyBridgeReply;
    if (!d || !bridgeWait[d.id]) return;
    bridgeWait[d.id](d);
    delete bridgeWait[d.id];
  });
  function bridgeFetch(url, opts) {
    return new Promise((resolve, reject) => {
      const id = "k" + (++bridgeSeq) + Date.now();
      const timer = setTimeout(() => { delete bridgeWait[id]; reject(new Error("bridge timeout")); }, 20000);
      bridgeWait[id] = (d) => {
        clearTimeout(timer);
        if (d.csrf) csrfToken = d.csrf;
        resolve({
          ok: d.status >= 200 && d.status < 300,
          status: d.status,
          headers: {get: (h) => String(h).toLowerCase() === "x-csrf-token" ? (d.csrf || null) : null},
          json: async () => JSON.parse(d.text || "null"),
          text: async () => d.text || ""
        });
      };
      parent.postMessage({kittyBridge: {id, url, method: opts.method || "GET", body: opts.body || null, csrf: csrfToken}}, "*");
    });
  }
  async function authFetch(url, options) {
    const opts = {...(options || {}), credentials: "include", headers: {...((options && options.headers) || {})}};
    if (opts.method && opts.method !== "GET") {
      opts.headers["content-type"] = "application/json";
      if (csrfToken) opts.headers["x-csrf-token"] = csrfToken;
    }
    if (window.kittyHostFetch) {
      const d = await window.kittyHostFetch(url, opts);
      if (d) {
        if (d.csrf) csrfToken = d.csrf;
        let res = {ok:d.status>=200&&d.status<300,status:d.status,headers:{get:h=>String(h).toLowerCase()==="x-csrf-token"?(d.csrf||null):null},json:async()=>JSON.parse(d.text||"null"),text:async()=>d.text||""};
        if (res.status===403 && csrfToken && opts.method && opts.method!=="GET") {
          opts.headers["x-csrf-token"]=csrfToken;
          const d2 = await window.kittyHostFetch(url, opts);
          if (d2) { if(d2.csrf)csrfToken=d2.csrf; res={ok:d2.status>=200&&d2.status<300,status:d2.status,headers:{get:h=>String(h).toLowerCase()==="x-csrf-token"?(d2.csrf||null):null},json:async()=>JSON.parse(d2.text||"null"),text:async()=>d2.text||""}; }
        }
        if (res.status === 401 && api && api.cookies) {
          try {
            const c = await api.cookies.get({url: "https://www.roblox.com/", name: ".ROBLOSECURITY"});
            if (c && c.value) {
              const d3 = await window.kittyHostFetch(url, {...opts, cookie: c.value});
              if (d3) { if(d3.csrf)csrfToken=d3.csrf; res={ok:d3.status>=200&&d3.status<300,status:d3.status,headers:{get:h=>String(h).toLowerCase()==="x-csrf-token"?(d3.csrf||null):null},json:async()=>JSON.parse(d3.text||"null"),text:async()=>d3.text||""}; }
            }
          } catch (e) {}
        }
        return res;
      }
    }
    if (window.parent !== window) {
      try {
        let res = await bridgeFetch(url, opts);
        if (res.status === 403 && csrfToken && opts.method && opts.method !== "GET") res = await bridgeFetch(url, opts);
        return res;
      } catch (e) {}
    }
    let res = await fetch(url, opts);
    const fresh = res.headers.get("x-csrf-token");
    if (fresh) csrfToken = fresh;
    if (res.status === 403 && fresh && opts.method && opts.method !== "GET") {
      opts.headers["x-csrf-token"] = fresh;
      res = await fetch(url, opts);
      const again = res.headers.get("x-csrf-token");
      if (again) csrfToken = again;
    }
    return res;
  }
  async function currentUser() {
    const res = await authFetch("https://users.roblox.com/v1/users/authenticated");
    if (!res.ok) throw new Error("auth " + res.status);
    return res.json();
  }
  async function fetchWearingFull() {
    const res = await authFetch("https://avatar.roblox.com/v2/avatar/avatar");
    if (!res.ok) throw new Error("wearing " + res.status);
    return res.json();
  }
  async function fetchWearing() {
    const data = await fetchWearingFull();
    return (data.assets || []).map((a) => a.meta ? {id: a.id, meta: a.meta} : {id: a.id});
  }
  async function postWearing(assets) {
    const res = await authFetch("https://avatar.roblox.com/v2/avatar/set-wearing-assets", {
      method: "POST",
      body: JSON.stringify({assets})
    });
    let data = null;
    try { data = await res.json(); } catch (e) {}
    return {res, data};
  }
  async function itemDetails(ids) {
    const unique = [...new Set(ids.map(Number).filter(Boolean))];
    const thumbs = await assetThumbs(unique);
    const out = await Promise.all(unique.map(async (id) => {
      let name = "item " + id;
      let price = null;
      let assetType = null;
      try {
        const d = await fetchJson("https://economy.roproxy.com/v2/assets/" + id + "/details");
        name = d.Name || name;
        price = d.PriceInRobux != null ? d.PriceInRobux : null;
        assetType = d.AssetTypeId != null ? d.AssetTypeId : null;
      } catch (e) {}
      return {id, name, price, assetType, img: thumbs[id] || ""};
    }));
    return out;
  }

  let sandbox = [];
  let outfits = [];
  let sbTimer = null;
  let sbBody = {head: "#a3a2a5", torso: "#a3a2a5", arms: "#a3a2a5", legs: "#a3a2a5"};
  let sbScales = {height: 1, width: 1, head: 1, depth: 1, proportion: 0, bodyType: 0};
  let sbType = "R15";
  let sbCat = "all";
  let sbCursor = null;
  let sbQuery = "";
  let sbResults = [];
  let sbPreviewSeq = 0;
  let sbPreviewTimer = null;
  const SB_CATS = [
    ["all", "all", {}],
    ["hair", "hair", {Category: 11, Keyword: "hair", types: [41]}],
    ["hats", "hats", {Category: 11, Subcategory: 6, types: [8]}],
    ["face acc", "face", {Category: 11, Subcategory: 21, types: [42]}],
    ["neck", "neck", {Category: 11, Subcategory: 22, types: [43]}],
    ["shoulder", "shoulder", {Category: 11, Subcategory: 23, types: [44]}],
    ["front", "front", {Category: 11, Subcategory: 24, types: [45]}],
    ["back", "back", {Category: 11, Subcategory: 25, types: [46]}],
    ["waist", "waist", {Category: 11, Subcategory: 26, types: [47]}],
    ["shirts", "shirts", {Category: 3, Subcategory: 56}],
    ["pants", "pants", {Category: 3, Subcategory: 57}],
    ["tops", "tops", {Category: 3, Subcategory: 61}],
    ["bottoms", "bottoms", {Category: 3, Subcategory: 60}],
    ["dresses", "dresses", {Category: 3, Subcategory: 65}],
    ["shoes", "shoes", {Category: 3, Subcategory: 64}],
    ["heads", "heads", {Keyword: "head", types: [17, 79]}],
    ["faces", "faces", {Keyword: "face", types: [18]}]
  ];
  function sbNote(text) { $("sbNote").textContent = text || ""; }
  function metaOf(item) {
    if (!item.meta) item.meta = {order: 1, version: 1, position: {X: 0, Y: 0, Z: 0}, rotation: {X: 0, Y: 0, Z: 0}, scale: {X: 1, Y: 1, Z: 1}};
    for (const part of ["position", "rotation", "scale"]) {
      if (!item.meta[part]) item.meta[part] = part === "scale" ? {X: 1, Y: 1, Z: 1} : {X: 0, Y: 0, Z: 0};
      for (const axis of ["X", "Y", "Z"]) {
        const lower = axis.toLowerCase();
        if (item.meta[part][axis] == null && item.meta[part][lower] != null) item.meta[part][axis] = item.meta[part][lower];
        if (item.meta[part][axis] == null) item.meta[part][axis] = part === "scale" ? 1 : 0;
      }
    }
    return item.meta;
  }
  function sliderRow(item, i, label, part, axis, min, max, step) {
    const value = metaOf(item)[part][axis];
    return '<div class="ctl"><label>' + label + '</label><input type="range" min="' + min + '" max="' + max + '" step="' + step + '" value="' + value + '" data-sb-slider="' + i + '" data-part="' + part + '" data-axis="' + axis + '"><b>' + Number(value).toFixed(2) + "</b></div>";
  }
  function saveSandbox() { set({kittySandbox: sandbox, kittySandboxBody: {body: sbBody, scales: sbScales, type: sbType}}); }
  function paintBodyControls() {
    $("sbColorHead").value = sbBody.head;
    $("sbColorTorso").value = sbBody.torso;
    $("sbColorArms").value = sbBody.arms;
    $("sbColorLegs").value = sbBody.legs;
    $("sbScaleHeight").value = sbScales.height;
    $("sbScaleWidth").value = sbScales.width;
    $("sbScaleHead").value = sbScales.head;
    $("sbScaleProportion").value = sbScales.proportion;
    document.querySelectorAll("#sbTypeSeg button").forEach((b) => b.classList.toggle("on", b.dataset.sbtype === sbType));
  }
  function hex(c) { return String(c || "#a3a2a5").replace("#", "").toUpperCase(); }
  async function renderPreview() {
    const seq = ++sbPreviewSeq;
    const img = $("sbPreviewImg");
    const empty = $("sbPreviewEmpty");
    const state = $("sbPreviewState");
    if (!sandbox.length) {
      img.removeAttribute("src");
      img.style.display = "none";
      empty.style.display = "flex";
      state.textContent = "";
      return;
    }
    state.textContent = "rendering...";
    const payload = (withMeta) => ({
      thumbnailConfig: {thumbnailId: 2, thumbnailType: "2d", size: "420x420"},
      avatarDefinition: {
        assets: sandbox.map((item, i) => withMeta && item.meta ? {id: item.id, meta: {...item.meta, order: item.meta.order || i + 1, version: 1}} : {id: item.id}),
        bodyColors: {headColor: hex(sbBody.head), torsoColor: hex(sbBody.torso), leftArmColor: hex(sbBody.arms), rightArmColor: hex(sbBody.arms), leftLegColor: hex(sbBody.legs), rightLegColor: hex(sbBody.legs)},
        playerAvatarType: {playerAvatarType: sbType},
        scales: sbScales
      }
    });
    try {
      let lastError = null;
      for (const withMeta of [true, false, null]) {
        try {
          for (let poll = 0; poll < 10; poll++) {
            const res = await authFetch("https://avatar.roblox.com/v1/avatar/render", {method: "POST", body: JSON.stringify(withMeta === null ? {avatarDefinition: payload(false).avatarDefinition} : payload(withMeta))});
            if (seq !== sbPreviewSeq) return;
            if (!res.ok) throw new Error("render " + res.status);
            const data = await res.json();
            if (data.state === "Completed" && data.imageUrl) {
              img.src = data.imageUrl;
              img.style.display = "block";
              empty.style.display = "none";
              state.textContent = "";
              return;
            }
            if (data.state === "Pending" || data.state === "InReview") {
              await new Promise((r) => setTimeout(r, 900));
              continue;
            }
            throw new Error("render " + (data.state || "unknown"));
          }
          throw new Error("render pending");
        } catch (e) { lastError = e; }
      }
      throw lastError || new Error("render failed");
    } catch (e) {
      if (seq !== sbPreviewSeq) return;
      state.textContent = /401|403/.test(String(e && e.message)) ? "add your account in kitty accounts for preview" : "preview could not render " + String(e && e.message || "");
    }
  }
  function queuePreview() {
    clearTimeout(sbPreviewTimer);
    sbPreviewTimer = setTimeout(renderPreview, 650);
  }
  function markResults() {
    const worn = new Set(sandbox.map((x) => x.id));
    document.querySelectorAll("[data-sb-card]").forEach((card) => {
      card.classList.toggle("sbOn", worn.has(Number(card.dataset.sbCard)));
    });
  }
  function renderSandbox() {
    const box = $("sbItems");
    box.innerHTML = sandbox.length ? sandbox.map((item, i) =>
      '<div class="card sbItem"><div class="sbTop">' +
      (item.img ? '<img src="' + esc(item.img) + '" alt="">' : "") +
      '<div><div class="name">' + esc(item.name) + '</div><div class="usd">' + (item.price != null ? fmt(item.price) + " robux" : "price unknown") + " · id " + item.id + "</div></div>" +
      '<button class="x" data-sb-remove="' + i + '">×</button></div>' +
      '<div class="acts"><button data-sb-adjust="' + i + '">adjust</button><a href="https://www.roblox.com/catalog/' + item.id + '" target="_blank" rel="noreferrer"><button type="button">view</button></a></div>' +
      '<div class="sliders" id="sbSliders' + i + '">' +
      sliderRow(item, i, "move x", "position", "X", -0.25, 0.25, 0.01) +
      sliderRow(item, i, "move y", "position", "Y", -0.25, 0.25, 0.01) +
      sliderRow(item, i, "move z", "position", "Z", -0.25, 0.25, 0.01) +
      sliderRow(item, i, "turn x", "rotation", "X", -30, 30, 1) +
      sliderRow(item, i, "turn y", "rotation", "Y", -30, 30, 1) +
      sliderRow(item, i, "turn z", "rotation", "Z", -30, 30, 1) +
      sliderRow(item, i, "size", "scale", "X", 0.8, 1.2, 0.01) +
      '<button class="wide ghost" data-sb-reset="' + i + '">reset adjustment</button></div></div>'
    ).join("") : '';
    const total = sandbox.reduce((sum, item) => sum + (item.price || 0), 0);
    $("sbTotal").textContent = fmt(total) + " robux";
    $("sbCount").textContent = sandbox.length + (sandbox.length === 1 ? " item" : " items");
    box.querySelectorAll("[data-sb-remove]").forEach((btn) => btn.addEventListener("click", () => {
      sandbox.splice(Number(btn.dataset.sbRemove), 1);
      saveSandbox(); renderSandbox();
    }));
    box.querySelectorAll("[data-sb-adjust]").forEach((btn) => btn.addEventListener("click", () => {
      $("sbSliders" + btn.dataset.sbAdjust).classList.toggle("on");
    }));
    box.querySelectorAll("[data-sb-reset]").forEach((btn) => btn.addEventListener("click", () => {
      const item = sandbox[Number(btn.dataset.sbReset)];
      delete item.meta; metaOf(item);
      saveSandbox(); renderSandbox();
      $("sbSliders" + btn.dataset.sbReset).classList.add("on");
      queueLiveAdjust(item);
    }));
    box.querySelectorAll("[data-sb-slider]").forEach((input) => input.addEventListener("input", () => {
      const item = sandbox[Number(input.dataset.sbSlider)];
      const meta = metaOf(item);
      const value = Number(input.value);
      if (input.dataset.part === "scale") meta.scale = {X: value, Y: value, Z: value};
      else meta[input.dataset.part][input.dataset.axis] = value;
      input.nextElementSibling.textContent = value.toFixed(2);
      saveSandbox(); queueLiveAdjust(item); queuePreview();
    }));
    markResults();
    queuePreview();
  }
  function queueLiveAdjust(item) {
    clearTimeout(sbTimer);
    sbTimer = setTimeout(async () => {
      try {
        const wearing = await fetchWearing();
        if (!wearing.some((a) => a.id === item.id)) return;
        const next = wearing.map((a) => a.id === item.id ? {id: a.id, meta: {...(a.meta || {}), ...metaOf(item)}} : a);
        const out = await postWearing(next);
        if (out.res.ok) sbNote("adjusted " + item.name + " ♡");
        else sbNote("roblox refused that adjustment, some items cannot be adjusted");
      } catch (e) {}
    }, 600);
  }
  function renderCats() {
    $("sbCats").innerHTML = SB_CATS.map(([key, label]) =>
      '<button data-sb-cat="' + key + '" class="' + (sbCat === key ? "on" : "") + '">' + label + "</button>"
    ).join("");
    $("sbCats").querySelectorAll("[data-sb-cat]").forEach((btn) => btn.addEventListener("click", () => {
      sbCat = btn.dataset.sbCat;
      renderCats();
      sbBrowse(false);
    }));
  }
  function renderResults() {
    $("sbResults").innerHTML = sbResults.map((item) =>
      '<div class="card sbCard" data-sb-card="' + item.id + '" title="click to add or remove">' +
      (item.img ? '<img src="' + esc(item.img) + '" alt="" loading="lazy">' : '<div class="sbNoImg"></div>') +
      '<div class="name">' + esc(item.name) + '</div><div class="usd">' + (item.price != null ? fmt(item.price) + " robux" : "off sale") + "</div>" +
      '<span class="sbCheck">✓</span></div>'
    ).join("");
    $("sbResults").querySelectorAll("[data-sb-card]").forEach((card) => card.addEventListener("click", () => {
      const item = sbResults.find((x) => x.id === Number(card.dataset.sbCard));
      if (!item) return;
      const at = sandbox.findIndex((x) => x.id === item.id);
      if (at >= 0) sandbox.splice(at, 1);
      else sandbox.push({...item});
      saveSandbox(); renderSandbox();
    }));
    $("sbMore").hidden = !sbCursor;
    markResults();
  }
  async function sbBrowse(more) {
    const cat = SB_CATS.find(([key]) => key === sbCat) || SB_CATS[0];
    const spec = cat[2];
    if (!more) { sbCursor = null; sbResults = []; }
    sbNote("looking...");
    try {
      const idMatch = sbQuery.match(/catalog\/(\d+)/) || (/^\d+$/.test(sbQuery) ? [null, sbQuery] : null);
      if (idMatch && !more) {
        sbResults = await itemDetails([Number(idMatch[1])]);
        sbCursor = null;
      } else {
        const params = new URLSearchParams({Limit: "30"});
        if (spec.Category) params.set("Category", spec.Category);
        if (spec.Subcategory) params.set("Subcategory", spec.Subcategory);
        const keyword = sbQuery || spec.Keyword || "";
        if (keyword) params.set("Keyword", keyword);
        if (!sbQuery) params.set("SortType", "1");
        if (more && sbCursor) params.set("Cursor", sbCursor);
        let data;
        try {
          data = await fetchJson("https://catalog.roblox.com/v1/search/items/details?" + params.toString());
        } catch (e) {
          data = await fetchJson("https://catalog.roproxy.com/v1/search/items/details?" + params.toString());
        }
        sbCursor = data.nextPageCursor || null;
        let rows = (data.data || []).filter((x) => x.itemType === "Asset");
        if (spec.types && !sbQuery) {
          const filtered = rows.filter((x) => spec.types.includes(x.assetType));
          if (filtered.length) rows = filtered;
        }
        const thumbs = await assetThumbs(rows.map((x) => x.id));
        const items = rows.map((x) => ({id: x.id, name: x.name, price: x.price != null ? x.price : (x.lowestPrice != null ? x.lowestPrice : null), assetType: x.assetType, img: thumbs[x.id] || ""}));
        sbResults = more ? sbResults.concat(items.filter((x) => !sbResults.some((y) => y.id === x.id))) : items;
      }
      sbNote(sbResults.length ? "" : "nothing found");
      renderResults();
    } catch (e) {
      sbNote("could not reach the catalog, try again");
      if (!more) { sbResults = []; renderResults(); }
    }
  }
  function sbSearch() {
    sbQuery = $("sbInput").value.trim();
    sbBrowse(false);
  }
  $("sbSearch").addEventListener("click", sbSearch);
  $("sbInput").addEventListener("keydown", (e) => { if (e.key === "Enter") sbSearch(); });
  $("sbMore").addEventListener("click", () => sbBrowse(true));
  $("sbClear").addEventListener("click", () => {
    sandbox = [];
    saveSandbox(); renderSandbox();
    sbNote("");
  });
  document.querySelectorAll("#sbTypeSeg button").forEach((btn) => btn.addEventListener("click", () => {
    sbType = btn.dataset.sbtype;
    paintBodyControls(); saveSandbox(); queuePreview();
  }));
  [["sbColorHead", "head"], ["sbColorTorso", "torso"], ["sbColorArms", "arms"], ["sbColorLegs", "legs"]].forEach(([id, key]) => {
    $(id).addEventListener("input", (e) => { sbBody[key] = e.target.value; saveSandbox(); queuePreview(); });
  });
  [["sbScaleHeight", "height"], ["sbScaleWidth", "width"], ["sbScaleHead", "head"], ["sbScaleProportion", "proportion"]].forEach(([id, key]) => {
    $(id).addEventListener("input", (e) => { sbScales[key] = Number(e.target.value); saveSandbox(); queuePreview(); });
  });

  async function applySandbox() {
    if (!sandbox.length) { sbNote("add something first"); return; }
    sbNote("wearing what you own...");
    $("sbUnowned").innerHTML = "";
    try {
      const assets = sandbox.map((item, i) => item.meta ? {id: item.id, meta: {...item.meta, order: item.meta.order || i + 1, version: item.meta.version || 1}} : {id: item.id});
      let out = await postWearing(assets);
      if (!out.res.ok) out = await postWearing(sandbox.map((item) => ({id: item.id})));
      if (!out.res.ok) throw new Error("apply " + out.res.status);
      const invalid = (out.data && (out.data.invalidAssetIds || (out.data.invalidAssets || []).map((a) => a.id))) || [];
      const unowned = sandbox.filter((item) => invalid.includes(item.id));
      sbNote("worn ♡" + (unowned.length ? ", " + unowned.length + " not owned so skipped" : ""));
      if (unowned.length) {
        $("sbUnowned").innerHTML = "not owned: " + unowned.map((item) => '<a href="https://www.roblox.com/catalog/' + item.id + '" target="_blank" rel="noreferrer">' + esc(item.name) + (item.price != null ? " (" + fmt(item.price) + ")" : "") + "</a>").join(", ");
      }
      authFetch("https://avatar.roblox.com/v1/avatar/redraw-thumbnail", {method: "POST"}).catch(() => {});
    } catch (e) {
      sbNote(/401|403/.test(String(e && e.message)) ? "no account saved in kitty yet" : "could not apply, roblox said " + String(e && e.message || "no"));
    }
  }
  $("sbApply").addEventListener("click", applySandbox);
  function bodyFromAvatar(data) {
    const c = data.bodyColors || {};
    const toHex = (v, fallback) => {
      if (!v) return fallback;
      const h = String(v).replace("#", "");
      return /^[0-9a-f]{6}$/i.test(h) ? "#" + h.toLowerCase() : fallback;
    };
    if (c.headColor || c.torsoColor) {
      sbBody = {
        head: toHex(c.headColor, sbBody.head),
        torso: toHex(c.torsoColor, sbBody.torso),
        arms: toHex(c.leftArmColor || c.rightArmColor, sbBody.arms),
        legs: toHex(c.leftLegColor || c.rightLegColor, sbBody.legs)
      };
    }
    if (data.scales) sbScales = {...sbScales, ...data.scales};
    const t = data.playerAvatarType;
    const typeName = typeof t === "string" ? t : (t && t.playerAvatarType);
    if (typeName === "R6" || typeName === "R15") sbType = typeName;
    paintBodyControls();
  }
  $("sbLoadWearing").addEventListener("click", async () => {
    sbNote("loading your outfit...");
    try {
      const data = await fetchWearingFull();
      const wearing = (data.assets || []).map((a) => a.meta ? {id: a.id, meta: a.meta} : {id: a.id});
      if (!wearing.length) { sbNote("roblox says you are wearing nothing it can list"); return; }
      const items = await itemDetails(wearing.map((a) => a.id));
      sandbox = items.map((item) => {
        const worn = wearing.find((a) => a.id === item.id);
        return worn && worn.meta ? {...item, meta: worn.meta} : item;
      });
      bodyFromAvatar(data);
      saveSandbox(); renderSandbox();
      sbNote("loaded " + sandbox.length + " items ♡");
    } catch (e) {
      const msg = String(e && e.message || e);
      sbNote(/401|403/.test(msg) ? "no account saved in kitty yet, add it in accounts and try again" : "could not load your outfit (" + msg + "), try again");
    }
  });
  async function copyOutfit() {
    const q = $("sbCopyInput").value.trim();
    if (!q) return;
    sbNote("copying their outfit...");
    try {
      let userId = /^\d+$/.test(q) ? q : null;
      if (!userId) {
        const found = await fetchPost("https://users.roproxy.com/v1/usernames/users", {usernames: [q], excludeBannedUsers: false});
        if (!found.data || !found.data.length) { sbNote("no account with that username"); return; }
        userId = found.data[0].id;
      }
      const avatar = await fetchJson("https://avatar.roproxy.com/v1/users/" + userId + "/avatar").catch(() => null);
      let ids = [];
      if (avatar && avatar.assets) {
        ids = avatar.assets.map((a) => a.id);
        bodyFromAvatar(avatar);
      } else {
        const wearing = await fetchJson("https://avatar.roproxy.com/v1/users/" + userId + "/currently-wearing");
        ids = wearing.assetIds || [];
      }
      sandbox = await itemDetails(ids);
      saveSandbox(); renderSandbox();
      sbNote("copied " + sandbox.length + " items, hit wear what i own");
    } catch (e) {
      sbNote("could not copy that outfit, try again");
    }
  }
  $("sbCopy").addEventListener("click", copyOutfit);
  $("sbCopyInput").addEventListener("keydown", (e) => { if (e.key === "Enter") copyOutfit(); });

  function outfitPayload(name, items) {
    return {n: name, items: items.map((x) => x.meta ? {id: x.id, meta: x.meta} : {id: x.id}), body: sbBody, scales: sbScales, type: sbType};
  }
  function renderOutfits() {
    $("sbOutfits").innerHTML = outfits.length ? outfits.map((outfit, i) =>
      '<div class="outfitRow"><div class="grow"><div>' + esc(outfit.name) + '</div><div class="usd">' + outfit.items.length + " items</div></div>" +
      '<button data-outfit-load="' + i + '">load</button><button data-outfit-code="' + i + '">code</button><button data-outfit-del="' + i + '">delete</button></div>'
    ).join("") : '';
    $("sbOutfits").querySelectorAll("[data-outfit-load]").forEach((btn) => btn.addEventListener("click", async () => {
      const outfit = outfits[Number(btn.dataset.outfitLoad)];
      await loadOutfitData(outfit);
      sbNote("loaded " + outfit.name);
    }));
    $("sbOutfits").querySelectorAll("[data-outfit-code]").forEach((btn) => btn.addEventListener("click", () => {
      const outfit = outfits[Number(btn.dataset.outfitCode)];
      $("sbCode").value = outfitCode(outfit.name, outfit.items, outfit);
      $("sbCode").select();
      sbNote("code ready, copy it");
    }));
    $("sbOutfits").querySelectorAll("[data-outfit-del]").forEach((btn) => btn.addEventListener("click", () => {
      outfits.splice(Number(btn.dataset.outfitDel), 1);
      set({kittyOutfits: outfits});
      renderOutfits();
    }));
  }
  async function loadOutfitData(data) {
    const items = await itemDetails((data.items || []).map((x) => x.id));
    sandbox = items.map((item) => {
      const saved = (data.items || []).find((x) => x.id === item.id);
      return saved && saved.meta ? {...item, meta: saved.meta} : item;
    });
    if (data.body) sbBody = {...sbBody, ...data.body};
    if (data.scales) sbScales = {...sbScales, ...data.scales};
    if (data.type === "R6" || data.type === "R15") sbType = data.type;
    paintBodyControls();
    saveSandbox(); renderSandbox();
  }
  function outfitCode(name, items, extra) {
    const payload = extra && extra.body ? {n: name, items: items.map((x) => x.meta ? {id: x.id, meta: x.meta} : {id: x.id}), body: extra.body, scales: extra.scales, type: extra.type} : outfitPayload(name, items);
    const raw = btoa(unescape(encodeURIComponent(JSON.stringify(payload))));
    return "kitty1." + raw.replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
  }
  $("sbSaveOutfit").addEventListener("click", () => {
    const name = $("sbOutfitName").value.trim() || "outfit " + (outfits.length + 1);
    if (!sandbox.length) { sbNote("add something first"); return; }
    outfits = outfits.filter((x) => x.name !== name);
    const payload = outfitPayload(name, sandbox);
    outfits.unshift({name, items: payload.items, body: payload.body, scales: payload.scales, type: payload.type});
    set({kittyOutfits: outfits});
    $("sbOutfitName").value = "";
    renderOutfits();
    sbNote("saved " + name + " ♡");
  });
  $("sbExport").addEventListener("click", async () => {
    if (!sandbox.length) { sbNote("add something first"); return; }
    const code = outfitCode($("sbOutfitName").value.trim() || "kitty outfit", sandbox);
    $("sbCode").value = code;
    try { await navigator.clipboard.writeText(code); sbNote("code copied ♡"); }
    catch (e) { $("sbCode").select(); sbNote("code ready, copy it"); }
  });
  $("sbImport").addEventListener("click", async () => {
    const code = $("sbCode").value.trim();
    try {
      if (!code.startsWith("kitty1.")) throw new Error("bad code");
      let raw = code.slice(7).replace(/-/g, "+").replace(/_/g, "/");
      while (raw.length % 4) raw += "=";
      const payload = JSON.parse(decodeURIComponent(escape(atob(raw))));
      await loadOutfitData(payload);
      sbNote("loaded " + (payload.n || "outfit") + " ♡");
    } catch (e) {
      sbNote("that code does not look right");
    }
  });
  Promise.all([get("kittySandbox"), get("kittyOutfits"), get("kittySandboxBody")]).then(([savedSandbox, savedOutfits, savedBody]) => {
    if (Array.isArray(savedSandbox)) sandbox = savedSandbox;
    if (Array.isArray(savedOutfits)) outfits = savedOutfits;
    if (savedBody) {
      if (savedBody.body) sbBody = {...sbBody, ...savedBody.body};
      if (savedBody.scales) sbScales = {...sbScales, ...savedBody.scales};
      if (savedBody.type) sbType = savedBody.type;
    }
    paintBodyControls();
    renderCats();
    renderSandbox();
    renderOutfits();
    sbBrowse(false);
  });

  let alts = [];
  let me = null;
  async function renderAlts() {
    try {
      me = await currentUser();
      $("altCurrent").textContent = "you are " + me.displayName + " (@" + me.name + ")";
    } catch (e) {
      me = null;
      $("altCurrent").textContent = "no account saved in kitty yet";
    }
    $("altList").innerHTML = alts.length ? alts.map((alt, i) =>
      '<div class="altCard">' + (alt.avatar ? '<img src="' + esc(alt.avatar) + '" alt="">' : "") +
      '<div class="grow"><div>' + esc(alt.displayName || alt.name) + '</div><div class="usd">@' + esc(alt.name) + (me && me.id === alt.id ? " · current" : "") + "</div></div>" +
      (window.kittyLaunchAccount ? '<button data-alt-launch="' + i + '">launch</button>' : '<button data-alt-switch="' + i + '">switch</button>') + '<button class="ghost" data-alt-del="' + i + '">delete</button></div>'
    ).join("") : '';
    $("altList").querySelectorAll("[data-alt-del]").forEach((btn) => btn.addEventListener("click", () => {
      alts.splice(Number(btn.dataset.altDel), 1);
      set({kittyAlts: alts});
      renderAlts();
    }));
    $("altList").querySelectorAll("[data-alt-switch]").forEach((btn) => btn.addEventListener("click", () => switchAlt(Number(btn.dataset.altSwitch))));
    $("altList").querySelectorAll("[data-alt-launch]").forEach((btn) => btn.addEventListener("click", async () => {
      const alt = alts[Number(btn.dataset.altLaunch)];
      if (!alt) return;
      btn.disabled = true;
      const res = await window.kittyLaunchAccount(alt.id);
      $("altNote").textContent = res && res.ok ? "launched @" + alt.name : "launch failed" + (res && res.error ? ": " + res.error : "");
      btn.disabled = false;
    }));
  }
  async function ensureCookiePermission() {
    if (!api || !api.permissions) return true;
    const want = {permissions: ["cookies"], origins: ["*://*.roblox.com/*"]};
    try {
      if (await api.permissions.contains(want)) return true;
      return await api.permissions.request(want);
    } catch (e) { return false; }
  }
  async function readCookie() {
    if (!api || !api.cookies) throw new Error("account session unavailable");
    let cookie = null;
    try { cookie = await api.cookies.get({url: "https://www.roblox.com/", name: ".ROBLOSECURITY"}); }
    catch (e) { throw new Error("could not read your kitty account session"); }
    if (!cookie || !cookie.value) throw new Error("no account saved in kitty yet, add it in accounts first");
    return cookie.value;
  }
  function altPayload() {
    return {kittyAccounts: 1, accounts: alts.map((a) => ({id: a.id, name: a.name, displayName: a.displayName || a.name, avatar: a.avatar || "", cookie: a.cookie}))};
  }
  async function sendToClient() {
    const code = $("altPair").value.trim();
    if (!alts.length) { $("altNote").textContent = "no saved accounts yet"; return; }
    if (!/^\d{6}$/.test(code)) { $("altNote").textContent = "enter the 6 digit pairing code from the client"; return; }
    if (api && api.permissions) {
      try { await api.permissions.request({origins: ["http://127.0.0.1:8766/*"]}); } catch (e) {}
    }
    $("altNote").textContent = "sending...";
    try {
      const res = await fetch("http://127.0.0.1:8766/import", {method: "POST", headers: {"content-type": "application/json", "x-kitty-pair": code}, body: JSON.stringify(altPayload())});
      const data = await res.json().catch(() => ({}));
      if (!res.ok) throw new Error(data.error || ("client said " + res.status));
      $("altNote").textContent = "sent " + (data.imported || alts.length) + " account(s) to client ♡";
    } catch (e) {
      $("altNote").textContent = /pairing/.test(e.message) ? "wrong pairing code" : "could not reach client, open accounts tab in kitty client first";
    }
  }
  $("altSend")?.addEventListener("click", sendToClient);
  $("altExport")?.addEventListener("click", () => {
    if (!alts.length) { $("altNote").textContent = "no saved accounts yet"; return; }
    const blob = new Blob([JSON.stringify(altPayload())], {type: "application/json"});
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob); a.download = "kitty-accounts.json"; a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 4000);
    $("altNote").textContent = "exported, import it in the client";
  });
  $("altImport")?.addEventListener("click", () => $("altFile").click());
  $("altFile")?.addEventListener("change", async () => {
    const file = $("altFile").files[0];
    if (!file) return;
    try {
      const data = JSON.parse(await file.text());
      const list = Array.isArray(data.accounts) ? data.accounts : [];
      let added = 0;
      for (const a of list) {
        if (!a.cookie || !a.name) continue;
        alts = alts.filter((x) => x.id !== a.id && x.name !== a.name);
        alts.push({id: a.id, name: a.name, displayName: a.displayName || a.name, avatar: a.avatar || "", cookie: a.cookie, savedAt: Date.now()});
        added++;
      }
      await set({kittyAlts: alts});
      renderAlts();
      $("altNote").textContent = added ? "imported " + added + " account(s) ♡" : "no accounts in that file";
    } catch (e) { $("altNote").textContent = "that file does not look right"; }
    $("altFile").value = "";
  });
  $("altSave").addEventListener("click", async () => {
    try {
      if (!await ensureCookiePermission()) { $("altCurrent").textContent = "cookies permission denied, allow it and try again"; return; }
      const user = await currentUser().catch(() => { throw new Error("no account saved in kitty yet"); });
      const cookie = await readCookie();
      const avatar = await thumbUrl("users/avatar-headshot", [user.id]);
      alts = alts.filter((x) => x.id !== user.id);
      alts.unshift({id: user.id, name: user.name, displayName: user.displayName, avatar: avatar[0] || "", cookie, savedAt: Date.now()});
      await set({kittyAlts: alts});
      renderAlts();
      $("altCurrent").textContent = "saved @" + user.name + " ♡";
    } catch (e) {
      $("altCurrent").textContent = "could not save, " + e.message;
    }
  });
  async function switchAlt(index) {
    const alt = alts[index];
    if (!alt) return;
    try {
      if (!await ensureCookiePermission()) { $("altCurrent").textContent = "cookies permission denied, allow it and try again"; return; }
      if (!api || !api.cookies) throw new Error("cookies api unavailable");
      if (me) {
        const fresh = await readCookie().catch(() => null);
        const mine = alts.find((x) => x.id === me.id);
        if (fresh && mine) {
          mine.cookie = fresh;
          mine.savedAt = Date.now();
          await set({kittyAlts: alts});
        }
      }
      await api.cookies.set({
        url: "https://www.roblox.com/",
        name: ".ROBLOSECURITY",
        value: alt.cookie,
        domain: ".roblox.com",
        path: "/",
        secure: true,
        httpOnly: true,
        expirationDate: Math.floor(Date.now() / 1000) + 60 * 60 * 24 * 365
      });
      if (api.tabs) {
        const tabs = await api.tabs.query({url: ["https://www.roblox.com/*"]});
        for (const tab of tabs || []) {
          if (tab.id != null) api.tabs.reload(tab.id);
        }
        if (!tabs || !tabs.length) api.tabs.create({url: "https://www.roblox.com/home"});
      }
      $("altCurrent").textContent = "switching to @" + alt.name + "...";
      setTimeout(renderAlts, 1500);
    } catch (e) {
      $("altCurrent").textContent = "switch failed, that saved session may be dead, log in as them and save again";
    }
  }
  get("kittyAlts").then((saved) => {
    if (Array.isArray(saved)) alts = saved;
    renderAlts();
  });

  const B32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  function base32Decode(input) {
    const clean = String(input).toUpperCase().replace(/[\s=-]/g, "");
    if (!clean || /[^A-Z2-7]/.test(clean)) throw new Error("bad secret");
    let bits = 0;
    let value = 0;
    const bytes = [];
    for (const ch of clean) {
      value = (value << 5) | B32.indexOf(ch);
      bits += 5;
      if (bits >= 8) {
        bytes.push((value >>> (bits - 8)) & 255);
        bits -= 8;
      }
    }
    if (!bytes.length) throw new Error("bad secret");
    return new Uint8Array(bytes);
  }
  async function totp(secret, atMs) {
    const key = await crypto.subtle.importKey("raw", base32Decode(secret), {name: "HMAC", hash: "SHA-1"}, false, ["sign"]);
    const counter = Math.floor((atMs == null ? Date.now() : atMs) / 30000);
    const msg = new ArrayBuffer(8);
    const view = new DataView(msg);
    view.setUint32(0, Math.floor(counter / 4294967296));
    view.setUint32(4, counter >>> 0);
    const sig = new Uint8Array(await crypto.subtle.sign("HMAC", key, msg));
    const offset = sig[sig.length - 1] & 15;
    const binary = ((sig[offset] & 127) << 24) | ((sig[offset + 1] & 255) << 16) | ((sig[offset + 2] & 255) << 8) | (sig[offset + 3] & 255);
    return String(binary % 1000000).padStart(6, "0");
  }
  window.kittyTotp = totp;
  let vault = [];
  let vaultTimer = null;
  async function renderVault() {
    const box = $("vaultList");
    if (!vault.length) {
      box.innerHTML = '';
      return;
    }
    const remain = 30 - Math.floor(Date.now() / 1000) % 30;
    const cards = await Promise.all(vault.map(async (entry, i) => {
      let code = "------";
      try { code = await totp(entry.secret); } catch (e) {}
      return '<div class="vaultCard" data-vault-copy="' + i + '"><button class="ghost vDel" data-vault-del="' + i + '">delete</button>' +
        '<div class="vName">' + esc(entry.name) + '</div><div class="vCode">' + code.slice(0, 3) + " " + code.slice(3) + "</div>" +
        '<div class="vaultBar"><i style="width:' + Math.round(remain / 30 * 100) + '%"></i></div>' +
        '<div class="note">tap to copy · new code in ' + remain + "s</div></div>";
    }));
    box.innerHTML = cards.join("");
    box.querySelectorAll("[data-vault-copy]").forEach((card) => card.addEventListener("click", async (e) => {
      if (e.target.closest("[data-vault-del]")) return;
      const entry = vault[Number(card.dataset.vaultCopy)];
      try {
        await navigator.clipboard.writeText(await totp(entry.secret));
        $("vaultNote").textContent = "copied " + entry.name + " code ♡";
      } catch (err) {
        $("vaultNote").textContent = "copy failed, read it off the card";
      }
    }));
    box.querySelectorAll("[data-vault-del]").forEach((btn) => btn.addEventListener("click", () => {
      vault.splice(Number(btn.dataset.vaultDel), 1);
      set({kittyVault: vault});
      renderVault();
    }));
  }
  function startVaultClock() {
    clearInterval(vaultTimer);
    vaultTimer = setInterval(() => {
      if ($("tab-vault").classList.contains("on")) renderVault();
    }, 1000);
  }
  $("vaultAdd").addEventListener("click", async () => {
    let name = $("vaultName").value.trim();
    let secret = $("vaultSecret").value.trim();
    try {
      if (/^otpauth:\/\//i.test(secret)) {
        const url = new URL(secret);
        secret = url.searchParams.get("secret") || "";
        if (!name) name = decodeURIComponent(url.pathname.replace(/^\/+/, "")).split(":").pop() || url.searchParams.get("issuer") || "account";
      }
      secret = secret.toUpperCase().replace(/[\s-]/g, "");
      base32Decode(secret);
      await totp(secret);
      vault = vault.filter((x) => x.name !== (name || "account"));
      vault.unshift({name: name || "account", secret});
      await set({kittyVault: vault});
      $("vaultName").value = "";
      $("vaultSecret").value = "";
      $("vaultNote").textContent = "added ♡";
      renderVault();
    } catch (e) {
      $("vaultNote").textContent = "that secret does not look right, check it and try again";
    }
  });
  get("kittyVault").then((saved) => {
    if (Array.isArray(saved)) vault = saved;
    renderVault();
    startVaultClock();
  });
})();

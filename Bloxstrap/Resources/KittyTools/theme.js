const KITTY_DEFAULTS = {enabled: true, bg: "#0a0a0c", surface: "#141216", accent: "#ff8fab", text: "#e8e3e6", font: "mono", radius: 4, bgImage: "", dim: 60, hideSidebar: false, hideFriends: false, hideRecommendations: false, hideFooter: false, compact: false, avatarToggle: true, kittyLogo: true, hideChat: false, hideRobux: false, streamer: false, customCss: ""};
const kittyStore = typeof browser !== "undefined" && browser.storage ? browser.storage.local : (typeof chrome !== "undefined" && chrome.storage ? chrome.storage.local : null);
function kittyLoad() {
  return new Promise((resolve) => {
    if (!kittyStore) return resolve({...KITTY_DEFAULTS});
    try {
      const out = kittyStore.get("kittyTheme");
      if (out && out.then) out.then((d) => resolve({...KITTY_DEFAULTS, ...(d.kittyTheme || {})}), () => resolve({...KITTY_DEFAULTS}));
      else kittyStore.get("kittyTheme", (d) => resolve({...KITTY_DEFAULTS, ...((d && d.kittyTheme) || {})}));
    } catch (e) { resolve({...KITTY_DEFAULTS}); }
  });
}
function kittySave(theme) {
  if (!kittyStore) return Promise.resolve();
  try {
    const out = kittyStore.set({kittyTheme: theme});
    return out && out.then ? out : Promise.resolve();
  } catch (e) { return Promise.resolve(); }
}
function kittyCss(t) {
  const vars = ":root{--kitty-bg:" + t.bg + ";--kitty-surface:" + t.surface + ";--kitty-accent:" + t.accent + ";--kitty-text:" + t.text + "}";
  if (!t.enabled) return vars + "\n" + (t.customCss || "");
  const font = t.font === "mono" ? '"JetBrains Mono",ui-monospace,Consolas,monospace' : t.font === "rounded" ? '"Baloo 2","Quicksand",ui-rounded,system-ui,sans-serif' : "inherit";
  const r = Math.max(0, Math.min(32, Number(t.radius) || 0)) + "px";
  const dim = Math.max(0, Math.min(95, Number(t.dim) || 0)) / 100;
  const bgImg = t.bgImage && /^https:\/\//.test(t.bgImage) ? 'background-image:linear-gradient(rgba(0,0,0,' + dim + '),rgba(0,0,0,' + dim + ')),url("' + t.bgImage.replace(/"/g, "") + '")!important;background-size:cover!important;background-attachment:fixed!important;background-position:center!important;' : "";
  let css = ":root{--kitty-bg:" + t.bg + ";--kitty-surface:" + t.surface + ";--kitty-accent:" + t.accent + ";--kitty-text:" + t.text + ";--kitty-radius:" + r + "}"
    + "html,body{background-color:" + t.bg + "!important;color:" + t.text + "!important;" + bgImg + "}"
    + "body,body *:not(.kitty-card):not(.kitty-card *){font-family:" + font + "!important}"
    + "#header,.navbar,.rbx-header,.navigation,.left-navigation{background-color:" + t.surface + "!important;color:" + t.text + "!important;border-color:" + t.accent + "33!important}"
    + ".content,.container-main,.section,.card,.rbx-panel,.modal-content,.dropdown-menu,.popover,.game-card,.item-card,.profile-header,.profile-container{background-color:" + t.surface + "!important;color:" + t.text + "!important;border-radius:" + r + "!important}"
    + "a,.text-link{color:" + t.accent + "!important}"
    + "button,.btn,.btn-primary,.btn-secondary,.btn-growth{background-color:" + t.accent + "!important;color:" + t.bg + "!important;border-color:" + t.accent + "!important;border-radius:" + r + "!important}"
    + "input,textarea,select,.form-control{background-color:" + t.bg + "!important;color:" + t.text + "!important;border:1px solid " + t.accent + "66!important;border-radius:" + r + "!important}"
    + "img,.thumbnail-2d-container,.avatar-card-image{border-radius:" + r + "!important}"
    + "h1,h2,h3,h4,.text-label,.text-header{color:" + t.text + "!important}"
    + "::selection{background:transparent}"
    + "::-webkit-scrollbar{width:10px}::-webkit-scrollbar-thumb{background:" + t.accent + ";border-radius:" + r + "}::-webkit-scrollbar-track{background:" + t.bg + "}";
  if (t.hideSidebar) css += ".left-navigation,#navigation,.rbx-left-col{display:none!important}.content{margin-left:0!important}";
  if (t.hideFriends) css += "[class*=friend i],[id*=friend i]{display:none!important}";
  if (t.hideRecommendations) css += "[class*=recommend i],[class*=sponsor i],[class*=discover i]{display:none!important}";
  if (t.hideFooter) css += "footer,.footer,.rbx-footer{display:none!important}";
  if (t.hideChat) css += "#chat-container,.chat-container,#chat,.chat-main,[class*=chat-container i]{display:none!important}";
  if (t.hideRobux) css += "#header [class*=robux i],.rbx-header [class*=robux i],#navigation-robux,.navigation-robux,[id*=robux-balance i],[class*=robux-balance i]{display:none!important}";
  if (t.streamer) css += "#header .text-header,#header [class*=username i],#header [class*=robux i],.rbx-header [class*=username i],#navigation .text-header,.left-navigation .text-header,[class*=notification i] .badge,#header .notification-badge{filter:blur(7px)!important;transition:filter .15s}#header .text-header:hover,#header [class*=username i]:hover,#header [class*=robux i]:hover,.rbx-header [class*=username i]:hover,#navigation .text-header:hover,.left-navigation .text-header:hover{filter:none!important}";
  if (t.compact) css += ".section,.card,.game-card{padding:6px!important;margin-bottom:6px!important}body{font-size:13px!important}";
  return css + "\n" + (t.customCss || "");
}
function kittyApply(t) {
  let el = document.getElementById("kitty-theme-style");
  if (!el) {
    el = document.createElement("style");
    el.id = "kitty-theme-style";
    (document.head || document.documentElement).appendChild(el);
  }
  el.textContent = kittyCss(t);
}

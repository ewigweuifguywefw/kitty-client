import base64
import ctypes
import hashlib
import hmac
import secrets
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import io
import zipfile
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import threading
import time
import urllib.parse
import urllib.request
import webbrowser
import tkinter as tk
from tkinter import colorchooser, filedialog

import customtkinter as ctk
from PIL import Image, ImageDraw

APP_NAME = "kitty"
VERSION = "1.7.2"
BG = "#0a0a0c"
CARD = "#131316"
INSET = "#1b1b1f"
BORDER = "#28282f"
TEXT = "#f4f4f5"
MUTED = "#8e8e97"
PINK = "#ff8fab"
PINK_HOVER = "#ff7496"
DOT = "#33202a"
HEART = "#6b4152"
FONT = "Consolas"


def app_dir():
    base = os.environ.get("APPDATA") or os.path.expanduser("~")
    path = os.path.join(base, "kitty-client")
    os.makedirs(path, exist_ok=True)
    return path


CONFIG_PATH = os.path.join(app_dir(), "config.json")
MODS_DIR = os.path.join(app_dir(), "mods")
os.makedirs(MODS_DIR, exist_ok=True)

DEFAULTS = {
    "recent": [],
    "accounts": [],
    "flags": {},
    "multi_instance": False,
    "crosshair_style": "cross",
    "crosshair_color": PINK,
    "crosshair_size": 14,
    "overlay_fps": True,
    "overlay_ping": True,
    "overlay_clock": True,
    "overlay_server": True,
    "accent": PINK,
    "kitty_logo": True,
    "kitty_title": True,
    "overlay_logo": True,
    "github_repo": "ewigweuifguywefw/kitty-client",
    "auto_update": True,
}


def load_config():
    cfg = dict(DEFAULTS)
    try:
        with open(CONFIG_PATH, "r", encoding="utf-8") as f:
            cfg.update(json.load(f))
    except Exception:
        pass
    return cfg


def save_config(cfg):
    try:
        with open(CONFIG_PATH, "w", encoding="utf-8") as f:
            json.dump(cfg, f, indent=2)
    except Exception:
        pass


def roblox_versions():
    local = os.environ.get("LOCALAPPDATA", "")
    roots = []
    if local:
        roots.append(os.path.join(local, "Roblox", "Versions"))
    roots.append(os.path.expanduser("~/AppData/Local/Roblox/Versions"))
    found = []
    for root in roots:
        for exe in glob.glob(os.path.join(root, "*", "RobloxPlayerBeta.exe")):
            found.append(exe)
    found.sort(key=lambda p: os.path.getmtime(p), reverse=True)
    return found


def roblox_logs_dir():
    local = os.environ.get("LOCALAPPDATA", "")
    if local:
        return os.path.join(local, "Roblox", "logs")
    return os.path.expanduser("~/AppData/Local/Roblox/logs")


def open_path(path):
    os.makedirs(path, exist_ok=True)
    if sys.platform.startswith("win"):
        os.startfile(path)
    elif sys.platform == "darwin":
        subprocess.Popen(["open", path])
    else:
        subprocess.Popen(["xdg-open", path])


def font(size, bold=False):
    return ctk.CTkFont(family=FONT, size=size, weight="bold" if bold else "normal")


def build_join_uri(place="", job="", private=""):
    place=(place or "").strip(); job=(job or "").strip(); private=(private or "").strip()
    if private:
        parsed=urllib.parse.urlparse(private); qs=urllib.parse.parse_qs(parsed.query)
        m=re.search(r"/games/(\d+)", parsed.path)
        place=place or (m.group(1) if m else "")
        code=(qs.get("privateServerLinkCode") or qs.get("linkCode") or qs.get("accessCode") or [""])[0]
        if place and code:
            return "roblox://placeId=%s&linkCode=%s"%(place,code), place+" private", place
    if place.isdigit():
        uri="roblox://placeId="+place
        if job: uri+="&gameInstanceId="+urllib.parse.quote(job)
        return uri, place+(" "+job[:8] if job else ""), place
    return None,"",place

def parse_log_text(text):
    ping=fps=None; place=""; job=""
    for m in re.finditer(r"(?:ping|rtt)[^\d]{0,12}(\d+(?:\.\d+)?)\s*ms",text,re.I): ping=float(m.group(1))
    for m in re.finditer(r"(\d+(?:\.\d+)?)\s*fps",text,re.I): fps=float(m.group(1))
    m=list(re.finditer(r"placeId[\"'=:\s]+(\d+)",text))
    if m: place=m[-1].group(1)
    m=list(re.finditer(r"gameInstanceId[\"'=:\s]+([0-9a-fA-F-]{36})",text))
    if m: job=m[-1].group(1)
    return fps,ping,place,job

LOGO_NAMES=("logo","robloxlogo","roblox-logo","wordmark","roblox_wordmark")
def logo_candidates(version_dir):
    out=[]
    for root in ("content","ExtraContent","PlatformContent"):
        base=os.path.join(version_dir,root)
        for dirpath,_d,files in os.walk(base):
            for name in files:
                low=name.lower()
                if low.endswith(".png") and any(k in low.replace(" ","") for k in LOGO_NAMES):
                    out.append(os.path.join(dirpath,name))
    return sorted(out)

def make_kitty_logo(path):
    try:
        with Image.open(path) as im: w,h=im.size
    except Exception:
        w,h=512,128
    w=max(64,min(w,2048)); h=max(24,min(h,512))
    img=Image.new("RGBA",(w,h),(0,0,0,0)); d=ImageDraw.Draw(img)
    text="~$ kitty"
    size=max(16,int(h*0.62))
    try:
        from PIL import ImageFont
        font_obj=ImageFont.truetype("consola.ttf",size)
    except Exception:
        font_obj=None
    bbox=d.textbbox((0,0),text,font=font_obj); tw=bbox[2]-bbox[0]; th=bbox[3]-bbox[1]
    d.text(((w-tw)/2-bbox[0],(h-th)/2-bbox[1]),text,fill=(255,143,171,255),font=font_obj)
    img.save(path)
    return w,h

def apply_logo_mod(version_dir, backup_root):
    done=[]
    for src in logo_candidates(version_dir):
        rel=os.path.relpath(src,version_dir); bak=os.path.join(backup_root,rel)
        if not os.path.exists(bak):
            os.makedirs(os.path.dirname(bak),exist_ok=True); shutil.copy2(src,bak)
        make_kitty_logo(src); done.append(rel)
    return done

def restore_logo_mod(version_dir, backup_root):
    done=[]
    for dirpath,_d,files in os.walk(backup_root):
        for name in files:
            src=os.path.join(dirpath,name); rel=os.path.relpath(src,backup_root)
            dest=os.path.join(version_dir,rel); os.makedirs(os.path.dirname(dest),exist_ok=True)
            shutil.copy2(src,dest); done.append(rel)
    return done

def apply_mods_to(mods_dir, dest_root):
    count=0
    for root,_d,files in os.walk(mods_dir):
        for name in files:
            src=os.path.join(root,name); rel=os.path.relpath(src,mods_dir)
            dest=os.path.join(dest_root,rel); os.makedirs(os.path.dirname(dest),exist_ok=True)
            shutil.copy2(src,dest); count+=1
    return count

def write_flags(targets, flags):
    for target in targets:
        os.makedirs(os.path.dirname(target),exist_ok=True)
        with open(target,"w",encoding="utf-8") as f: json.dump(flags,f,indent=2)
    return len(targets)


def _dpapi(data, protect=True):
    if not sys.platform.startswith("win"):
        return None
    try:
        class Blob(ctypes.Structure):
            _fields_=[("cbData",ctypes.c_uint32),("pbData",ctypes.POINTER(ctypes.c_char))]
        buf=ctypes.create_string_buffer(data,len(data))
        inp=Blob(len(data),ctypes.cast(buf,ctypes.POINTER(ctypes.c_char)))
        out=Blob()
        fn=ctypes.windll.crypt32.CryptProtectData if protect else ctypes.windll.crypt32.CryptUnprotectData
        if not fn(ctypes.byref(inp),None,None,None,None,0,ctypes.byref(out)):
            return None
        res=ctypes.string_at(out.pbData,out.cbData)
        ctypes.windll.kernel32.LocalFree(out.pbData)
        return res
    except Exception:
        return None

def protect_secret(text):
    raw=text.encode()
    enc=_dpapi(raw,True)
    if enc:
        return "dpapi:"+base64.b64encode(enc).decode()
    key=hashlib.sha256((os.path.expanduser("~")+"kitty").encode()).digest()
    x=bytes(b^key[i%len(key)] for i,b in enumerate(raw))
    return "xor:"+base64.b64encode(x).decode()

def unprotect_secret(text):
    try:
        if text.startswith("dpapi:"):
            dec=_dpapi(base64.b64decode(text[6:]),False)
            return dec.decode() if dec else ""
        if text.startswith("xor:"):
            key=hashlib.sha256((os.path.expanduser("~")+"kitty").encode()).digest()
            raw=base64.b64decode(text[4:])
            return bytes(b^key[i%len(key)] for i,b in enumerate(raw)).decode()
    except Exception:
        return ""
    return ""

def clean_cookie(text):
    text=(text or "").strip()
    m=re.search(r"\.ROBLOSECURITY=([^;\s]+)",text)
    if m: text=m.group(1)
    return text.strip().strip('"')

def roblox_req(url, cookie="", method="GET", data=None, extra=None):
    headers={"User-Agent":"Mozilla/5.0","Referer":"https://www.roblox.com/"}
    if cookie: headers["Cookie"]=".ROBLOSECURITY="+cookie
    if extra: headers.update(extra)
    req=urllib.request.Request(url,data=data,headers=headers,method=method)
    return urllib.request.urlopen(req,timeout=12)

def validate_cookie(cookie):
    with roblox_req("https://users.roblox.com/v1/users/authenticated",cookie) as r:
        user=json.load(r)
    uid=user.get("id"); name=user.get("name",""); display=user.get("displayName",name)
    avatar=""
    try:
        with roblox_req("https://thumbnails.roblox.com/v1/users/avatar-headshot?userIds=%s&size=100x100&format=Png&isCircular=false"%uid) as r:
            d=json.load(r).get("data",[])
            if d: avatar=d[0].get("imageUrl","")
    except Exception:
        pass
    return {"id":uid,"username":name,"display":display,"avatar":avatar}

def auth_ticket(cookie):
    csrf=""
    for _ in range(2):
        try:
            with roblox_req("https://auth.roblox.com/v1/authentication-ticket",cookie,"POST",b"", {"x-csrf-token":csrf,"Content-Type":"application/json"}) as r:
                return r.headers.get("rbx-authentication-ticket","")
        except urllib.error.HTTPError as e:
            csrf=e.headers.get("x-csrf-token","") if e.headers else ""
            if not csrf: raise
    return ""

def version_tuple(v):
    return tuple(int(x) for x in re.findall(r"\d+",v or "")[:3]) or (0,)

def github_latest(repo):
    req=urllib.request.Request("https://api.github.com/repos/%s/releases/latest"%repo,
        headers={"User-Agent":"kitty-client","Accept":"application/vnd.github+json"})
    with urllib.request.urlopen(req,timeout=12) as r:
        return json.load(r)

def github_main(repo):
    req=urllib.request.Request("https://raw.githubusercontent.com/%s/main/kitty_client.py"%repo,
        headers={"User-Agent":"kitty-client"})
    with urllib.request.urlopen(req,timeout=12) as r:
        text=r.read().decode("utf-8","ignore")
    m=re.search(r'VERSION\s*=\s*"([^"]+)"',text)
    if not m:
        raise ValueError("no version")
    return m.group(1), "https://github.com/%s/archive/refs/heads/main.zip"%repo


def import_accounts_payload(cfg, payload):
    added = []
    for a in (payload.get("accounts") or []):
        cookie = clean_cookie(a.get("cookie", ""))
        if not cookie:
            continue
        try:
            info = validate_cookie(cookie)
        except Exception:
            continue
        info["cookie"] = protect_secret(cookie)
        cfg["accounts"] = [x for x in cfg.get("accounts", []) if isinstance(x, dict) and x.get("username") != info["username"]]
        cfg["accounts"].insert(0, info)
        added.append(info["username"])
    return added


class KittyClient(ctk.CTk):
    def __init__(self):
        super().__init__()
        ctk.set_appearance_mode("dark")
        self.cfg = load_config()
        self.accent = self.cfg.get("accent", PINK)
        self.title(APP_NAME)
        self.geometry("880x660")
        self.minsize(780, 580)
        self.configure(fg_color=BG)
        self.overlay = None
        self.session_start = None
        self.mutex_handle = None
        self.last_place = ""
        self.last_job = ""
        self.current_tab = "launcher"
        self.primary_widgets = []
        self.accent_text = []
        self.selected_account = ""
        self.avatar_images = {}
        self.pair_code = "%06d" % secrets.randbelow(1000000)
        self.import_server = None
        self.sync_var = None
        accts=[]
        for a in self.cfg.get("accounts",[]):
            accts.append(a if isinstance(a,dict) else {"username":a})
        self.cfg["accounts"]=accts
        self._dots()
        self._build()
        self._hotkey_thread()
        if self.cfg.get("multi_instance"):
            self._set_multi(True)
        self.protocol("WM_DELETE_WINDOW", self._close)
        if self.cfg.get("auto_update",True):
            threading.Thread(target=self._check_update,args=(True,),daemon=True).start()

    def _close(self):
        self._stop_import_server()
        save_config(self.cfg)
        self.destroy()

    def _dots(self):
        img = Image.new("RGB", (1800, 1200), BG)
        draw = ImageDraw.Draw(img)
        for x in range(14, 1800, 27):
            for y in range(14, 1200, 27):
                draw.ellipse([x, y, x + 2, y + 2], fill=DOT)
        self.dot_image = ctk.CTkImage(light_image=img, dark_image=img, size=(1800, 1200))
        label = ctk.CTkLabel(self, image=self.dot_image, text="")
        label.place(x=0, y=0)

    def _label(self, parent, text, size=13, color=TEXT, bold=False):
        return ctk.CTkLabel(parent, text=text, font=font(size, bold),
                            text_color=color, fg_color="transparent", anchor="w")

    def _button(self, parent, text, command, primary=False):
        width = max(84, len(text) * 9 + 40)
        if primary:
            btn = ctk.CTkButton(parent, text=text, command=command, font=font(13, True),
                                fg_color=self.accent, hover_color=PINK_HOVER,
                                text_color="#141014", corner_radius=999, height=38, width=width,
                                border_width=0)
            self.primary_widgets.append(btn)
        else:
            btn = ctk.CTkButton(parent, text=text, command=command, font=font(13),
                                fg_color=INSET, hover_color="#24242a",
                                text_color=TEXT, corner_radius=999, height=38, width=width,
                                border_width=1, border_color=BORDER)
        return btn

    def _entry(self, parent, placeholder=""):
        return ctk.CTkEntry(parent, font=font(13), fg_color=INSET, text_color=TEXT,
                            placeholder_text=placeholder, placeholder_text_color=MUTED,
                            border_width=1, border_color=BORDER, corner_radius=12, height=40)

    def _textbox(self, parent, height=110):
        return ctk.CTkTextbox(parent, font=font(12), fg_color=INSET, text_color=TEXT,
                              border_width=1, border_color=BORDER, corner_radius=12,
                              height=height, scrollbar_button_color=BORDER,
                              scrollbar_button_hover_color=MUTED)

    def _check(self, parent, text, var, command=None):
        box = ctk.CTkCheckBox(parent, text=text, variable=var, command=command,
                              font=font(13), text_color=TEXT, fg_color=self.accent,
                              hover_color=PINK_HOVER, checkmark_color="#141014",
                              border_color=MUTED, border_width=1, corner_radius=6,
                              checkbox_width=20, checkbox_height=20)
        self.primary_widgets.append(box)
        return box

    def _radio(self, parent, text, value, var, command=None):
        btn = ctk.CTkRadioButton(parent, text=text, value=value, variable=var,
                                 command=command, font=font(13), text_color=TEXT,
                                 fg_color=self.accent, hover_color=PINK_HOVER,
                                 border_color=MUTED, border_width_checked=6,
                                 radiobutton_width=20, radiobutton_height=20)
        self.primary_widgets.append(btn)
        return btn

    def _card(self, parent, title):
        outer = ctk.CTkFrame(parent, fg_color=CARD, corner_radius=20,
                             border_width=1, border_color=BORDER)
        outer.pack(fill="x", padx=22, pady=7)
        heart = ctk.CTkLabel(outer, text="♡", font=font(10), text_color=HEART,
                             fg_color="transparent")
        heart.place(x=12, y=5)
        heart2 = ctk.CTkLabel(outer, text="♡", font=font(10), text_color=HEART,
                              fg_color="transparent")
        heart2.place(relx=1.0, rely=1.0, x=-24, y=-24)
        head = ctk.CTkFrame(outer, fg_color="transparent")
        head.pack(fill="x", padx=22, pady=(16, 8))
        marks = self._label(head, "## ", 15, self.accent, True)
        marks.pack(side="left")
        self.accent_text.append(marks)
        self._label(head, title, 15, TEXT, True).pack(side="left")
        body = ctk.CTkFrame(outer, fg_color="transparent")
        body.pack(fill="x", padx=22, pady=(0, 18))
        return body

    def _row(self, parent, pady=0):
        row = ctk.CTkFrame(parent, fg_color="transparent")
        row.pack(fill="x", pady=pady)
        return row

    def _build(self):
        header = ctk.CTkFrame(self, fg_color="transparent")
        header.pack(fill="x", padx=26, pady=(22, 4))
        self._label(header, "~$ kitty", 24, TEXT, True).pack(side="left")
        self.cursor = self._label(header, "█", 22, self.accent, True)
        self.cursor.pack(side="left", padx=(3, 0))
        self.accent_text.append(self.cursor)
        self._label(header, "(=^･ω･^=)", 12, MUTED).pack(side="right", pady=(8, 0))
        self._blink()

        nav = ctk.CTkFrame(self, fg_color="transparent")
        nav.pack(fill="x", padx=26, pady=(12, 8))
        self.tab_buttons = {}
        self.pages = {}
        for name in ("launcher", "overlay", "accounts", "settings"):
            btn = ctk.CTkButton(nav, text=name, font=font(13),
                                command=lambda n=name: self._show(n),
                                fg_color=INSET, hover_color="#24242a", text_color=MUTED,
                                corner_radius=999, height=34, width=104, border_width=1,
                                border_color=BORDER)
            btn.pack(side="left", padx=(0, 8))
            self.tab_buttons[name] = btn
            page = ctk.CTkScrollableFrame(self, fg_color="transparent",
                                          scrollbar_button_color=BORDER, scrollbar_fg_color="transparent",
                                          scrollbar_button_hover_color=MUTED)
            self.pages[name] = page

        self._build_launcher(self.pages["launcher"])
        self._build_overlay(self.pages["overlay"])
        self._build_accounts(self.pages["accounts"])
        self._build_settings(self.pages["settings"])
        self.status = self._label(self, "", 12, MUTED)
        self.status.pack(fill="x", padx=28, pady=(2, 12))
        self._show("launcher")

    def _blink(self):
        try:
            color = self.cursor.cget("text_color")
            self.cursor.configure(text_color=BG if color != BG else self.accent)
            self.after(550, self._blink)
        except Exception:
            pass

    def _show(self, name):
        self.current_tab = name
        for key, page in self.pages.items():
            page.pack_forget()
            self.tab_buttons[key].configure(fg_color=INSET, text_color=MUTED,
                                            font=font(13))
        self.pages[name].pack(fill="both", expand=True, padx=4, pady=(0, 2))
        if name == "accounts" and (self.sync_var is None or self.sync_var.get()):
            self._start_import_server()
        self.tab_buttons[name].configure(fg_color=self.accent, text_color="#141014",
                                         font=font(13, True))

    def _say(self, text):
        self.status.configure(text=text)

    def _build_launcher(self, page):
        body = self._card(page, "launch")
        row = self._row(body)
        self._button(row, "launch roblox", self._launch, True).pack(side="left", padx=(0, 8))
        self._button(row, "clear cache", self._clear_cache).pack(side="left", padx=(0, 8))
        self._button(row, "mods folder", lambda: open_path(MODS_DIR)).pack(side="left", padx=(0, 8))
        self._button(row, "apply mods", self._apply_mods).pack(side="left")
        row = self._row(body, pady=(14, 0))
        self.multi_var = tk.BooleanVar(value=bool(self.cfg.get("multi_instance")))
        self._check(row, "multi-instance", self.multi_var, self._toggle_multi).pack(side="left")

        body = self._card(page, "join")
        for label, attr, ph in (("place id", "place_entry", ""),
                                ("job id", "job_entry", ""),
                                ("private server link", "private_entry", "")):
            row = self._row(body, pady=4)
            lab = self._label(row, label, 13, MUTED)
            lab.configure(width=180)
            lab.pack(side="left", padx=(0, 12))
            entry = self._entry(row, ph)
            entry.pack(side="left", fill="x", expand=True)
            setattr(self, attr, entry)
        row = self._row(body, pady=(10, 0))
        self._button(row, "join", self._join, True).pack(side="left")

        body = self._card(page, "recent")
        self.recent_frame = ctk.CTkFrame(body, fg_color="transparent")
        self.recent_frame.pack(fill="x")
        self._refresh_recent()

        body = self._card(page, "fast flags")
        row = self._row(body)
        for name in ("fps unlocker", "graphics quality", "lighting"):
            self._button(row, name, lambda n=name: self._preset(n)).pack(side="left", padx=(0, 8))
        self.flags_text = self._textbox(body, 120)
        self.flags_text.pack(fill="x", pady=(12, 0))
        self.flags_text.insert("1.0", json.dumps(self.cfg.get("flags", {}), indent=2))
        row = self._row(body, pady=(12, 0))
        self._button(row, "apply flags", self._apply_flags, True).pack(side="left", padx=(0, 8))
        self._button(row, "clear flags", self._clear_flags).pack(side="left")

    def _refresh_recent(self):
        for child in self.recent_frame.winfo_children():
            child.destroy()
        recent = self.cfg.get("recent", [])
        if not recent:
            self._label(self.recent_frame, "-", 13, MUTED).pack(anchor="w")
            return
        for item in recent:
            btn = ctk.CTkButton(self.recent_frame, text=item.get("label", item.get("place", "")),
                                font=font(13), fg_color=INSET, hover_color="#24242a",
                                text_color=TEXT, corner_radius=12, height=36,
                                border_width=1, border_color=BORDER, anchor="w",
                                command=lambda it=item: self._join_recent(it))
            btn.pack(fill="x", pady=3)

    def _launch(self, uri=None):
        if self.cfg.get("kitty_logo",True):
            try: self._apply_logo()
            except Exception: pass
        self._title_watcher()
        self.session_start = time.time()
        versions = roblox_versions()
        try:
            if uri:
                webbrowser.open(uri)
            elif versions:
                subprocess.Popen([versions[0]])
            else:
                webbrowser.open("roblox://")
            self._say("launched ♡")
        except Exception as exc:
            self._say(str(exc))

    def _join(self):
        uri,label,place=build_join_uri(self.place_entry.get(),self.job_entry.get(),self.private_entry.get())
        job=self.job_entry.get().strip()
        if not uri:
            self._say("place id needed"); return
        self.last_place,self.last_job=place,job
        recent=[r for r in self.cfg.get("recent",[]) if r.get("uri")!=uri]
        recent.insert(0,{"label":label,"place":place,"job":job,"uri":uri})
        self.cfg["recent"]=recent[:12]; save_config(self.cfg); self._refresh_recent(); self._launch(uri)

    def _join_recent(self, item):
        self.last_place, self.last_job = item.get("place", ""), item.get("job", "")
        self._launch(item["uri"])

    def _preset(self, name):
        presets = {
            "fps unlocker": {"DFIntTaskSchedulerTargetFps": "9999"},
            "graphics quality": {"DFIntDebugFRMQualityLevelOverride": "21",
                                 "FFlagDebugGraphicsPreferVulkan": "False"},
            "lighting": {"FFlagDebugForceFutureIsBrightPhase3": "True",
                         "FFlagDebugForceFutureIsBrightPhase2": "False"},
        }
        try:
            flags = json.loads(self.flags_text.get("1.0", "end") or "{}")
        except Exception:
            flags = {}
        flags.update(presets[name])
        self.flags_text.delete("1.0", "end")
        self.flags_text.insert("1.0", json.dumps(flags, indent=2))

    def _flag_targets(self):
        targets = []
        for exe in roblox_versions():
            folder = os.path.join(os.path.dirname(exe), "ClientSettings")
            targets.append(os.path.join(folder, "ClientAppSettings.json"))
        return targets

    def _apply_flags(self):
        try:
            flags = json.loads(self.flags_text.get("1.0", "end") or "{}")
            if not isinstance(flags, dict):
                raise ValueError("json object needed")
        except Exception as exc:
            self._say(str(exc))
            return
        self.cfg["flags"] = flags
        save_config(self.cfg)
        targets = self._flag_targets()
        if not targets:
            self._say("roblox install not found")
            return
        write_flags(targets, flags)
        self._say("flags applied ♡")

    def _clear_flags(self):
        self.flags_text.delete("1.0", "end")
        self.flags_text.insert("1.0", "{}")
        self.cfg["flags"] = {}
        save_config(self.cfg)
        for target in self._flag_targets():
            try:
                os.remove(target)
            except Exception:
                pass
        self._say("flags cleared")

    def _clear_cache(self):
        local = os.environ.get("LOCALAPPDATA", "")
        temp = os.environ.get("TEMP", "")
        targets = []
        if local:
            targets += [os.path.join(local, "Roblox", "logs"),
                        os.path.join(local, "Roblox", "Downloads")]
        if temp:
            targets.append(os.path.join(temp, "Roblox"))
        removed = 0
        for target in targets:
            if os.path.isdir(target):
                shutil.rmtree(target, ignore_errors=True)
                removed += 1
        self._say("cache cleared" if removed else "nothing to clear")

    def _apply_mods(self):
        versions = roblox_versions()
        if not versions:
            self._say("roblox install not found")
            return
        count = apply_mods_to(MODS_DIR, os.path.dirname(versions[0]))
        self._say("mods applied: %d" % count)

    def _toggle_multi(self):
        self.cfg["multi_instance"] = bool(self.multi_var.get())
        save_config(self.cfg)
        self._set_multi(self.cfg["multi_instance"])

    def _set_multi(self, on):
        if not sys.platform.startswith("win"):
            return
        try:
            if on and not self.mutex_handle:
                self.mutex_handle = ctypes.windll.kernel32.CreateMutexW(
                    None, False, "ROBLOX_singletonMutex")
                self._say("multi-instance on")
            elif not on and self.mutex_handle:
                ctypes.windll.kernel32.CloseHandle(self.mutex_handle)
                self.mutex_handle = None
                self._say("multi-instance off")
        except Exception as exc:
            self._say(str(exc))

    def _build_overlay(self, page):
        body = self._card(page, "overlay")
        row = self._row(body)
        self._button(row, "toggle overlay", self._toggle_overlay, True).pack(side="left", padx=(0, 12))
        self._label(row, "ctrl+shift+k", 13, MUTED).pack(side="left")
        for key, label in (("overlay_fps", "fps"), ("overlay_ping", "ping"),
                           ("overlay_clock", "clock + session"), ("overlay_server", "server info")):
            var = tk.BooleanVar(value=bool(self.cfg.get(key, True)))
            setattr(self, key + "_var", var)
            self._check(body, label, var, self._save_overlay_opts).pack(anchor="w", pady=(12, 0))

        body = self._card(page, "crosshair")
        row = self._row(body)
        self.style_var = tk.StringVar(value=self.cfg.get("crosshair_style", "cross"))
        for style in ("cross", "dot", "circle", "x"):
            self._radio(row, style, style, self.style_var,
                        self._save_overlay_opts).pack(side="left", padx=(0, 16))
        row = self._row(body, pady=(16, 0))
        self._label(row, "size", 13, MUTED).pack(side="left", padx=(0, 12))
        self.size_var = tk.IntVar(value=int(self.cfg.get("crosshair_size", 14)))
        slider = ctk.CTkSlider(row, from_=4, to=40, variable=self.size_var, width=200,
                               fg_color=INSET, progress_color=self.accent,
                               button_color=self.accent, button_hover_color=PINK_HOVER,
                               command=lambda _v: self._save_overlay_opts())
        slider.pack(side="left")
        self.primary_widgets.append(slider)
        self.size_label = self._label(row, str(self.size_var.get()), 13, TEXT)
        self.size_label.pack(side="left", padx=(12, 20))
        self._button(row, "color", self._pick_crosshair_color).pack(side="left")
        self.color_swatch = ctk.CTkFrame(row, width=26, height=26, corner_radius=8,
                                         fg_color=self.cfg.get("crosshair_color", PINK),
                                         border_width=1, border_color=BORDER)
        self.color_swatch.pack(side="left", padx=(10, 0))
        self.color_swatch.pack_propagate(False)

    def _save_overlay_opts(self):
        self.cfg["crosshair_style"] = self.style_var.get()
        self.cfg["crosshair_size"] = int(self.size_var.get())
        self.size_label.configure(text=str(self.size_var.get()))
        for key in ("overlay_fps", "overlay_ping", "overlay_clock", "overlay_server"):
            self.cfg[key] = bool(getattr(self, key + "_var").get())
        save_config(self.cfg)
        if self.overlay:
            self.overlay.refresh()

    def _pick_crosshair_color(self):
        color = colorchooser.askcolor(color=self.cfg.get("crosshair_color", PINK))[1]
        if color:
            self.cfg["crosshair_color"] = color
            save_config(self.cfg)
            self.color_swatch.configure(fg_color=color)
            if self.overlay:
                self.overlay.refresh()

    def _toggle_overlay(self):
        if self.overlay:
            self.overlay.destroy()
            self.overlay = None
            self._say("overlay off")
        else:
            self.overlay = Overlay(self)
            self._say("overlay on")

    def _hotkey_thread(self):
        if not sys.platform.startswith("win"):
            return

        def watch():
            user32 = ctypes.windll.user32
            was_down = False
            while True:
                down = bool(user32.GetAsyncKeyState(0x11) & 0x8000 and
                            user32.GetAsyncKeyState(0x10) & 0x8000 and
                            user32.GetAsyncKeyState(0x4B) & 0x8000)
                if down and not was_down:
                    self.after(0, self._toggle_overlay)
                was_down = down
                time.sleep(0.05)

        threading.Thread(target=watch, daemon=True).start()

    def _build_accounts(self, page):
        body = self._card(page, "accounts")
        row = self._row(body)
        self._button(row, "log in with browser", self._browser_login, True).pack(side="left", padx=(0, 8))
        self._button(row, "open profile", self._open_profile).pack(side="left")
        row = self._row(body, pady=(12, 0))
        self.cookie_entry = self._entry(row, "paste .ROBLOSECURITY cookie")
        self.cookie_entry.configure(show="•")
        self.cookie_entry.pack(side="left", fill="x", expand=True, padx=(0, 8))
        self._button(row, "add", self._add_cookie).pack(side="left")
        row = self._row(body, pady=(14, 0))
        self._label(row, "zen sync pairing code", 13, MUTED).pack(side="left", padx=(0, 12))
        self._label(row, self.pair_code, 18, self.accent, True).pack(side="left", padx=(0, 14))
        self.sync_var = tk.BooleanVar(value=True)
        self._check(row, "listen", self.sync_var, self._toggle_sync).pack(side="left")
        row = self._row(body, pady=(12, 0))
        self._button(row, "import file", self._import_file).pack(side="left", padx=(0, 8))
        self._button(row, "export file", self._export_file).pack(side="left")
        self.accounts_frame = ctk.CTkFrame(body, fg_color="transparent")
        self.accounts_frame.pack(fill="x", pady=(12, 0))
        self._refresh_accounts()

    def _account_list(self):
        return [a for a in self.cfg.get("accounts",[]) if isinstance(a,dict)]

    def _refresh_accounts(self):
        for child in self.accounts_frame.winfo_children():
            child.destroy()
        accounts = self._account_list()
        if not accounts:
            self._label(self.accounts_frame, "-", 13, MUTED).pack(anchor="w")
            return
        for acct in accounts:
            name=acct.get("username","?")
            active = name == self.selected_account
            row=ctk.CTkFrame(self.accounts_frame,fg_color=self.accent if active else INSET,
                             corner_radius=14,border_width=1,border_color=BORDER)
            row.pack(fill="x",pady=3)
            img=self._avatar_image(acct)
            if img:
                ctk.CTkLabel(row,image=img,text="",fg_color="transparent").pack(side="left",padx=(8,4),pady=6)
            label="%s  @%s"%(acct.get("display",name),name)
            if acct.get("id"): label+="  ·  %s"%acct["id"]
            btn=ctk.CTkButton(row,text=label,font=font(13,active),fg_color="transparent",
                              hover_color=PINK_HOVER if active else "#24242a",
                              text_color="#141014" if active else TEXT,anchor="w",
                              command=lambda n=name: self._select_account(n))
            btn.pack(side="left",fill="x",expand=True,pady=6)
            if acct.get("cookie"):
                self._button(row,"launch",lambda a=acct: self._launch_account(a),True).pack(side="left",padx=4,pady=6)
            self._button(row,"remove",lambda n=name: self._remove_account(n)).pack(side="left",padx=(0,8),pady=6)

    def _avatar_image(self, acct):
        url=acct.get("avatar","")
        if not url: return None
        if url in self.avatar_images: return self.avatar_images[url]
        cache=os.path.join(app_dir(),"avatars"); os.makedirs(cache,exist_ok=True)
        path=os.path.join(cache,"%s.png"%acct.get("id","x"))
        try:
            if not os.path.exists(path):
                with urllib.request.urlopen(url,timeout=8) as r: data=r.read()
                with open(path,"wb") as f: f.write(data)
            img=Image.open(path).convert("RGBA"); img.thumbnail((40,40))
            cimg=ctk.CTkImage(light_image=img,dark_image=img,size=(40,40))
            self.avatar_images[url]=cimg; return cimg
        except Exception:
            return None

    def _select_account(self, name):
        self.selected_account = name
        self._refresh_accounts()

    def _save_account(self, cookie):
        cookie=clean_cookie(cookie)
        if not cookie:
            self._say("cookie needed"); return
        self._say("checking…")
        def work():
            try:
                info=validate_cookie(cookie)
                info["cookie"]=protect_secret(cookie)
                accts=[a for a in self._account_list() if a.get("username")!=info["username"]]
                accts.insert(0,info); self.cfg["accounts"]=accts; save_config(self.cfg)
                self.selected_account=info["username"]
                self.after(0,self._refresh_accounts); self.after(0,lambda: self._say("added @%s ♡"%info["username"]))
            except Exception:
                self.after(0,lambda: self._say("login failed, cookie invalid or expired"))
        threading.Thread(target=work,daemon=True).start()

    def _add_cookie(self):
        cookie=self.cookie_entry.get(); self.cookie_entry.delete(0,"end")
        self._save_account(cookie)

    def _browser_login(self):
        try:
            import webview
        except Exception:
            webbrowser.open("https://www.roblox.com/login")
            self._say("log in, then paste cookie below")
            return
        out=os.path.join(app_dir(),".login-cookie")
        try: os.remove(out)
        except Exception: pass
        code=(
            "import webview,sys\n"
            "w=webview.create_window('kitty login','https://www.roblox.com/login',width=520,height=760)\n"
            "def poll():\n"
            " import time\n"
            " for _ in range(600):\n"
            "  time.sleep(1)\n"
            "  try:\n"
            "   for c in w.get_cookies():\n"
            "    for k,v in c.items():\n"
            "     if k=='.ROBLOSECURITY' and v.value:\n"
            "      open(sys.argv[1],'w').write(v.value); w.destroy(); return\n"
            "  except Exception: pass\n"
            "webview.start(poll)\n"
        )
        exe=sys.executable.replace("pythonw.exe","python.exe")
        subprocess.Popen([exe,"-c",code,out])
        self._say("log in in the window…")
        def watch():
            for _ in range(600):
                time.sleep(1)
                if os.path.exists(out):
                    cookie=open(out).read(); os.remove(out)
                    self.after(0,lambda: self._save_account(cookie)); return
            self.after(0,lambda: self._say("login timed out"))
        threading.Thread(target=watch,daemon=True).start()

    def _toggle_sync(self):
        if self.sync_var.get():
            self._start_import_server()
        else:
            self._stop_import_server()

    def _start_import_server(self):
        if self.import_server:
            return
        client = self
        class Handler(BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass
            def _reply(self, code, obj):
                body = json.dumps(obj).encode()
                self.send_response(code)
                self.send_header("Content-Type", "application/json")
                self.send_header("Access-Control-Allow-Origin", "*")
                self.send_header("Access-Control-Allow-Headers", "content-type, x-kitty-pair")
                self.send_header("Content-Length", str(len(body)))
                self.end_headers()
                self.wfile.write(body)
            def do_OPTIONS(self):
                self._reply(200, {"ok": True})
            def do_POST(self):
                if self.path != "/import":
                    return self._reply(404, {"error": "not found"})
                if not hmac.compare_digest(self.headers.get("x-kitty-pair", ""), client.pair_code):
                    return self._reply(403, {"error": "wrong pairing code"})
                try:
                    length = min(int(self.headers.get("Content-Length", 0)), 2000000)
                    payload = json.loads(self.rfile.read(length) or b"{}")
                except Exception:
                    return self._reply(400, {"error": "bad file"})
                added = import_accounts_payload(client.cfg, payload)
                save_config(client.cfg)
                if added:
                    client.selected_account = added[0]
                client.after(0, client._refresh_accounts)
                client.after(0, lambda: client._say("imported %d account(s) from zen ♡" % len(added)))
                self._reply(200, {"ok": True, "imported": len(added)})
        try:
            self.import_server = ThreadingHTTPServer(("127.0.0.1", 8766), Handler)
            threading.Thread(target=self.import_server.serve_forever, daemon=True).start()
        except Exception:
            self.import_server = None
            self._say("zen sync port busy")

    def _stop_import_server(self):
        if self.import_server:
            try:
                self.import_server.shutdown()
                self.import_server.server_close()
            except Exception:
                pass
            self.import_server = None

    def _import_file(self):
        path = filedialog.askopenfilename(filetypes=[("json", "*.json")])
        if not path:
            return
        def work():
            try:
                with open(path, encoding="utf-8") as f:
                    payload = json.load(f)
                added = import_accounts_payload(self.cfg, payload)
                save_config(self.cfg)
                if added:
                    self.selected_account = added[0]
                self.after(0, self._refresh_accounts)
                self.after(0, lambda: self._say("imported %d account(s) ♡" % len(added)))
            except Exception:
                self.after(0, lambda: self._say("import failed"))
        threading.Thread(target=work, daemon=True).start()

    def _export_file(self):
        accounts = []
        for a in self._account_list():
            cookie = unprotect_secret(a.get("cookie", ""))
            if cookie:
                accounts.append({"id": a.get("id"), "name": a.get("username"), "displayName": a.get("display", a.get("username")), "avatar": a.get("avatar", ""), "cookie": cookie})
        if not accounts:
            self._say("no saved accounts yet"); return
        path = filedialog.asksaveasfilename(defaultextension=".json", initialfile="kitty-accounts.json", filetypes=[("json", "*.json")])
        if not path:
            return
        with open(path, "w", encoding="utf-8") as f:
            json.dump({"kittyAccounts": 1, "accounts": accounts}, f)
        self._say("exported, import it in zen alts")

    def _remove_account(self, name=None):
        name=name or self.selected_account
        self.cfg["accounts"]=[a for a in self._account_list() if a.get("username")!=name]
        if self.selected_account==name: self.selected_account=""
        save_config(self.cfg); self._refresh_accounts()

    def _open_profile(self):
        acct=next((a for a in self._account_list() if a.get("username")==self.selected_account),None)
        if acct and acct.get("id"):
            webbrowser.open("https://www.roblox.com/users/%s/profile"%acct["id"])

    def _launch_account(self, acct):
        cookie=unprotect_secret(acct.get("cookie",""))
        if not cookie:
            self._say("saved login unreadable, log in again"); return
        self._say("launching @%s…"%acct.get("username",""))
        def work():
            try:
                if sys.platform.startswith("win"):
                    try:
                        import winreg
                        for path in (r"Software\ROBLOX Corporation\Environments\roblox-player",
                                     r"Software\Roblox\RobloxStudioBrowser\roblox.com"):
                            try:
                                k=winreg.CreateKey(winreg.HKEY_CURRENT_USER,path)
                                winreg.SetValueEx(k,".ROBLOSECURITY",0,winreg.REG_SZ,cookie)
                                winreg.CloseKey(k)
                            except Exception: pass
                    except Exception: pass
                ticket=auth_ticket(cookie)
                if ticket:
                    uri="roblox-player:1+launchmode:app+gameinfo:%s"%ticket
                    self.after(0,lambda: self._launch(uri))
                else:
                    self.after(0,lambda: self._say("ticket failed, cookie may be expired"))
            except Exception:
                self.after(0,lambda: self._say("launch failed, log in again"))
        threading.Thread(target=work,daemon=True).start()

    def _build_settings(self, page):
        body = self._card(page, "settings")
        row = self._row(body)
        self._label(row, "accent", 13, MUTED).pack(side="left", padx=(0, 12))
        self._button(row, "color", self._pick_accent).pack(side="left")
        self.accent_swatch = ctk.CTkFrame(row, width=26, height=26, corner_radius=8,
                                          fg_color=self.accent, border_width=1,
                                          border_color=BORDER)
        self.accent_swatch.pack(side="left", padx=(10, 0))
        self.accent_swatch.pack_propagate(False)
        row = self._row(body, pady=(16, 0))
        self._label(row, "overlay key", 13, MUTED).pack(side="left", padx=(0, 12))
        self._label(row, "ctrl+shift+k", 13, TEXT).pack(side="left")
        for key,label in (("kitty_logo","kitty logo in roblox"),("kitty_title","kitty window title"),("overlay_logo","kitty logo overlay")):
            var=tk.BooleanVar(value=bool(self.cfg.get(key,True))); setattr(self,key+"_var",var)
            self._check(body,label,var,self._save_logo_opts).pack(anchor="w",pady=(12,0))
        row = self._row(body, pady=(16, 0))
        self._button(row, "apply kitty logo", self._apply_logo, True).pack(side="left",padx=(0,8))
        self._button(row, "restore logo", self._restore_logo).pack(side="left")
        body = self._card(page, "updates")
        row = self._row(body)
        self._label(row, "github repo", 13, MUTED).pack(side="left", padx=(0, 12))
        self.repo_entry = self._entry(row, "owner/repo")
        self.repo_entry.insert(0, self.cfg.get("github_repo","ewigweuifguywefw/kitty-client"))
        self.repo_entry.pack(side="left", fill="x", expand=True, padx=(0, 8))
        self._button(row, "check for updates", lambda: threading.Thread(target=self._check_update,daemon=True).start(), True).pack(side="left")
        row = self._row(body, pady=(12, 0))
        self.auto_update_var=tk.BooleanVar(value=bool(self.cfg.get("auto_update",True)))
        self._check(row,"auto-update",self.auto_update_var,self._save_update_opts).pack(side="left",padx=(0,16))
        self._label(row, "version "+VERSION, 13, MUTED).pack(side="left")
        body = self._card(page, "folders")
        row = self._row(body)
        self._button(row, "config folder", lambda: open_path(app_dir())).pack(side="left", padx=(0, 8))
        self._button(row, "roblox logs", lambda: open_path(roblox_logs_dir())).pack(side="left")

    def _save_logo_opts(self):
        for key in ("kitty_logo","kitty_title","overlay_logo"):
            self.cfg[key]=bool(getattr(self,key+"_var").get())
        save_config(self.cfg)
        if self.overlay: self.overlay.refresh()
    def _backup_root(self):
        return os.path.join(app_dir(),"logo-backup")
    def _apply_logo(self):
        versions=roblox_versions()
        if not versions: self._say("roblox install not found"); return []
        done=apply_logo_mod(os.path.dirname(versions[0]),self._backup_root())
        self._say("kitty logo applied: %d"%len(done) if done else "logo asset not found, overlay covers it")
        return done
    def _restore_logo(self):
        versions=roblox_versions()
        if not versions: self._say("roblox install not found"); return
        done=restore_logo_mod(os.path.dirname(versions[0]),self._backup_root())
        self._say("logo restored: %d"%len(done))
    def _title_watcher(self):
        if not sys.platform.startswith("win") or not self.cfg.get("kitty_title",True): return
        def watch():
            user32=ctypes.windll.user32
            for _ in range(240):
                found=[]
                def cb(hwnd,_l):
                    buf=ctypes.create_unicode_buffer(256)
                    user32.GetWindowTextW(hwnd,buf,256)
                    if buf.value.strip().lower()=="roblox": found.append(hwnd)
                    return True
                user32.EnumWindows(ctypes.WINFUNCTYPE(ctypes.c_bool,ctypes.c_void_p,ctypes.c_void_p)(cb),0)
                for hwnd in found: user32.SetWindowTextW(hwnd,"kitty")
                time.sleep(0.5)
        threading.Thread(target=watch,daemon=True).start()

    def _save_update_opts(self):
        self.cfg["auto_update"]=bool(self.auto_update_var.get())
        self.cfg["github_repo"]=self.repo_entry.get().strip() or "ewigweuifguywefw/kitty-client"
        save_config(self.cfg)

    def _check_update(self, quiet=False):
        repo=(self.cfg.get("github_repo") or "ewigweuifguywefw/kitty-client").strip()
        tag=""; url=""
        try:
            rel=github_latest(repo)
            assets=rel.get("assets",[])
            asset=next((a for a in assets if a.get("name","").endswith(".zip")),None)
            if asset and version_tuple(rel.get("tag_name",""))>version_tuple(VERSION):
                tag=rel.get("tag_name",""); url=asset["browser_download_url"]
        except Exception:
            pass
        if not url:
            try:
                tag,url=github_main(repo)
            except Exception:
                if not quiet: self.after(0,lambda: self._say("update check failed"))
                return
            if version_tuple(tag)<=version_tuple(VERSION):
                if not quiet: self.after(0,lambda: self._say("up to date ♡"))
                return
        self.after(0,lambda: self._say("updating to %s…"%tag))
        try:
            tmp=os.path.join(app_dir(),"update.zip")
            req=urllib.request.Request(url,headers={"User-Agent":"kitty-client"})
            with urllib.request.urlopen(req,timeout=60) as r, open(tmp,"wb") as f:
                shutil.copyfileobj(r,f)
            here=os.path.dirname(os.path.abspath(__file__))
            stage=os.path.join(app_dir(),"update-stage")
            shutil.rmtree(stage,ignore_errors=True); os.makedirs(stage)
            with zipfile.ZipFile(tmp) as z: z.extractall(stage)
            roots=[stage]+[os.path.join(stage,d) for d in os.listdir(stage) if os.path.isdir(os.path.join(stage,d))]
            src=next((r for r in roots if os.path.exists(os.path.join(r,"kitty_client.py"))),stage)
            for root,dirs,files in os.walk(src):
                dirs[:]=[d for d in dirs if not d.startswith(".")]
                for name in files:
                    if name in ("config.json","update.zip") or name.startswith("."): continue
                    sfile=os.path.join(root,name); rel2=os.path.relpath(sfile,src)
                    dest=os.path.join(here,rel2); os.makedirs(os.path.dirname(dest),exist_ok=True)
                    shutil.copy2(sfile,dest)
            def restart():
                bat=os.path.join(here,"kitty-client.bat")
                if os.path.exists(bat): subprocess.Popen(["cmd","/c",bat],cwd=here)
                else: subprocess.Popen([sys.executable,os.path.join(here,"kitty_client.py")],cwd=here)
                self.destroy()
            self.after(0,restart)
        except Exception:
            self.after(0,lambda: self._say("update failed"))


    def _pick_accent(self):
        color = colorchooser.askcolor(color=self.accent)[1]
        if color:
            self.accent = color
            self.cfg["accent"] = color
            save_config(self.cfg)
            self.accent_swatch.configure(fg_color=color)
            for widget in self.primary_widgets:
                try:
                    widget.configure(fg_color=color)
                except Exception:
                    pass
                try:
                    widget.configure(progress_color=color, button_color=color)
                except Exception:
                    pass
            for label in self.accent_text:
                label.configure(text_color=color)
            self._show(self.current_tab)
            self._refresh_accounts()


def latest_log_tail(max_bytes=262144):
    folder = roblox_logs_dir()
    try:
        logs = glob.glob(os.path.join(folder, "*.log"))
        if not logs:
            return ""
        newest = max(logs, key=os.path.getmtime)
        with open(newest, "rb") as f:
            f.seek(0, os.SEEK_END)
            size = f.tell()
            f.seek(max(0, size - max_bytes))
            return f.read().decode("utf-8", "ignore")
    except Exception:
        return ""


def parse_log_stats():
    return parse_log_text(latest_log_tail())

class Overlay(tk.Toplevel):
    def __init__(self, app):
        super().__init__(app)
        self.app = app
        self.attributes("-topmost", True)
        self.overrideredirect(True)
        width = self.winfo_screenwidth()
        height = self.winfo_screenheight()
        self.geometry("%dx%d+0+0" % (width, height))
        self.transparent = "#010203"
        self.configure(bg=self.transparent)
        if sys.platform.startswith("win"):
            try:
                self.attributes("-transparentcolor", self.transparent)
            except Exception:
                pass
            self.after(50, self._click_through)
        else:
            self.attributes("-alpha", 0.85)
        self.canvas = tk.Canvas(self, bg=self.transparent, highlightthickness=0)
        self.canvas.pack(fill="both", expand=True)
        self.frames = 0
        self.frame_start = time.time()
        self.measured_fps = 0
        self.log_stats = (None, None, "", "")
        self.refresh()
        self._tick()
        self._poll_log()

    def _click_through(self):
        try:
            hwnd = ctypes.windll.user32.GetParent(self.winfo_id())
            style = ctypes.windll.user32.GetWindowLongW(hwnd, -20)
            ctypes.windll.user32.SetWindowLongW(hwnd, -20, style | 0x80000 | 0x20)
        except Exception:
            pass

    def refresh(self):
        self.canvas.delete("all")
        cfg = self.app.cfg
        width = self.winfo_screenwidth()
        height = self.winfo_screenheight()
        cx, cy = width // 2, height // 2
        size = int(cfg.get("crosshair_size", 14))
        color = cfg.get("crosshair_color", PINK)
        style = cfg.get("crosshair_style", "cross")
        gap = max(3, size // 3)
        if style == "cross":
            for x1, y1, x2, y2 in ((cx - size, cy, cx - gap, cy), (cx + gap, cy, cx + size, cy),
                                   (cx, cy - size, cx, cy - gap), (cx, cy + gap, cx, cy + size)):
                self.canvas.create_line(x1, y1, x2, y2, fill=color, width=2)
        elif style == "dot":
            r = max(2, size // 4)
            self.canvas.create_oval(cx - r, cy - r, cx + r, cy + r, fill=color, outline="")
        elif style == "circle":
            self.canvas.create_oval(cx - size, cy - size, cx + size, cy + size,
                                    outline=color, width=2)
            self.canvas.create_oval(cx - 1, cy - 1, cx + 1, cy + 1, fill=color, outline="")
        elif style == "x":
            for x1, y1, x2, y2 in ((cx - size, cy - size, cx - gap, cy - gap),
                                   (cx + gap, cy + gap, cx + size, cy + size),
                                   (cx + size, cy - size, cx + gap, cy - gap),
                                   (cx - gap, cy + gap, cx - size, cy + size)):
                self.canvas.create_line(x1, y1, x2, y2, fill=color, width=2)
        if cfg.get("overlay_logo", True):
            self.canvas.create_rectangle(8,8,178,52,fill="#0a0a0c",outline="")
            self.canvas.create_text(20,30,text="~$ kitty",font=(FONT,16,"bold"),fill=cfg.get("accent",PINK),anchor="w")
        self.info_id = self.canvas.create_text(16, 60, text="", font=(FONT, 11),
                                               fill=TEXT, anchor="nw")

    def _poll_log(self):
        def work():
            self.log_stats = parse_log_stats()
        threading.Thread(target=work, daemon=True).start()
        self.after(3000, self._poll_log)

    def _tick(self):
        self.frames += 1
        now = time.time()
        if now - self.frame_start >= 1.0:
            self.measured_fps = round(self.frames / (now - self.frame_start))
            self.frames = 0
            self.frame_start = now
        cfg = self.app.cfg
        log_fps, ping, place, job = self.log_stats
        lines = []
        if cfg.get("overlay_fps", True):
            lines.append("fps %s" % (int(log_fps) if log_fps else self.measured_fps))
        if cfg.get("overlay_ping", True):
            lines.append("ping %s" % (("%dms" % ping) if ping is not None else "-"))
        if cfg.get("overlay_clock", True):
            clock = time.strftime("%H:%M:%S")
            if self.app.session_start:
                elapsed = int(now - self.app.session_start)
                clock += "  %02d:%02d:%02d" % (elapsed // 3600, elapsed % 3600 // 60, elapsed % 60)
            lines.append(clock)
        if cfg.get("overlay_server", True):
            place = place or self.app.last_place
            job = job or self.app.last_job
            if place:
                lines.append("place " + place)
            if job:
                lines.append("job " + job[:13])
        try:
            self.canvas.itemconfigure(self.info_id, text="\n".join(lines))
        except Exception:
            return
        self.after(250, self._tick)


def main():
    app = KittyClient()
    shot_tabs = [a.split("=", 1)[1] for a in sys.argv if a.startswith("--screenshot=")]
    if "--screenshot" in sys.argv or shot_tabs:
        tabs = shot_tabs or ["launcher"]
        here = os.path.dirname(os.path.abspath(__file__))

        def take(index):
            if index >= len(tabs):
                app.destroy()
                return
            app._show(tabs[index])
            app.update_idletasks()

            def grab():
                try:
                    from PIL import ImageGrab
                    x, y = app.winfo_rootx(), app.winfo_rooty()
                    img = ImageGrab.grab(bbox=(x, y, x + app.winfo_width(),
                                               y + app.winfo_height()))
                    name = "kitty-client.png" if tabs[index] == "launcher" \
                        else "kitty-client-%s.png" % tabs[index]
                    img.save(os.path.join(here, name))
                    print(name, img.size)
                except Exception as exc:
                    print("shot failed", exc)
                app.after(150, lambda: take(index + 1))

            app.after(500, grab)

        app.after(600, lambda: take(0))
    app.mainloop()


if __name__ == "__main__":
    main()

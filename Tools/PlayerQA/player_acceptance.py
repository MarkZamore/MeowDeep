"""Exercise an unpacked Windows Player and preserve evidence from that Player's window."""
import argparse
import ctypes as c
from ctypes import wintypes as wt
import difflib
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import subprocess
import sys
import threading
import time
import uuid
import zipfile

from PIL import Image, ImageChops, ImageStat

ROOT = Path(__file__).resolve().parents[2]
WORK = ROOT / "Build" / "Checks" / "PlayerQA"
PROBE = WORK / "WindowProbe.exe"
MENU = ("Создать игру", "Присоединиться к игре", "Играть одному", "Настройки", "Выход")
KEYS = {"esc": 27, "enter": 13, "f10": 121, "down": 40, "up": 38,
        "tab": 9, "shift": 16, "e": 69, "w": 87, "a": 65, "s": 83, "d": 68}

user = c.WinDLL("user32", use_last_error=True)
version = c.WinDLL("version", use_last_error=True)
LONG_PTR = c.c_ssize_t
ULONG_PTR = c.c_size_t
EnumProc = c.WINFUNCTYPE(wt.BOOL, wt.HWND, LONG_PTR)


def signature(dll, name, result, *arguments):
    operation = getattr(dll, name)
    operation.restype = result
    operation.argtypes = arguments
    return operation


enum = signature(user, "EnumWindows", wt.BOOL, EnumProc, LONG_PTR)
owner = signature(user, "GetWindowThreadProcessId", wt.DWORD, wt.HWND, c.POINTER(wt.DWORD))
title_of = signature(user, "GetWindowTextW", c.c_int, wt.HWND, wt.LPWSTR, c.c_int)
class_of = signature(user, "GetClassNameW", c.c_int, wt.HWND, wt.LPWSTR, c.c_int)
visible = signature(user, "IsWindowVisible", wt.BOOL, wt.HWND)
foreground = signature(user, "GetForegroundWindow", wt.HWND)
post = signature(user, "PostMessageW", wt.BOOL, wt.HWND, wt.UINT, wt.WPARAM, LONG_PTR)
scan_code = signature(user, "MapVirtualKeyW", wt.UINT, wt.UINT, wt.UINT)
dpi = signature(user, "SetProcessDpiAwarenessContext", wt.BOOL, wt.HANDLE)
dpi(wt.HANDLE(-4))  # Physical client coordinates.


def process_id(hwnd):
    pid = wt.DWORD()
    owner(hwnd, c.byref(pid))
    return pid.value


def windows_for(pid):
    windows = []

    @EnumProc
    def found(hwnd, _):
        if process_id(hwnd) == pid and visible(hwnd):
            title = c.create_unicode_buffer(500)
            kind = c.create_unicode_buffer(160)
            title_of(hwnd, title, len(title))
            class_of(hwnd, kind, len(kind))
            if kind.value == "UnityWndClass":
                windows.append((int(hwnd), title.value))
        return True

    enum(found, 0)
    return windows


def product_name(filename):
    unused = wt.DWORD()
    get_size = signature(version, "GetFileVersionInfoSizeW", wt.DWORD, wt.LPCWSTR, c.POINTER(wt.DWORD))
    get_data = signature(version, "GetFileVersionInfoW", wt.BOOL, wt.LPCWSTR, wt.DWORD, wt.DWORD, c.c_void_p)
    query = signature(version, "VerQueryValueW", wt.BOOL, c.c_void_p, wt.LPCWSTR, c.POINTER(c.c_void_p), c.POINTER(wt.UINT))
    size = get_size(str(filename), c.byref(unused))
    if not size:
        return ""
    data = c.create_string_buffer(size)
    if not get_data(str(filename), 0, size, data):
        return ""
    ptr, count = c.c_void_p(), wt.UINT()
    if not query(data, r"\VarFileInfo\Translation", c.byref(ptr), c.byref(count)):
        return ""
    values = c.cast(ptr, c.POINTER(wt.WORD))
    lang, cp = values[0], values[1]
    key = rf"\StringFileInfo\{lang:04x}{cp:04x}\ProductName"
    if not query(data, key, c.byref(ptr), c.byref(count)):
        return ""
    return c.wstring_at(ptr, count.value).rstrip("\x00")


class KeyStroke(c.Structure):
    _fields_ = [("vk", wt.WORD), ("scan", wt.WORD), ("flags", wt.DWORD),
                ("time", wt.DWORD), ("tag", ULONG_PTR)]


class MouseStroke(c.Structure):
    _fields_ = [("x", wt.LONG), ("y", wt.LONG), ("data", wt.DWORD),
                ("flags", wt.DWORD), ("time", wt.DWORD), ("tag", ULONG_PTR)]


class InputValue(c.Union):
    _fields_ = [("key", KeyStroke), ("mouse", MouseStroke)]


class Input(c.Structure):
    _fields_ = [("kind", wt.DWORD), ("value", InputValue)]


send = signature(user, "SendInput", wt.UINT, wt.UINT, c.POINTER(Input), c.c_int)


def normal(s):
    return "".join(ch for ch in s.casefold().replace("ё", "е") if ch.isalnum())


def score(needle, haystack):
    expected, seen = normal(needle), normal(haystack)
    if not seen or not expected:
        return 0
    if expected == seen:
        return 1.0
    if expected in seen:
        return .98
    return difflib.SequenceMatcher(None, expected, seen).ratio()


def extract(source, target):
    with zipfile.ZipFile(source) as archive:
        for record in archive.infolist():
            name = PurePosixPath(record.filename)
            if name.is_absolute() or ".." in name.parts or "\\" in record.filename or ":" in record.filename:
                raise ValueError(f"Unexpected ZIP member {record.filename!r}")
        archive.extractall(target)
    player = target / "MeowDeep.exe"
    if not player.is_file():
        raise ValueError("The ZIP must contain MeowDeep.exe at its root.")
    return player


class LastInput(c.Structure):
    _fields_ = [("cbSize", wt.UINT), ("dwTime", wt.DWORD)]


def idle_seconds():
    state = LastInput(c.sizeof(LastInput), 0)
    if not user.GetLastInputInfo(c.byref(state)):
        return 0
    ticks = c.windll.kernel32.GetTickCount() & 0xffffffff
    return ((ticks-state.dwTime) & 0xffffffff)/1000


class EndpointSampler:
    """Save the Windows TCP/UDP rows for the Player only, from process creation."""

    def __init__(self, directory):
        self.path = directory / "endpoints.jsonl"
        self.phase = "startup"
        self.done = threading.Event()
        self.failure = None
        self.thread = None

    def start(self, pid):
        self.thread = threading.Thread(target=self.sample, args=(pid,), daemon=True)
        self.thread.start()

    def sample(self, pid):
        started = time.monotonic()
        try:
            with self.path.open("x", encoding="utf8") as log:
                while not self.done.is_set():
                    phase = self.phase
                    # -q includes bound TCP sockets that are not listening or connected.
                    output = subprocess.check_output(["netstat", "-anoq"], timeout=8,
                                                     creationflags=subprocess.CREATE_NO_WINDOW)
                    rows = []
                    for raw in output.decode("ascii", errors="replace").splitlines():
                        fields = raw.split()
                        if len(fields) >= 4 and fields[0] in ("UDP","TCP") and fields[-1] == str(pid):
                            rows.append(raw.strip())
                    record = {"seconds": round(time.monotonic()-started,3), "pid": pid,
                              "phase": phase, "rows": rows}
                    log.write(json.dumps(record) + "\n")
                    log.flush()
                    self.done.wait(.08)
        except Exception as exc:
            self.failure = exc

    def stop(self):
        self.done.set()
        if self.thread:
            self.thread.join()
        if self.failure:
            raise RuntimeError("Windows endpoint sampling failed") from self.failure


class Session:
    def __init__(self, exe, out, method):
        self.exe = exe
        self.out = out
        self.method = method
        self.report = {"executable": str(exe), "input": method, "checks": {}}
        self.default_data = Path(os.environ["USERPROFILE"])/"AppData/LocalLow/MeowDeep/MeowDeep"
        self.before_default = self.default_snapshot()
        self.cwd = out / "unrelated-working-directory"
        self.cwd.mkdir(exist_ok=True)
        self.process = None
        self.hwnd = None
        self.words = []

    def default_snapshot(self):
        return {str(p.relative_to(self.default_data)):p.stat().st_mtime_ns for p in self.default_data.rglob("*") if p.is_file()}

    def check(self, name, passed, **detail):
        self.report["checks"][name] = {"passed": bool(passed), **detail}
        self.save()
        if not passed:
            raise AssertionError(name + ": " + str(detail))

    def save(self):
        (self.out / "report.json").write_text(json.dumps(self.report, ensure_ascii=False, indent=2), encoding="utf8")

    def start(self, sampler=None):
        # SW_SHOWNOACTIVATE keeps the initial window from taking keyboard focus where supported.
        info = subprocess.STARTUPINFO()
        info.dwFlags = subprocess.STARTF_USESHOWWINDOW
        info.wShowWindow = 4
        self.process = subprocess.Popen([str(self.exe), "-screen-fullscreen", "0", "-screen-width", "1280",
                                        "-screen-height", "720"], cwd=self.cwd, startupinfo=info)
        if sampler:
            sampler.start(self.process.pid)
        self.report.setdefault("launches", []).append({"pid": self.process.pid, "cwd": str(self.cwd)})
        for _ in range(120):
            if self.process.poll() is not None:
                raise RuntimeError(f"Player exited ({self.process.returncode}) before creating its window.")
            windows = windows_for(self.process.pid)
            if windows:
                self.hwnd, title = windows[0]
                self.check("window-product", title == "MeowDeep" and product_name(self.exe) == "MeowDeep",
                           title=title, pe_product=product_name(self.exe), pid=self.process.pid)
                return
            time.sleep(.25)
        raise TimeoutError("UnityWndClass window timeout.")

    def guard(self):
        if not self.hwnd or self.process.poll() is not None or process_id(self.hwnd) != self.process.pid:
            raise RuntimeError("Player HWND or process changed.")

    def send_key(self, vk, down):
        self.guard()
        scan = scan_code(vk, 0)
        extended = vk in (0x25, 0x26, 0x27, 0x28)
        flags = 1 | (scan << 16) | (int(extended) << 24)
        if not down:
            flags |= (1 << 30) | (1 << 31)
        if not post(self.hwnd, 0x100 if down else 0x101, vk, flags):
            raise OSError(c.get_last_error(), "PostMessageW")

    def key(self, key, duration=.09):
        vk = KEYS[key]
        if self.method == "focused":
            self.guard()
            if foreground() != self.hwnd:
                if idle_seconds() >= 15:
                    select = signature(user, "SetForegroundWindow", wt.BOOL, wt.HWND)
                    select(self.hwnd)
                    time.sleep(.12)
                if foreground() != self.hwnd:
                    raise RuntimeError("Test Player is not foreground; no scan code was sent.")
            # For short actions submit both events together. A movement hold is released on focus loss.
            flags = 8 | int(vk in (0x25, 0x26, 0x27, 0x28))
            scan = scan_code(vk, 0)
            strokes = (Input*2)(
                Input(1, InputValue(key=KeyStroke(0, scan, flags, 0, 0))),
                Input(1, InputValue(key=KeyStroke(0, scan, flags|2, 0, 0))))
            if duration <= .15:
                if send(2, strokes, c.sizeof(Input)) != 2:
                    raise OSError(c.get_last_error(), "SendInput")
            else:
                if send(1, c.byref(strokes[0]), c.sizeof(Input)) != 1:
                    raise OSError(c.get_last_error(), "SendInput key down")
                try:
                    deadline = time.monotonic() + duration
                    while time.monotonic() < deadline:
                        if foreground() != self.hwnd:
                            raise RuntimeError("Player lost focus during movement.")
                        time.sleep(.01)
                finally:
                    if send(1, c.byref(strokes[1]), c.sizeof(Input)) != 1:
                        raise OSError(c.get_last_error(), "SendInput key up")
        else:
            self.send_key(vk, True)
            time.sleep(duration)
            self.send_key(vk, False)
        time.sleep(.16)

    def text(self, value):
        self.guard()
        for ch in value:
            if not post(self.hwnd, 0x102, ord(ch), 1):
                raise OSError(c.get_last_error(), "WM_CHAR")
            time.sleep(.012)
        time.sleep(.2)

    def shot(self, name, *, icons=False):
        self.guard()
        command = [str(PROBE), str(self.hwnd), str(self.process.pid), str(self.out), name,
                   "icons" if icons else "capture"]
        if icons:
            command.append(str(self.exe))
        subprocess.run(command, check=True, timeout=18)
        if icons:
            return
        bitmap = self.out / (name + ".bmp")
        with Image.open(bitmap) as image:
            image.convert("RGB").save(self.out / (name + ".png"))
        bitmap.unlink()
        lines = (self.out / (name + ".tsv")).read_text(encoding="utf8").splitlines()
        self.words = []
        for line in lines:
            fields = line.split("\t", 3)
            if len(fields) == 4:
                self.words.append((fields[3], int(float(fields[1])), int(float(fields[2]))))

    def locate(self, label):
        if not self.words:
            return None
        value = max(self.words, key=lambda w: score(label, w[0]))
        return value if score(label, value[0]) >= .77 else None

    def until(self, name, labels, seconds=15):
        end = time.monotonic() + seconds
        while time.monotonic() < end:
            self.shot(name)
            if all(self.locate(text) for text in labels):
                return
            time.sleep(.45)
        raise TimeoutError(f"{name}: expected {labels}, saw {[w[0] for w in self.words]}")

    def click(self, label):
        point = self.locate(label)
        if not point:
            raise AssertionError(f"Visible button missing: {label}")
        self.click_point(*point[1:])

    def click_point(self, x, y):
        self.guard()
        where = x | (y << 16)
        for event, held, delay in ((0x200, 0, .05), (0x201, 1, .09), (0x202, 0, .27)):
            if not post(self.hwnd, event, held, where):
                raise OSError(c.get_last_error(), "targeted mouse message")
            time.sleep(delay)

    def choose(self, label, key_steps=None):
        if self.method == "focused" and foreground() == self.hwnd and key_steps is not None:
            for _ in range(key_steps):
                self.key("down")
            self.key("enter")
        else:
            self.click(label)

    def home(self, index):
        if self.method == "focused" and foreground() == self.hwnd:
            with Image.open(self.out / "menu.png") as img:
                w,h = img.size
                # The selected button has a lighter paper surface than its neighbours.
                levels = [sum(img.getpixel((int(.06*w),int((.329+i*.093)*h)))) for i in range(len(MENU))]
            self.choose(MENU[index], (index - levels.index(max(levels))) % len(MENU))
        else:
            self.click(MENU[index])

    def first_setup(self):
        # The first-run setup follows the name: graphics and sound, the microphone check, the camera sway.
        self.until("first-setup", ("Графика и звук", "Далее"), 20)
        self.click("Далее")
        self.until("microphone-check", ("Проверка микрофона", "Далее"), 10)
        self.click("Далее")
        self.until("camera-sway", ("Покачивание камеры", "Готово"), 10)
        self.click("Готово")

    def menu(self, *, icons=True):
        profile = self.exe.parent / "UserData/settings.json"
        prefs = json.loads(profile.read_text(encoding="utf-8-sig")) if profile.is_file() else {}
        if not prefs.get("nameConfirmed"):
            self.until("first-name", ("Придумайте себе имя :3", "Продолжить"), 60)
            if not prefs.get("playerName"):
                self.text("MeowQA")
            self.click("Продолжить")
            self.first_setup()
            self.until("menu", ("MeowDeep", *MENU), 20)
            prefs = json.loads(profile.read_text(encoding="utf-8-sig"))
            self.check("first-name-saved", prefs.get("nameConfirmed") and bool(prefs.get("playerName")))
        else:
            self.until("menu", ("MeowDeep", *MENU), 60)
        self.check("main-menu-actions", True, labels=[self.locate(x)[0] for x in MENU], title=self.locate("MeowDeep")[0])
        if not icons:
            return
        self.shot("icons", icons=True)
        files = list(self.out.glob("icon-*.bmp"))
        reference = self.out / "icon-file.bmp"
        with Image.open(reference) as image:
            expected = image.convert("RGB").resize((32,32))
        matches = {}
        for path in files:
            with Image.open(path) as image:
                actual = image.convert("RGB").resize((32,32))
                error = sum(ImageStat.Stat(ImageChops.difference(actual, expected)).mean)/3
                matches[path.name] = round(error,2)
                image.save(path.with_suffix(".png"))
        source = ROOT / "Game/Assets/MeowArt/Interface/MeowDeepIcon.png"
        with Image.open(source) as image:
            icon = image.convert("RGBA").resize((32,32), Image.Resampling.LANCZOS)
            art = Image.new("RGBA", icon.size, (0,0,0,255))
            art.alpha_composite(icon)
            asset_error = sum(ImageStat.Stat(ImageChops.difference(expected, art.convert("RGB"))).mean)/3
        if (self.out/"taskbar-icon.bmp").is_file():
            with Image.open(self.out/"taskbar-icon.bmp") as image:
                image.save(self.out/"taskbar-icon.png")
        window_icons = [v for k,v in matches.items() if k != reference.name]
        self.check("window-and-shell-file-icons", bool(window_icons) and min(window_icons) < 35 and asset_error < 42,
                   source_asset=str(source.relative_to(ROOT)), asset_channel_error=round(asset_error,2),
                   mean_channel_error=matches, taskbar_properties=(self.out/"window-icons.txt").read_text(encoding="utf8"))

    def console(self, line, close=False):
        self.text(line)
        self.key("enter")
        if close:
            self.key("f10")

    def solo(self):
        self.home(2)
        self.until("solo-lobby", ("Здоровье",), 14)
        self.key("f10")
        self.until("solo-console", ("Консоль",), 4)
        self.console("role dev")
        self.console("cam record Sample", close=True)
        time.sleep(2)
        self.key("f10")
        self.console("cam record save")
        video = self.exe.parent / "UserData/footage/videos/take-Sample.mp4"
        data = video.read_bytes()
        self.check("player-recording", all(tag in data for tag in (b"avc1", b"moov", b"mdat")),
                   file=str(video), bytes=len(data))
        self.console("net stats")
        self.shot("solo-diagnostics")
        self.key("f10")

    def lobby(self, internet):
        label = "Интернет" if internet else "Локальная сеть / VPN"
        self.home(1)
        self.until("join-mode", (label,))
        self.click(label)
        self.until("catalog", ("Найти лобби", "Обновить список" if internet else "Найти по адресу"))
        self.click("Назад")
        self.until("join-mode", (label, "Назад"))
        self.click("Назад")
        self.until("menu", MENU)
        self.home(0)
        self.until("host-mode", (label,))
        self.click(label)
        self.until("host-form", ("Название лобби", "Пароль", "Создать"))
        self.click("Создать")
        self.until("host-game", ("Здоровье",), 60)
        if internet:
            player_log = self.exe.parent / "UserData/Logs" / f"Player-{self.process.pid}.log"
            log = player_log.read_text(encoding="utf8", errors="replace")
            self.check("fusion-host", "host ready / Photon Fusion Host Mode" in log, log=str(player_log))
        else:
            listing = subprocess.check_output(["netstat", "-anop", "udp"]).decode(errors="replace")
            ports = {int(line.split()[1].rsplit(":", 1)[-1]) for line in listing.splitlines()
                     if len(line.split()) >= 3 and line.split()[-1] == str(self.process.pid)}
            self.check("lan-host", {7770, 7771} <= ports, pid=self.process.pid, udp=sorted(ports))

    def change_setting(self):
        self.home(MENU.index("Настройки"))
        self.until("settings", ("Частота кадров",))
        self.click("Частота кадров")
        if self.method == "posted":
            self.click("Сохранить и вернуться")
        else:
            self.key("esc")
        self.until("menu", MENU)
        prefs = json.loads((self.exe.parent/"UserData/settings.json").read_text(encoding="utf-8-sig"))
        self.check("saved-preference", prefs["showFps"] is True)
        return prefs["installationId"]

    def network_forms_and_profile(self):
        for index, form in ((0, "create"), (1, "catalog")):
            for mode, label in (("lan", "Локальная сеть / VPN"), ("internet", "Интернет")):
                self.home(index)
                self.until("network-mode", (label,))
                self.click(label)
                name = f"{form}-{mode}"
                if form == "create":
                    labels = ("Название лобби", "Пароль", "Создать")
                else:
                    labels = ("Найти лобби", "IPv4 хоста") if mode == "lan" else ("Найти лобби","Обновить список")
                self.until(name, (*labels, "Назад"))
                if mode == "internet":
                    self.check(name + "-no-region-field", not self.locate("Код региона"))
                self.check(name, True, labels=[self.locate(text)[0] for text in labels])
                self.click("Назад")
                self.until("network-mode", (label,"Назад"))
                self.click("Назад")
                self.until("menu", MENU)

        path = self.exe.parent / "UserData/settings.json"
        before = json.loads(path.read_text(encoding="utf-8-sig"))
        self.home(MENU.index("Настройки"))
        self.until("settings", ("Настройки","Графика"))
        profile_tab = self.locate("Профиль")
        if profile_tab:
            self.click_point(*profile_tab[1:])
        else:
            # Windows OCR can omit the text in inactive tabs. The first and fourth tabs are symmetric.
            _, left, top = self.locate("Графика")
            with Image.open(self.out / "settings.png") as screenshot:
                self.click_point(screenshot.width-left, top)
        self.until("profile", ("Сменить имя","Победы"))
        self.click("Сменить имя")
        self.until("rename", ("Имя игрока","Сохранить имя"))
        self.text("2")
        self.click("Сохранить имя")
        self.until("profile-renamed", ("Сменить имя","Победы"))
        renamed = json.loads(path.read_text(encoding="utf-8-sig"))
        self.check("renamed-profile", renamed["playerName"] != before["playerName"] and "2" in renamed["playerName"]
                   and renamed["nameConfirmed"], saved_name=renamed["playerName"])
        self.stop()
        self.start()
        self.menu(icons=False)
        restored = json.loads(path.read_text(encoding="utf-8-sig"))
        self.check("reopened-profile", restored["playerName"] == renamed["playerName"] and restored["nameConfirmed"]
                   and restored["installationId"] == before["installationId"], saved_name=restored["playerName"])

    def endpoints(self):
        managed = self.exe.parent / "MeowDeep_Data/Managed"
        providers = ("FishNet.Runtime", "MetaVoiceChat.Runtime", "Fusion.Runtime", "PhotonVoice.Fusion", "MeowDeep.Photon")
        self.check("two-providers-in-player", all((managed/(module+".dll")).is_file() for module in providers),
                   assemblies=list(providers))
        profile = self.exe.parent / "UserData/settings.json"
        if profile.exists() and json.loads(profile.read_text(encoding="utf-8-sig")).get("nameConfirmed"):
            raise ValueError("Use a fresh Player copy for the first-name endpoint check.")
        sampler = EndpointSampler(self.out)
        try:
            self.start(sampler)
            self.until("first-name", ("Придумайте себе имя :3", "Продолжить"), 60)
            sampler.phase = "first-name"
            time.sleep(1)
            self.text("MeowOfflineQA")
            self.click("Продолжить")
            self.first_setup()
            self.until("menu", ("MeowDeep", *MENU))
            sampler.phase = "menu"
            time.sleep(1)
            self.home(1)
            self.until("transport", ("Локальная сеть / VPN", "Интернет"))
            sampler.phase = "transport-choice"
            time.sleep(1)
            sampler.phase = "opening-catalog"
            self.click("Локальная сеть / VPN")
            self.until("catalog", ("Найти лобби", "IPv4 хоста", "Назад"))
            sampler.phase = "lan-catalog"
            time.sleep(2)
            sampler.phase = "closing-catalog"
            self.click("Назад")
            self.until("cancelled", ("Локальная сеть / VPN", "Интернет"))
            sampler.phase = "cancelled"
            time.sleep(2)
            self.click("Назад")
            self.until("returned-menu", ("MeowDeep", *MENU))
            sampler.phase = "returned-menu"
            time.sleep(1)
            self.home(2)
            self.until("solo", ("Здоровье",), 20)
            sampler.phase = "solo"
            time.sleep(2)
        finally:
            sampler.stop()
        samples = [json.loads(line) for line in sampler.path.read_text(encoding="utf8").splitlines()]
        phases = ("startup","first-name","menu","transport-choice","lan-catalog","cancelled","returned-menu","solo")
        # Keep all stages in the report, including those after an unexpected early socket.
        failures = []
        for phase in phases:
            data = [sample for sample in samples if sample["phase"] == phase]
            rows = sorted({row for sample in data for row in sample["rows"]})
            passed = bool(data) and (any(row.startswith("UDP") for row in rows) if phase=="lan-catalog" else not rows)
            self.report["checks"]["endpoints-"+phase] = {
                "passed": passed, "samples": len(data), "rows": rows, "pid": self.process.pid
            }
            if not passed:
                failures.append(phase)
        self.report["endpoint_trace"] = str(sampler.path)
        self.check("network-only-after-selection", not failures, failed_phases=failures)

    def departure(self):
        # The first cushion faces the door. Cross the central aisle before turning toward the workbench.
        for key, seconds in (("w",1.65),("d",1.72)):
            self.key(key,seconds)
        self.until("aim-at-slot", ("Настроить забег",), 3)
        self.key("e")
        self.until("choose-slot", ("Слот 1",))
        self.choose("Слот 1",0)
        self.until("choose-run", ("Новый забег",))
        self.choose("Новый забег",2)
        self.key("a",1.24)
        self.key("w",.34)
        self.until("ready-to-depart", ("Открыть дверь",), 4)
        self.key("e")
        save_dir = self.exe.parent/"UserData/runs"
        end = time.monotonic()+40
        while time.monotonic()<end:
            for p in save_dir.glob("*.json"):
                record=json.loads(p.read_text(encoding="utf-8-sig"))
                if record.get("floor")==1:
                    self.check("entry-checkpoint", True, path=str(p), floor=1, difficulty=record.get("difficulty"))
                    self.shot("first-floor")
                    return
            time.sleep(.5)
        raise TimeoutError("Floor one checkpoint missing.")

    def stop(self):
        if not self.process or self.process.poll() is not None:
            return
        if self.hwnd and process_id(self.hwnd) == self.process.pid:
            post(self.hwnd,0x10,0,0)
        try:
            self.process.wait(timeout=7)
        except subprocess.TimeoutExpired:
            self.process.terminate()
            self.process.wait(timeout=6)
        self.hwnd = None

    def paths(self):
        base = self.exe.parent/"UserData"
        found = {name:(base/name).exists() for name in ("settings.json","Temp","Logs","Crashes")}
        wrote_default = [n for n,t in self.default_snapshot().items() if t != self.before_default.get(n)]
        self.check("local-player-files", all(found.values()) and not list(self.cwd.iterdir()) and not wrote_default,
                   found=found, changed_default_unity_files=wrote_default)


def main():
    if os.name != "nt":
        raise RuntimeError("Windows Player QA requires Windows.")
    p=argparse.ArgumentParser(description=__doc__)
    src=p.add_mutually_exclusive_group(required=True)
    src.add_argument("--zip",type=Path); src.add_argument("--player",type=Path)
    p.add_argument("--input",choices=("posted","focused"),default="posted",
                   help="posted addresses only the owned window. focused supports movement holds while the Player is foreground.")
    p.add_argument("--output",type=Path)
    p.add_argument("scenario",choices=("menu","profile","endpoints","solo","run","lan","internet","persistence"))
    args=p.parse_args()
    if not PROBE.is_file():
        subprocess.run(["powershell","-NoProfile","-ExecutionPolicy","Bypass","-File",str(Path(__file__).with_name("BuildProbe.ps1"))], check=True)
    out=(args.output or WORK/("run-"+args.scenario+"-"+uuid.uuid4().hex[:8])).resolve()
    out.mkdir(parents=True,exist_ok=False)
    exe=extract(args.zip,out/"unpacked") if args.zip else args.player.resolve(strict=True)
    session=Session(exe,out,args.input)
    if args.zip:
        with args.zip.open("rb") as f: session.report["zip_sha256"]=hashlib.file_digest(f,"sha256").hexdigest()
    print(out,flush=True)
    try:
        if args.scenario=="endpoints":
            session.endpoints()
        else:
            session.start()
            session.menu(icons=args.scenario!="profile")
        if args.scenario=="profile":
            session.network_forms_and_profile()
        elif args.scenario in ("solo","run"):
            session.solo()
            if args.scenario=="run": session.departure()
        elif args.scenario in ("lan","internet"):
            session.lobby(args.scenario=="internet")
        elif args.scenario=="persistence":
            guid=session.change_setting()
            session.stop()
            session.start()
            session.menu()
            session.home(2)
            session.until("restored-fps",("Здоровье","FPS"))
            prefs=json.loads((exe.parent/"UserData/settings.json").read_text(encoding="utf-8-sig"))
            session.check("restart-identity-and-fps",prefs["installationId"]==guid and prefs["showFps"] is True)
        session.paths()
        session.report["result"]="pass"
    except Exception as exc:
        session.report["result"]="fail"
        session.report["error"]=str(exc)
        print(str(exc),file=sys.stderr)
    finally:
        session.stop()
        session.save()
    return int(session.report["result"]!="pass")


if __name__=="__main__":
    raise SystemExit(main())

"""Measure matched graphical Windows Players with a private, password-protected room."""
import argparse
import csv
import ctypes
from datetime import datetime, timezone
import hashlib
import json
import math
import msvcrt
import os
from pathlib import Path
import re
import secrets
import shutil
import statistics
import subprocess
import tempfile
import time

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("player", type=Path)
parser.add_argument("--output", required=True, type=Path)
parser.add_argument("--mode", choices=("solo", "lan", "internet"), required=True)
parser.add_argument("--delay", type=int, default=0, help="Fusion NetworkConditions nominal added delay in ms")
parser.add_argument("--scene", choices=("Lobby","Floor1"), default="Floor1")
parser.add_argument("--cap", type=int, default=120)
parser.add_argument("--region", default="eu")
parser.add_argument("--relay", action="store_true", help="force the Fusion session to use Photon Relay")
a = parser.parse_args()
if a.delay < 0 or (a.delay and a.mode != "internet"):
    parser.error("--delay requires Internet mode and a nonnegative duration")
if a.relay and a.mode != "internet":
    parser.error("--relay requires Internet mode")
if not 1 <= a.cap <= 400:
    parser.error("--cap must be between 1 and 400 FPS for this recorder")
exe = a.player.resolve(strict=True)
dest = a.output.resolve()
dest.mkdir(parents=True, exist_ok=False)
roles = ["solo"] if a.mode == "solo" else ["host", "guest"]
processes = {}
room = "Perf " + secrets.token_hex(6)
password = secrets.token_urlsafe(18)

def wait_for(check, seconds, description):
    end = time.monotonic()+seconds
    while time.monotonic() < end:
        for role, proc in processes.items():
            if proc.poll() is not None:
                raise RuntimeError(f"{role} exited {proc.returncode}")
        if check():
            return
        time.sleep(.2)
    raise TimeoutError(description)

def position_windows():
    api = ctypes.windll.user32
    width = api.GetSystemMetrics(0)
    callback = ctypes.WINFUNCTYPE(ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p)
    by_pid = {p.pid:i for i,p in enumerate(processes.values())}
    @callback
    def locate(hwnd, unused):
        pid = ctypes.c_ulong()
        api.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
        if pid.value in by_pid and api.IsWindowVisible(hwnd):
            x = min(max(0, width-960), by_pid[pid.value]*960)
            api.SetWindowPos(hwnd, None, x, 0, 0, 0, 0x15)
        return True
    api.EnumWindows(locate,0)

def launch(role):
    folder = dest/role
    folder.mkdir()
    install = dest/("install-"+role)
    for src in exe.parent.rglob("*"):
        relative = src.relative_to(exe.parent)
        if not src.is_file() or relative.parts[0] == "UserData": continue
        target = install/relative
        target.parent.mkdir(parents=True, exist_ok=True)
        try: os.link(src,target)
        except OSError: shutil.copy2(src,target)
    (folder/"options.json").write_text(json.dumps(dict(role=role,transport=a.mode,room=room,password=password,
                                                       region=a.region,scene=a.scene,targetFps=a.cap)))
    command = [str(install/exe.name), "-force-d3d11", "-screen-fullscreen","0","-screen-width","960","-screen-height","540",
               "-job-worker-count","2","-meowPerf",str(folder),"-logFile",str(folder/"player.log")]
    if a.delay: command.extend(["-meowFusionDelay",str(a.delay)])
    if a.relay: command.append("-meowFusionRelay")
    processes[role] = subprocess.Popen(command,cwd=install,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)

def percentile(xs,p):
    return sorted(xs)[max(0,math.ceil(p*len(xs))-1)] if xs else None

def observe_processes():
    capture = subprocess.run(["powershell","-NoProfile","-Command",
        "Get-Process Unity,MeowDeep,UnityShaderCompiler -ErrorAction SilentlyContinue | Select-Object Id,ProcessName,CPU,Path | ConvertTo-Json -Compress"],
        capture_output=True,text=True)
    return json.loads(capture.stdout) if capture.stdout.strip() else []

def summarize(folder):
    with (folder/"frames.csv").open(encoding="utf-8-sig") as f: rows=list(csv.DictReader(f))[1:]
    with (folder/"arrivals.csv").open(encoding="utf-8-sig") as f: arrivals=list(csv.DictReader(f))
    frames=[float(r["ms"]) for r in rows]
    rem_motion=[]
    prev=None
    moving_role = "host" if folder.name=="guest" else "guest"
    for r in rows:
        if prev and r["phase"]==moving_role and prev["phase"]==moving_role:
            rem_motion.append(math.hypot(float(r["remoteViewX"])-float(prev["remoteViewX"]),float(r["remoteViewZ"])-float(prev["remoteViewZ"])))
        prev=r
    periods=[1000*(float(b["t"])-float(c["t"])) for c,b in zip(arrivals,arrivals[1:])]
    phase_fps={}
    for phase in ("idle","host","guest","both"):
        dt=[float(r["ms"]) for r in rows if r["phase"]==phase]
        if dt: phase_fps[phase]=round(1000/statistics.mean(dt),2)
    stats = dict(frames=len(rows),fps=round(1000/statistics.mean(frames),2),frameP95Ms=percentile(frames,.95),
                frameP99Ms=percentile(frames,.99),phaseFps=phase_fps,medianRttMs=statistics.median(int(r["rtt"]) for r in rows),
                snapshots=len(arrivals),snapshotP95Ms=percentile(periods,.95),
                snapshotHz=round(1000/statistics.mean(periods),2) if periods else None,
                visibleMovingDistance=round(sum(rem_motion),3),
                stationaryRemoteFrameFraction=round(sum(v<.001 for v in rem_motion)/len(rem_motion),3) if rem_motion else None,
                replays=sum(int(r["replay"]) for r in rows),gcCollections=int(rows[-1]["gc"])-int(rows[0]["gc"]),
                graphics=(folder/"ready.txt").read_text(encoding="utf-8-sig"))
    if folder.name == "host" and "remoteLastInput" in rows[0]:
        changes = [float(b["t"]) for a, b in zip(rows, rows[1:])
                   if int(b["remoteLastInput"]) > int(a["remoteLastInput"])]
        gaps = [1000 * (b - a) for a, b in zip(changes, changes[1:])]
        duration = float(rows[-1]["t"]) - float(rows[0]["t"])
        stats["remoteInputUpdatesHz"] = round(len(changes) / duration, 2)
        stats["remoteInputGapP95Ms"] = percentile(gaps, .95)
    return stats

report = dict(utc=datetime.now(timezone.utc).isoformat(),mode=a.mode,delayMs=a.delay,
              jitterMs=18 if a.delay else 0,lossPercent=1.5 if a.delay else 0,
              region=a.region,scene=a.scene,cap=a.cap,relayRequested=a.relay,display="960x540 windowed D3D11, VSync off",
              player=str(exe),sha256=hashlib.sha256((exe.parent/"MeowDeep_Data/Managed/MeowDeep.dll").read_bytes()).hexdigest())
managed = exe.parent / "MeowDeep_Data/Managed"
report["assemblySha256"] = {file: hashlib.sha256((managed / file).read_bytes()).hexdigest()
                            for file in ("MeowDeep.dll", "MeowDeep.Photon.dll", "Fusion.Runtime.dll")}
lockpath=Path(tempfile.gettempdir())/"MeowDeep-GraphicsPerf.lock"
with lockpath.open("a+b") as gate:
    if gate.tell()==0: gate.write(b"1");gate.flush()
    def lock():
        gate.seek(0)
        try: msvcrt.locking(gate.fileno(),msvcrt.LK_NBLCK,1); return True
        except OSError: return False
    wait_for(lock,600,"graphics measurement slot")
    try:
        for role in roles: launch(role)
        wait_for(lambda: all((dest/role/"ready.txt").exists() for role in roles),150,
                 "players admitted and ready in " + a.scene)
        position_windows()
        report["processesBefore"]=observe_processes()
        tick=621355968000000000+time.time_ns()//100+8*10_000_000
        for role in roles: (dest/role/"go.txt").write_text(str(tick))
        wait_for(lambda: all((dest/role/"done.txt").exists() for role in roles),75,"records")
        report["processesAfter"]=observe_processes()
        report["measurements"]={role:summarize(dest/role) for role in roles}
        if a.mode == "internet":
            log = (dest / "guest/player.log").read_text(encoding="utf-8-sig", errors="replace")
            match = re.search(r"Connected to server as \[Player:\d+\]: ([A-Za-z]+)", log)
            report["connectionType"] = match[1] if match else "unknown"
            observation = dest / "guest/connection.txt"
            if observation.is_file():
                report["runnerConnectionType"] = observation.read_text(encoding="utf-8-sig").strip()
                if report["connectionType"] == "unknown":
                    report["connectionType"] = report["runnerConnectionType"]
            if a.relay and report["connectionType"] != "Relayed":
                raise RuntimeError("Fusion did not confirm a relayed gameplay connection")
        if a.delay:
            for role in roles:
                log = (dest / role / "player.log").read_text(encoding="utf-8-sig", errors="replace")
                if f"Performance probe enabled Fusion delay {a.delay} ms" not in log:
                    raise RuntimeError(f"{role} did not enable the requested Fusion network conditions")
        if a.mode != "solo":
            for role, stats in report["measurements"].items():
                if stats["visibleMovingDistance"] < 1:
                    raise RuntimeError(f"{role} saw less than one metre of movement during the walking phase")
        print(json.dumps(report["measurements"]),flush=True)
    finally:
        for p in processes.values():
            if p.poll() is None: p.terminate()
        for p in processes.values(): p.wait(12)
        for role in roles: (dest/role/"options.json").unlink(missing_ok=True)
        (dest/"summary.json").write_text(json.dumps(report,indent=2),encoding="utf-8")
        gate.seek(0);msvcrt.locking(gate.fileno(),msvcrt.LK_UNLCK,1)

"""Run independent Windows Players over Tugboat loopback and record observed state."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
import math
import msvcrt
import os
from pathlib import Path
import shutil
import socket
import subprocess
import time
import uuid
from cable import find_output, calibration_tone

REPO = Path(__file__).resolve().parents[3]
CHECKS = REPO / "Build/Checks"


def wait(predicate, description, timeout=30):
    limit = time.monotonic() + timeout
    while time.monotonic() < limit:
        result = predicate()
        if result:
            return result
        time.sleep(.14)
    raise TimeoutError(description)


def distance(a, b):
    return math.sqrt(sum((a[k] - b[k]) ** 2 for k in ("x", "y", "z")))


class Player:
    def __init__(self, name, exe, root):
        self.name = name
        self.exe = exe
        self.directory = root / name
        self.directory.mkdir()
        self.seq = 0
        self.observed = {}
        command = [str(exe), "-batchmode", "-nographics", "-job-worker-count", "2",
                   "-meowLanProbe", str(self.directory), name, "-logFile", str(self.directory / "player.log")]
        startup = subprocess.STARTUPINFO()
        startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
        startup.wShowWindow = 0
        self.proc = subprocess.Popen(command, cwd=root, startupinfo=startup, stdout=subprocess.DEVNULL,
                                     stderr=subprocess.DEVNULL, creationflags=subprocess.CREATE_NO_WINDOW)

    def state(self):
        if self.proc.poll() is not None:
            raise RuntimeError(f"{self.name} exited {self.proc.returncode}")
        try:
            self.observed = json.loads((self.directory / "state.json").read_text(encoding="utf-8-sig"))
        except (OSError, ValueError):
            pass  # An atomic replacement can briefly deny a sharing handle on Windows.
        return self.observed

    def until(self, predicate, description, timeout=30):
        def poll():
            state = self.state()
            return state if state and predicate(state) else None
        return wait(poll, f"{self.name}: {description}", timeout)

    def command(self, operation, **fields):
        self.seq += 1
        pending = self.directory / "command.pending"
        pending.write_text(json.dumps(dict(op=operation, seq=self.seq, **fields), ensure_ascii=False), encoding="utf-8")
        pending.replace(self.directory / "command.json")
        result = self.until(lambda s: s["command"] >= self.seq, "acknowledge "+operation)
        if result["error"]:
            raise RuntimeError(f"{self.name}: {operation}: {result['error']}")
        return result

    def menu(self):
        return self.until(lambda s: s["scene"]=="Menu" and not s["cinema"], "main menu", 90)

    def roster(self, count):
        return self.until(lambda s: s["connected"] and s["scene"]=="Lobby" and len(s["crew"])==count and
                          len(s["avatars"])==count, f"{count} lobby members with avatars", 40)

    def close(self):
        if self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(8)
            except subprocess.TimeoutExpired:
                self.proc.kill()


class Acceptance:
    def __init__(self, exe, root, report):
        self.exe, self.root, self.report = exe, root, report
        self.players, self.checks = [], []
        managed=exe.parent/(exe.stem+"_Data")/"Managed/MeowDeep.dll"
        with managed.open("rb") as src:
            build_hash=hashlib.file_digest(src,"sha256").hexdigest()
        history=subprocess.run(["git","tag","--list","prerelease-*","--sort=-version:refname"],
                               cwd=REPO,capture_output=True,text=True).stdout.splitlines()
        self.data = dict(startUtc=datetime.now(timezone.utc).isoformat(),previousTag=history[0] if history else None,
                         scope="first release: LAN admission, match, chat, microphone and disconnect",
                         qaManagedSHA256=build_hash,mode="LAN", transport="FishNet Tugboat IPv4/UDP", address="127.0.0.1:7770",
                         player=str(exe), diagnostics=str(root), checks=self.checks, processes=[])

        stamp=exe.parent.with_name(exe.parent.name+".source.json")
        if stamp.exists():
            self.data["source"]=json.loads(stamp.read_text(encoding="utf-8-sig"))

    def record(self, name, status="passed", **evidence):
        self.checks.append(dict(scenario=name, result=status, **evidence))
        print(status, name, flush=True)
        self.write()

    def write(self):
        target = self.report.with_suffix(".pending")
        target.write_text(json.dumps(self.data, indent=2, ensure_ascii=False)+"\n",encoding="utf-8")
        target.replace(self.report)

    def launch(self, name, separate=True):
        exe = self.exe
        if separate:
            # Each guest has a writable installation. Hard-link only immutable build files.
            destination = self.root / ("install-"+name)
            for source in self.exe.parent.rglob("*"):
                relative = source.relative_to(self.exe.parent)
                if relative.parts[0] == "UserData" or not source.is_file():
                    continue
                target = destination / relative
                target.parent.mkdir(parents=True,exist_ok=True)
                try:
                    os.link(source,target)
                except OSError:
                    shutil.copy2(source,target)
            prefs=destination/"UserData"
            prefs.mkdir(exist_ok=True)
            shutil.copy2(self.exe.parent/"UserData/settings.json",prefs/"settings.json")
            exe=destination/exe.name
        player=Player(name,exe,self.root)
        self.players.append(player)
        self.data["processes"].append(dict(name=name,pid=player.proc.pid,install=str(exe.parent)))
        return player

    def case(self, name, fn):
        try:
            evidence=fn()
            self.record(name,**(evidence or {}))
            return True
        except (AssertionError, RuntimeError, TimeoutError, OSError) as e:
            last={}
            for player in self.players:
                if player.proc.poll() is None:
                    state=player.state()
                    last[player.name]={k:state.get(k) for k in ("scene","phase","busy","connected","status","error","microphone")}
            self.record(name,"failed",reason=str(e) or "assertion failed",lastObserved=last)
            return False

    @staticmethod
    def at(state, id):
        return next(m for m in state["crew"] if m["id"]==id)

    @staticmethod
    def heard(player,text,sender):
        return player.until(lambda s: any(m["text"]==text and m["sender"]==sender for m in s["chat"]), "receive "+text)

    def run(self):
        host=self.launch("Host",False)
        menu=host.menu()
        assert not menu["connected"] and not menu["transport"] and not menu["microphone"],menu
        host.command("solo")
        solo=host.until(lambda s:s["scene"]=="Lobby" and s["solo"],"solo lobby")
        assert not solo["connected"] and not solo["transport"] and not solo["microphone"]
        host.command("say",text="solo-local")
        self.heard(host,"solo-local",solo["id"])
        self.record("menu and solo keep transport and microphone idle; local chat",soloId=solo["id"])
        host.command("leave")
        host.menu()
        host.command("host")
        first=host.roster(1)
        assert first["transport"]=="Tugboat" and first["host"]
        self.record("host opens lobby",pid=host.proc.pid,transport=first["transport"],protocol=first["protocol"])
        guests=[self.launch("Guest"+str(i)) for i in range(1,6)]
        for n,guest in enumerate(guests,2):
            guest.menu()
            guest.command("join")
            guest.roster(n)
            host.roster(n)
        state=host.roster(6)
        team=[host]+guests
        ids={m["name"]:m["id"] for m in state["crew"]}
        pads={m["id"]:m["index"] for m in state["crew"]}
        assert len(set(ids.values()))==6 and set(pads.values())==set(range(6))
        for p in team:
            observed=p.roster(6)
            assert {m["id"]:m["index"] for m in observed["crew"]}==pads
            assert set(observed["avatars"])==set(pads)
        self.record("six independently admitted Players agree on avatars and spawn pads",members=ids,pads=pads)
        extra=self.launch("Seventh")
        extra.menu()

        def refuse(op,reason):
            extra.command(op)
            refused=extra.until(lambda s:not s["busy"] and not s["connected"] and reason in s["status"].lower(),
                                "rejection containing "+reason)
            return {"reason":refused["status"],"hostCount":len(host.state()["crew"])}
        self.case("incompatible protocol refused",lambda:refuse("wrong-protocol","протокол"))
        self.case("seventh participant refused",lambda:refuse("join","заняты"))

        def chat():
            for sender,word in [(host,"host-beacon"),(guests[0],"guest-beacon")]:
                sender.command("say",text=word)
                for member in team:
                    got=self.heard(member,word,ids[sender.name])
                    assert any(m["name"]==sender.name and m["text"]==word for m in got["chat"])
            return {"receivers":6}
        self.case("bidirectional named chat in lobby",chat)

        def movement():
            moving=guests[0]
            id=ids[moving.name]
            before=self.at(host.state(),id)["position"]
            moving.command("move",value=.8)
            changed=host.until(lambda s:distance(self.at(s,id)["position"],before)>.55,"host confirms guest movement")
            other=guests[1].until(lambda s:distance(self.at(s,id)["position"],before)>.45,"third Player sees guest move")
            return {"before":before,"host":self.at(changed,id)["position"],"observer":self.at(other,id)["position"]}
        self.case("guest movement acknowledged by host and another guest",movement)

        old=guests[-1]
        old.command("leave")
        old.menu()
        host.roster(5)
        extra.command("join")
        screen=extra.roster(6)
        replacement=self.at(screen,screen["id"])["index"]
        assert replacement==pads[ids[old.name]]
        extra.command("leave")
        extra.menu()
        host.roster(5)
        old.command("join")
        screen=old.roster(6)
        assert screen["id"]==ids[old.name] and self.at(screen,screen["id"])["index"]==replacement
        self.record("departed pad reused; same process re-enters with stable ID",spawn=replacement,id=screen["id"])

        # The four-Player run exercises two living and two dead recipients.
        for p in guests[3:]:
            p.command("leave");p.menu();p.close()
        host.roster(4)
        survivors=[host,*guests[:3]]
        self.case("LAN voice in lobby",lambda:self.voice(host,guests[0],ids))
        cable=find_output(guests[0].state().get("captureDevice",""))
        if cable is not None:
            def activation():
                guests[0].command("radio",mode=0,value=0)
                guests[0].until(lambda s:not s["speaking"],"silent virtual cable closes voice gate",6)
                with calibration_tone(cable):
                    guests[0].until(lambda s:s["speaking"],"calibrated tone opens voice gate",5)
                guests[0].until(lambda s:not s["speaking"],"virtual cable silence closes voice gate",5)
                guests[0].command("radio",mode=2,value=0)
                return {"source":"379 Hz through VB-CABLE into Unity Microphone; no voice samples stored"}
            self.case("voice activation responds to input level",activation)
        try:
            self.floor_run(host,guests[:3],extra,ids,refuse)
        except (AssertionError, RuntimeError, TimeoutError, OSError) as e:
            self.record("cooperative five-floor route","failed",reason=str(e) or "route assertion failed")

        host.close()
        evidence={}
        for p in survivors[1:]:
            lost=p.until(lambda s:s["scene"]=="Menu" and not s["connected"] and bool(s["message"] or s["status"]),
                         "host loss returns to menu with reason",105)
            evidence[p.name]=lost["message"] or lost["status"]
        self.record("abrupt host process loss",returned=evidence)


    def voice(self,host,guest,ids):
        g=guest.state()
        if not g["microphone"] or not host.state()["microphone"]:
            return {"status":"unverified","reason":"Unity Microphone did not start in these QA Players",
                    "devices":g["microphoneDevices"]}
        id=ids[guest.name]
        try:
            guest.command("radio",mode=2,value=1)
            guest.until(lambda s:s["speaking"],"hold-to-talk")
            observed=host.until(lambda s:any(v["id"]==id and v["spatial"]==1 for v in s["voices"]),"positional radio audio")
            source=next(v for v in observed["voices"] if v["id"]==id)
            assert source["maxDistance"]>source["minDistance"]>0
            assert distance(source["position"],self.at(observed,id)["position"])<1.4
            assert all(v["id"]!=id for v in guest.state()["voices"])
            host.command("volume",target=id,value=0)
            host.until(lambda s:any(v["id"]==id and v["volume"]==0 for v in s["voices"]),"individual mute")
            host.command("volume",target=id,value=.65)
            guest.command("radio",mode=2,value=0)
            guest.until(lambda s:not s["speaking"],"release ends transmit")
            guest.command("radio",mode=1,value=1)
            guest.command("radio",mode=1,value=0)
            guest.until(lambda s:s["speaking"],"toggle mode keeps transmitting after release")
            guest.command("radio",mode=1,value=1);guest.command("radio",mode=1,value=0)
            guest.until(lambda s:not s["speaking"],"second toggle ends transmit")
            return {"capture":"Unity Microphone","reboundKey":"Mouse4","noSelfEchoSource":True,"worldSource":source}
        finally:
            guest.command("radio",mode=2,value=0)

    def floor_run(self,host,guests,extra,ids,refuse):
        one,two,three=guests
        host.command("choose-run")
        host.until(lambda s:s["countdown"]>=0,"countdown started")
        def arrived(p,floor):
            return p.until(lambda s:s["scene"]=="Floor"+str(floor) and not s["movingMap"] and not s["cinema"],
                           f"floor {floor}",60)
        for p in [host,*guests]:
            arrived(p,1)
        self.record("normal 20-second cube countdown brings four Players to Floor1",
                    fixture="host positioned in reach of actual cube; same raycast and interaction")
        self.case("entry denied after start of run",lambda:refuse("join","забег"))
        def replicated_item():
            id=ids[one.name]
            host.command("stance",text="Part",index=1,target=id)
            remote=one.until(lambda s:distance(self.at(s,id)["position"],self.at(host.state(),id)["position"])<.35,
                             "guest receives near-item fixture")
            one.command("align",text="Part",index=1);time.sleep(.35)
            one.command("interact")
            host.until(lambda s:self.at(s,id)["held"]==1,"guest takes brazier")
            two.until(lambda s:self.at(s,id)["held"]==1,"other guest sees new owner")
            one.command("drop")
            dropped=host.until(lambda s:self.at(s,id)["held"]==0 and not s["relics"][0]["owner"],"guest drops brazier")
            return {"sender":id,"position":dropped["relics"][0]["position"],
                    "fixture":"host placed guest near item; actual Input System E and Q used by guest"}
        self.case("guest pickup/drop through host authority",replicated_item)
        host.command("damage",target=ids[two.name]);host.command("damage",target=ids[three.name])
        for p in [host,*guests]:
            p.until(lambda s:self.at(s,ids[two.name])["hp"]==0 and self.at(s,ids[three.name])["hp"]==0,"two spectators")
        two.command("say",text="spectator-only")
        self.heard(three,"spectator-only",ids[two.name])
        one.command("say",text="living-team")
        for p in [host,*guests]:
            self.heard(p,"living-team",ids[one.name])
        for p in [host,one]:
            assert all(m["text"]!="spectator-only" for m in p.state()["chat"])
        self.record("floor chat visibility for two living and two dead Players",deadSender=ids[two.name])
        if two.state()["microphone"] and three.state()["microphone"]:
            def dead_radio():
                two.command("radio",mode=2,value=1)
                found=three.until(lambda s:any(v["id"]==ids[two.name] and v["spatial"]==0 and not v["muted"] for v in s["voices"]),
                                  "dead-to-dead non-positional voice")
                assert not any(v["id"]==ids[two.name] and not v["muted"] for v in host.state()["voices"])
                two.command("radio",mode=2,value=0)
                return {"receivedBy":three.name,"sources":found["voices"]}
            self.case("dead radio isolation",dead_radio)
        for floor in range(1,6):
            for p in [host,*guests]:
                world=arrived(p,floor)
                assert world["enemyMode"],f"{p.name} enemy not synchronized on Floor{floor}"
            if floor==2:
                assert self.at(host.state(),ids[two.name])["hp"]==100
                assert all(m["text"]!="spectator-only" for m in two.state()["chat"])
                self.record("spectators revive at next entry and their hidden chat is removed")
                if two.state()["microphone"]:
                    def revived_radio():
                        try:
                            two.command("radio",mode=2,value=1)
                            observed=three.until(lambda s:any(v["id"]==ids[two.name] and
                                v["spatial"]==1 and not v["muted"] for v in s["voices"]),"formerly dead source is positional")
                            source=next(v for v in observed["voices"] if v["id"]==ids[two.name])
                            assert distance(source["position"],self.at(observed,ids[two.name])["position"])<1.4
                            return {"aliveVoice":source,"scene":observed["scene"]}
                        finally:
                            two.command("radio",mode=2,value=0)
                    self.case("voice follows revived avatar on new floor",revived_radio)
            def use(kind,index=0):
                host.command("use-station",text=kind,index=index)
            if floor<5:
                use("Part",floor); use("HandIn")
            else:
                for part in range(1,6):
                    use("Part",part);use("Socket",part-1)
                use("Key");use("HandIn")
            for p in [host,*guests]:
                p.until(lambda s:s["exitOpen"],"replicated exit unlock")
            host.command("exit-fixture")
        for p in [host,*guests]:
            result=p.roster(4)
            assert result["victory"]>0
        guest_files=[list((p.exe.parent/"UserData/runs").glob("slot-*.json")) for p in guests]
        assert not any(guest_files),"unexpected guest checkpoint"
        slot=json.loads((host.exe.parent/"UserData/runs/slot-1.json").read_text(encoding="utf-8-sig"))
        assert slot["finished"] and slot["floor"]==5
        self.record("cooperative five-floor route and host-only checkpoint",
                    fixture="host positioned near real stations and living party positioned on unlocked D; rules, NavMesh enemy, transitions and saves unmodified",
                    returned=4,slotFloor=slot["floor"],victory=result["victory"])
        old_source=any(v["id"]==ids[two.name] for v in three.state()["voices"])
        if old_source:
            two.command("leave");two.menu();host.roster(3)
            three.until(lambda s:all(v["id"]!=ids[two.name] for v in s["voices"]),"departed voice source removed")
            two.command("join");two.roster(4)
            self.record("departed speaker source removed from other Player",speaker=ids[two.name])


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("player",type=Path)
    args=parser.parse_args()
    exe=args.player.resolve(strict=True)
    CHECKS.mkdir(parents=True,exist_ok=True)
    # Keep large hard-linked installs in TEMP. Separate status paths make every run replayable.
    work=exe.parent.parent/("acceptance-"+uuid.uuid4().hex[:10])
    work.mkdir()
    suite=Acceptance(exe,work,CHECKS/"lan-acceptance.json")
    with (CHECKS/"LanPort.lock").open("a+b") as lock:
        if lock.tell()==0: lock.write(b"1");lock.flush()
        lock.seek(0)
        msvcrt.locking(lock.fileno(),msvcrt.LK_NBLCK,1)
        try:
            with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as sock:
                sock.setsockopt(socket.SOL_SOCKET,socket.SO_EXCLUSIVEADDRUSE,1)
                sock.bind(("0.0.0.0",7770))
            suite.run()
        except Exception as exc:
            suite.record("acceptance runner","failed",reason=repr(exc))
            raise
        finally:
            for p in suite.players: p.close()
            lock.seek(0); msvcrt.locking(lock.fileno(),msvcrt.LK_UNLCK,1)
            suite.data["endUtc"]=datetime.now(timezone.utc).isoformat()
            suite.write()
    if any(c["result"]=="failed" for c in suite.checks):
        raise SystemExit(1)


if __name__=="__main__":
    main()

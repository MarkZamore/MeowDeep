"""Exercise independent Windows Players over Tugboat LAN or Photon Fusion and record their observed state."""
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
    def __init__(self, name, exe, root, suite):
        self.suite = suite
        self.name = name
        self.exe = exe
        self.directory = root / (name + "-" + uuid.uuid4().hex[:6])
        self.directory.mkdir()
        self.seq = 0
        self.observed = {}
        command = [str(exe), "-batchmode", "-nographics", "-job-worker-count", "2",
                   "-meowLanProbe", str(self.directory), name, "-logFile", str(self.directory / "player.log")]
        if suite.mode == "internet":
            command.append("-meowInternetProbe")
        visual_guest = (suite.check_group == "navigation" or suite.check_group.startswith(("barracks", "lift-film"))) and name == "Guest"
        if visual_guest:
            command.remove("-batchmode")
            command.remove("-nographics")
            command.extend(("-screen-fullscreen", "0", "-screen-width", "1280", "-screen-height", "720"))
        startup = subprocess.STARTUPINFO()
        startup.dwFlags |= subprocess.STARTF_USESHOWWINDOW
        startup.wShowWindow = 5 if visual_guest else 0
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
        if operation in ("join", "wrong-protocol"):
            lookup = fields.pop("lookup", "address")
            address = self.suite.lan_ip if self.suite.mode == "lan" and lookup == "address" else ""
            self.command("browse", text=address)
            browsed = self.until(lambda state: any(room["name"] == self.suite.room for room in state["rooms"]),
                                 "find target room in catalog", 60)
            listing = next(room for room in browsed["rooms"] if room["name"] == self.suite.room)
            assert listing["locked"] and listing["capacity"] == 6 and listing["location"] and listing["stage"], listing
            self.suite.last_listing = listing
            if self.suite.mode == "lan" and lookup not in self.suite.lookups:
                self.suite.lookups.add(lookup)
                label = "addressed IPv4 search in Unity Player" if address else "automatic LAN directory in Unity Player"
                self.suite.record(label, requestedAddress=address or None, replyFrom=listing["location"],
                                  room=listing["id"], peerPid=self.proc.pid)
                if not address:
                    self.suite.case("broadcast-only UDP query answered by Windows host",
                                    lambda: self.suite.broadcast_reply(browsed["protocol"]))
            fields["target"] = listing["id"]
            fields.setdefault("secret", self.suite.password)
        if operation == "host":
            fields.update(text=self.suite.room, secret=self.suite.password)
        if operation == "join-known":
            fields.update(listing=self.suite.last_listing, secret=self.suite.password)

        self.seq += 1
        pending = self.directory / "command.pending"
        pending.write_text(json.dumps(dict(op=operation, seq=self.seq, **fields), ensure_ascii=False), encoding="utf-8")
        # The Player's short ReadAllText handle can briefly deny DELETE sharing
        # on Windows. Retry the same rename without issuing a second command.
        deadline = time.monotonic() + 2
        while True:
            try:
                pending.replace(self.directory / "command.json")
                break
            except PermissionError:
                if time.monotonic() >= deadline:
                    raise
                time.sleep(.015)
        result = self.until(lambda s: s["command"] >= self.seq, "acknowledge "+operation)
        if result["error"]:
            raise RuntimeError(f"{self.name}: {operation}: {result['error']}")
        return result

    def menu(self, timeout=90):
        state = self.until(lambda s: s["scene"]=="Menu" and not s["cinema"], "main menu", timeout)
        if not state["nameConfirmed"]:
            assert state["panel"] == "Name", state["panel"]
            state = self.command("name")
            assert state["nameConfirmed"]
        return state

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
    def __init__(self, exe, root, report, mode, checks, full_route, lan_ip):
        self.lookups, self.lan_ip = set(), lan_ip
        self.check_group, self.full_route = checks, full_route
        self.mode = mode
        self.room = "Meow QA " + uuid.uuid4().hex[:10]
        self.password = uuid.uuid4().hex
        self.exe, self.root, self.report = exe, root, report
        self.players, self.checks = [], []
        managed=exe.parent/(exe.stem+"_Data")/"Managed/MeowDeep.dll"
        with managed.open("rb") as src:
            build_hash=hashlib.file_digest(src,"sha256").hexdigest()
        history=subprocess.run(["git","tag","--list","prerelease-*","--sort=-version:refname"],
                               cwd=REPO,capture_output=True,text=True).stdout.splitlines()
        self.data = dict(startUtc=datetime.now(timezone.utc).isoformat(),previousTag=history[0] if history else None,
                         scope=self.check_group, fullRoute=self.full_route,
                         qaManagedSHA256=build_hash,mode=mode, transport="FishNet Tugboat IPv4/UDP" if mode=="lan" else "Photon Fusion Host Mode",
                         location=lan_ip if mode=="lan" else "eu",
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

    def launch(self, name, restart=False, source_exe=None):
        source_exe = source_exe or self.exe
        if not restart:
            # Each guest has a writable installation. Hard-link only immutable build files.
            destination = self.root / ("install-"+name)
            for source in source_exe.parent.rglob("*"):
                relative = source.relative_to(source_exe.parent)
                if relative.parts[0] == "UserData" or not source.is_file():
                    continue
                target = destination / relative
                target.parent.mkdir(parents=True,exist_ok=True)
                try:
                    os.link(source,target)
                except OSError:
                    shutil.copy2(source,target)
        exe=self.root/("install-"+name)/source_exe.name
        player=Player(name,exe,self.root,self)
        self.players.append(player)
        self.data["processes"].append(dict(name=name,pid=player.proc.pid,install=str(exe.parent)))
        return player

    def broadcast_reply(self, protocol):
        # The ordinary browser also probes loopback on a single PC. Send this additional
        # broadcast-only query so its success cannot be attributed to that loopback probe.
        nonce = uuid.uuid4().hex
        prefix = b"MeowDeep:list:3 "
        message = prefix + json.dumps({"protocol":protocol,"nonce":nonce}).encode("utf-8")
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as client:
            client.setsockopt(socket.SOL_SOCKET, socket.SO_BROADCAST, 1)
            client.settimeout(.5)
            for attempt in range(6):
                client.sendto(message, ("255.255.255.255",7771))
                try:
                    payload, endpoint = client.recvfrom(1536)
                except socket.timeout:
                    continue
                if not payload.startswith(prefix):
                    continue
                reply = json.loads(payload[len(prefix):].decode("utf-8"))
                if (reply.get("nonce") == nonce and reply.get("protocol") == protocol and
                        reply.get("response") and reply["room"]["id"] == self.last_listing["id"]):
                    return {"destination":"255.255.255.255:7771","replyFrom":endpoint[0],"room":reply["room"]["id"]}
        raise TimeoutError("no matching answer to the broadcast-only query on this machine")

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

    def lobby(self):
        host, guest = self.launch("Host"), self.launch("Guest")
        host.menu()
        guest.menu()
        host.command("host")
        host.roster(1)
        host.command("use-station", text="Departure")
        host.roster(1)
        host.command("use-station", text="Slots")
        host.until(lambda s: s["panel"] == "Slots", "host opens run settings at the workbench")
        host.command("prepare-run")
        guest.command("join")
        host_state, guest_state = host.roster(2), guest.roster(2)
        guest_id = guest_state["id"]
        self.record("Guest joins the prepared lobby before departure", crew=len(host_state["crew"]))
        host.command("wardrobe-position", target=guest_id)
        guest.until(lambda s: s["panel"] == "Colors", "guest opens the wardrobe")
        guest.command("coat", index=5)
        host.until(lambda s: self.at(s, guest_id)["color"] == 5, "host accepts the guest coat")
        guest.command("close-wardrobe")
        host.command("stance", text="Departure", target=guest_id)
        guest.command("align", text="Departure")
        guest.command("interact")
        guest.roster(2)
        host.command("stance", text="Shop", target=guest_id)
        host.command("use-station", text="Departure")
        for peer in (host, guest):
            state = peer.until(lambda s: s["scene"] == "Floor1" and not s["cinema"], "depart together", 60)
            assert self.at(state, guest_id)["color"] == 5 and state["slot"] == 1
        self.record("Host starts at the door with the guest at the shop", floor=1, slot=1, guestCoat=5)

    def cats(self):
        host, guest = self.launch("Host"), self.launch("Guest")
        host.menu()
        guest.menu()
        host.command("host")
        host.roster(1)
        guest.command("join")
        host_id, guest_id = host.roster(2)["id"], guest.roster(2)["id"]
        for player, identity, index in ((host, host_id, 1), (guest, guest_id, 5)):
            host.command("wardrobe-position", target=identity)
            player.until(lambda s: s["panel"] == "Colors", "open wardrobe")
            player.command("coat", index=index)
            host.until(lambda s: self.at(s, identity)["color"] == index, "apply coat on host")
            player.command("close-wardrobe")

        def coats(state):
            return {cat["id"]: cat["coat"] for cat in state["cats"]}

        expected = {host_id: "M_Cat_Smoke", guest_id: "M_Cat_Siamese"}
        for player in (host, guest):
            player.until(lambda s: coats(s) == expected, "render both selected coats")
        self.record("Both Players render the selected wardrobe materials", coats=expected)
        host.command("choose-run")
        for player in (host, guest):
            player.until(lambda s: s["scene"] == "Floor1" and not s["cinema"] and coats(s) == expected,
                         "retain both coats after departure", 60)
        host.command("knockdown", target=host_id)
        def fell(s):
            pose = self.at(s, host_id).get("ragdollPose") or []
            cat = next(c for c in s["cats"] if c["id"] == host_id)
            return len(pose) == 11 and not cat["controllable"] and distance(cat["hips"], pose[0]["position"]) < .55
        guest.until(fell, "render remote ragdoll at the replicated hips")
        for player in (host, guest):
            player.until(lambda s: self.at(s, host_id)["reaction"] == 0 and
                         next(c for c in s["cats"] if c["id"] == host_id)["controllable"], "recover control")
        self.record("Remote eleven-joint ragdoll and controller recovery", subject=host_id)

    def compatibility(self, other_exe):
        host = self.launch("Host")
        guest = self.launch("Guest")
        other = self.launch("OtherVersion", source_exe=other_exe)
        host_menu, guest_menu, other_menu = (player.menu() for player in (host, guest, other))
        assert host_menu["protocol"] == guest_menu["protocol"] != other_menu["protocol"]
        assert host_menu["version"] == guest_menu["version"]
        for state, exe in ((host_menu, self.exe), (other_menu, other_exe)):
            stamp = exe.parent / (exe.stem + "_Data") / "MeowDeepVersion.txt"
            if stamp.exists():
                tag = stamp.read_text(encoding="utf-8").splitlines()[0]
                assert state["version"] == state["protocol"] == tag, state["version"]

        host.command("host")
        host.roster(1)
        if self.mode == "lan":
            guest.command("wrong-protocol")
            guest.until(lambda s: not s["busy"] and "несовместимая версия игры" in s["status"].lower(),
                        "reject the same build in role dev")
            assert guest.state()["protocol"] == host_menu["protocol"] + "-test"
            self.record("Role dev is isolated", protocol=guest.state()["protocol"])

        guest.command("join")
        host.roster(2)
        guest.roster(2)
        self.record("Matching version joins", version=host_menu["version"], compatibility=host_menu["protocol"])

        other.command("browse", text=self.lan_ip if self.mode == "lan" else "")
        deadline = time.monotonic() + 8
        while time.monotonic() < deadline:
            state = other.state()
            assert not state["status"], state["status"]
            assert not any(room["name"] == self.room for room in state["rooms"]), state["rooms"]
            time.sleep(.2)
        self.record("Other version cannot discover the room", version=other_menu["version"])
        if self.mode == "lan":
            other.command("join-direct", text=self.lan_ip, secret=self.password)
        else:
            other.command("join-known")
        reason = "несовместимая версия игры" if self.mode == "lan" else "gamenotfound"
        refused = other.until(lambda s: not s["busy"] and not s["connected"] and reason in s["status"].lower(),
                              "reject the other version")
        assert not refused["microphone"] and not refused["voices"]
        assert len(host.state()["crew"]) == 2
        self.record("Other version cannot join the room", version=other_menu["version"], reason=refused["status"])

    def navigation(self):
        host, guest = self.launch("Host"), self.launch("Guest")
        for player in (host, guest):
            player.until(lambda state: state["scene"] in ("Intro", "Menu"), "navigation QA startup", 90)
            if player.state()["scene"] == "Intro":
                # The driver uses Escape to close the wardrobe, which also skips the opening slides.
                player.command("close-wardrobe")
        host.menu(160)
        host.command("host")
        host.roster(1)
        guest.menu(160)
        guest.command("join")
        host.roster(2)
        guest_lobby = guest.roster(2)
        self_id = guest_lobby["id"]
        guest.command("navigation")
        time.sleep(.35)
        assert not guest.state()["navigationThought"] and guest.state()["navigationCharge"] == 1
        guest.command("navigation-screenshot", text="navigation-lobby")
        host.command("choose-run")
        for peer in (host, guest):
            peer.until(lambda s: s["scene"] == "Floor1" and not s["movingMap"] and not s["cinema"], "Floor1", 90)
        guest.command("navigation")
        first = guest.until(lambda s: s["navigationThought"] and s["navigationPrints"] > 1, "guest key trail")
        assert "ключ" in first["navigationThought"].lower(), first["navigationThought"]
        assert not host.state()["navigationThought"] and host.state()["navigationCharge"] == 1
        guest.command("align-navigation")
        guest.command("navigation-screenshot", text="navigation-dungeon")
        expected_keys = 1 if first["difficulty"] <= 1 else 3
        host.command("take-navigation-keys", target=self_id)
        guest.until(lambda s: s["keyChests"] == expected_keys and not s["navigationThought"] and s["navigationPrints"] == 0,
                    "guest clears the obtained key goal")
        guest.until(lambda s: s["navigationCharge"] == 1, "guest navigation recharged")
        guest.command("navigation")
        second = guest.until(lambda s: "решётк" in (s["navigationThought"] or "").lower() and s["navigationPrints"] > 1,
                             "guest trail points at the gate")
        self.record("guest-only trail follows replicated key progress", guest=self_id, players=2,
                    initial=first["navigationThought"], afterKeys=second["navigationThought"], screenshots=str(guest.directory))

    def barracks(self, migrate=False, skip=False, disconnect=False):
        host, guest = self.launch("Host"), self.launch("Guest")
        for player in (host, guest):
            opened = player.until(lambda s: s["scene"] in ("Intro", "Menu"), "Barracks QA startup", 90)
            if opened["scene"] == "Intro":
                player.command("close-wardrobe")
        host.menu(160)
        host.command("host")
        host.roster(1)
        guest.menu(160)
        guest.command("join")
        guest_id = guest.roster(2)["id"]
        host_id = host.roster(2)["id"]
        host.command("encounter-checkpoint")
        for player in (host, guest):
            player.until(lambda s: s["scene"] == "Floor5" and not s["movingMap"] and not s["cinema"], "Barracks", 90)
        host.command("barracks-prior-viewing")
        if skip:
            guest.command("barracks-prior-viewing")
        host.command("protect-migration-actors")
        host.command("barracks-leave-lift")
        host.until(lambda s: any(e["deployed"] and len(e.get("ratPositions") or []) == 3
                                 for e in s.get("enemies", [])), "Rat King and his swarm", 60)
        host.command("barracks-approach", target=guest_id)
        locked = guest.until(lambda s: s.get("barracksThought") == "Кажется мне пока сюда рано...", "locked door thought")
        assert locked["barracksDoor"] == 0 and locked["barracksScene"] == 0

        host.command("barracks-ritual")
        guest.until(lambda s: any(r["id"] == 6 and r["active"] for r in s["relics"]), "combined relic appears")
        assert guest.state()["barracksScene"] == 0, "Completing the ritual cannot open the door"
        host.command("barracks-take", target=guest_id)
        opened = guest.until(lambda s: s["barracksScene"] == 1 and s["barracksDoor"] >= .999,
                             "relic pickup opens the door")
        assert not any(e["deployed"] and len(e.get("ratPositions") or []) == 3 for e in opened["enemies"])
        host.command("barracks-approach", target=guest_id)
        first_video = guest.until(lambda s: s["barracksScene"] == 2 and s["barracksVideoFrame"] > 2,
                                  "guest plays the shared video")
        first_host = host.until(lambda s: s["barracksScene"] == 2 and s["barracksWitness"] == guest_id,
                               "host sees the same cutscene start")
        assert first_video["barracksWitness"] == guest_id
        host_position = self.at(first_host, host_id)["position"]
        guest_position = self.at(first_video, guest_id)["position"]
        witness_epoch = first_video["hostEpoch"]
        if disconnect:
            host.until(lambda s: s["barracksCanVote"], "both players can vote")
            host.command("barracks-vote")
            guest.until(lambda s: s["barracksVotes"] == 1, "guest sees one of two votes")
            guest.command("leave")
            final = host.until(lambda s: s["barracksSkipped"] and not s["cinema"], "remaining vote is unanimous")
            assert distance(self.at(final, host_id)["position"], host_position) < .03
            self.record("Barracks vote completes after a guest leaves", players=2, remaining=1)
            return
        if skip:
            guest.until(lambda s: s["barracksCanVote"] and s["barracksVotes"] == 0, "both players can vote")
            guest.command("barracks-vote")
            host.until(lambda s: s["barracksVotes"] == 1 and s["barracksScene"] == 2, "one of two votes")
            guest.until(lambda s: s["barracksVotes"] == 1, "guest sees the recorded vote")
            guest.command("navigation-screenshot", text="barracks-one-vote")
            guest.command("barracks-vote")
            assert guest.state()["barracksVotes"] == 1 and guest.state()["barracksScene"] == 2
            if self.mode == "internet" and migrate:
                time.sleep(12)
        else:
            assert not first_video["barracksCanVote"]
            host.command("barracks-vote")
        if migrate:
            host.proc.kill()
            host.proc.wait(8)
            guest.until(lambda s: s["host"] and s["hostEpoch"] > witness_epoch, "successor continues cutscene", 75)
        else:
            time.sleep(1.5)
            assert distance(self.at(host.state(), host_id)["position"], host_position) < .03
            assert distance(self.at(guest.state(), guest_id)["position"], guest_position) < .03
            if skip:
                host.command("barracks-vote")
        final = guest.until(lambda s: s["barracksScene"] == 3 and not s["cinema"], "cutscene finishes", 48)
        assert final["barracksSkipped"] == skip, final["barracksSkipped"]
        if not skip and not migrate:
            settings = self.root / "install-Guest" / "UserData" / "settings.json"
            wait(lambda: json.loads(settings.read_text(encoding="utf-8")).get("barracksFirstRun") == final["runId"],
                 "guest saved its completed viewing")
        assert self.at(final, guest_id)["position"]["x"] > 40
        assert self.at(final, guest_id)["held"] == 6
        if not migrate:
            assert distance(self.at(final, host_id)["position"], host_position) < .03
        self.record("Barracks cutscene with " + ("host migration" if migrate else "a guest witness"),
                    players=2, witness=guest_id, videoFrame=first_video["barracksVideoFrame"],
                    before=guest_position, after=self.at(final, guest_id)["position"], migrated=migrate, skipped=skip)

    def lift_film(self, floor, vote=False, leave=False, migrate=False):
        host, guest = self.launch("Host"), self.launch("Guest")
        for player in (host, guest):
            opened = player.until(lambda s: s["scene"] in ("Intro", "Menu"), "game startup", 90)
            if opened["scene"] == "Intro":
                player.command("close-wardrobe")
        host.menu(160)
        host.command("host")
        host_id = host.roster(1)["id"]
        guest.menu(160)
        guest.command("join")
        guest_id = guest.roster(2)["id"]
        if vote:
            for player in (host, guest):
                player.command("lift-film-prior-viewing", index=floor)
        host.command("lift-film-checkpoint", index=floor)
        for player in (host, guest):
            player.until(lambda s: s["scene"] == f"Floor{floor}" and not s["cinema"] and not s["movingMap"],
                         f"Floor{floor}", 90)
        host.command("protect-migration-actors")
        host.command("lift-film-start-position", target=guest_id)
        host.until(lambda s: abs(s["liftDoor"]) > .8, "room doorway opens")
        outside = self.at(host.state(), guest_id)["position"]
        guest.command("lift-film-walk")
        host.until(lambda s: distance(self.at(s, guest_id)["position"], outside) > .67,
                   "player crosses without an artifact")
        assert host.state()["barracksScene"] == 0
        host.command("lift-film-start-position", target=guest_id, value=1)
        guest.command("lift-film-walk")
        active = guest.until(lambda s: s["barracksScene"] == 2 and s["barracksVideoFrame"] >= 3,
                             "guest sees the lift film")
        shared = host.until(lambda s: s["barracksScene"] == 2, "host sees the same lift film")
        assert active["barracksWitness"] == guest_id
        assert active["cutscenePhysicsPaused"] and shared["cutscenePhysicsPaused"]
        guest_position, host_position = self.at(active, guest_id)["position"], self.at(shared, host_id)["position"]
        if leave:
            host.until(lambda s: s["barracksCanVote"], "everyone can vote")
            host.command("barracks-vote")
            guest.until(lambda s: s["barracksVotes"] == 1, "one of two votes")
            guest.command("leave")
            final = host.until(lambda s: s["barracksSkipped"] and not s["cinema"], "remaining vote passes")
            assert not final["liftThought"] and not final["cutscenePhysicsPaused"]
            self.record("Lift film vote completes after a guest leaves", players=2, floor=floor)
            return
        if vote:
            guest.until(lambda s: s["barracksCanVote"], "both players can vote")
            guest.command("barracks-vote")
            host.until(lambda s: s["barracksVotes"] == 1 and s["barracksScene"] == 2, "one of two votes")
            guest.until(lambda s: s["barracksVotes"] == 1, "guest sees one vote")
            if migrate:
                host.proc.kill()
                host.proc.wait(8)
                guest.until(lambda s: s["host"] and s["hostEpoch"] > active["hostEpoch"], "guest succeeds host", 75)
            else:
                assert distance(self.at(host.state(), host_id)["position"], host_position) < .05
                host.command("barracks-vote")
        else:
            assert not shared["barracksCanVote"]
            guest.command("barracks-vote")
        line = {1: "Куда он делся?", 3: "Может он спускается в подземелье вместе со мной?"}[floor]
        final = guest.until(lambda s: s["barracksScene"] == 3 and s["liftThought"] == line and not s["cinema"],
                            "only the carrier sees the post-film line", 38)
        assert final["barracksSkipped"] == vote and not final["cutscenePhysicsPaused"]
        assert self.at(final, guest_id)["held"] == floor
        resumed = self.at(final, guest_id)["position"]
        assert distance(resumed, guest_position) < .16, (guest_position, resumed)
        if not migrate:
            assert not host.state()["liftThought"]
            assert distance(self.at(host.state(), host_id)["position"], host_position) < .05
            host.command("lift-film-offer", target=guest_id)
            guest.until(lambda s: s["exitOpen"] and self.at(s, guest_id)["held"] == 0, "can hand in after the film")
        self.record("Lift film, squad pause and personal reaction", floor=floor, players=2, skipped=vote, migrated=migrate)

    def run(self):
        if self.check_group.startswith("lift-film"):
            self.lift_film(1 if self.check_group.endswith(("1", "migration")) else 3,
                           vote=self.check_group not in ("lift-film-1", "lift-film-3"),
                           leave=self.check_group.endswith("leave"), migrate=self.check_group.endswith("migration"))
            return
        if self.check_group.startswith("barracks"):
            self.barracks(migrate=self.check_group.endswith("-migration"), skip="-skip" in self.check_group,
                         disconnect=self.check_group.endswith("-leave"))
            return
        if self.check_group == "navigation":
            self.navigation()
            return
        if self.check_group == "lobby":
            self.lobby()
            return
        if self.check_group == "cats":
            self.cats()
            return
        if self.check_group == "encounters":
            for after_pickup in (False, True):
                self.encounters(after_pickup)
            return
        host=self.launch("Host")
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
        assert ("Tugboat" in first["transport"] if self.mode=="lan" else "Fusion" in first["transport"]) and first["host"]
        self.record("host opens lobby",pid=host.proc.pid,transport=first["transport"],protocol=first["protocol"])
        admission = self.check_group in ("network","admission")
        count = 6 if admission else 4
        guests=[self.launch("Guest"+str(i)) for i in range(1,count)]
        for n,guest in enumerate(guests,2):
            guest.menu()
            if n == 2:
                guest.command("join", secret="incorrect", lookup="broadcast")
                denied = guest.until(lambda st:not st["busy"] and not st["connected"] and bool(st["status"]), "wrong password rejected")
                assert not denied["microphone"] and not denied["voices"]
                assert len(host.state()["crew"]) == 1
                self.record("wrong password denied before world and voice", reason=denied["status"])
            guest.command("join")
            guest.roster(n)
            host.roster(n)
        state=host.roster(count)
        team=[host,*guests]
        ids={m["name"]:m["id"] for m in state["crew"]}
        pads={m["id"]:m["index"] for m in state["crew"]}
        assert len(set(ids.values()))==count and set(pads.values())==set(range(count))
        for p in team:
            observed=p.roster(count)
            assert {m["id"]:m["index"] for m in observed["crew"]}==pads
            assert set(observed["avatars"])==set(pads)
        self.record("independent Players agree on avatars and spawn pads",members=ids,pads=pads)
        extra=self.launch("Visitor")
        extra.menu()
        if admission:
            def refuse(op,reason):
                extra.command(op)
                denied=extra.until(lambda st:not st["busy"] and not st["connected"] and st["status"] and reason in st["status"].lower(),
                                   "room admission rejected")
                assert not denied["microphone"] and not denied["voices"] and len(host.state()["crew"])==6
                return {"reason":denied["status"],"hostCount":6}
            if self.mode == "lan":
                self.case("incompatible protocol refused", lambda: refuse("wrong-protocol","несовместимая версия игры"))
            # Photon removes full rooms from its live list. A previous listing still
            # addresses the actual room, as when six peers join after a list was shown.
            self.case("seventh participant refused", lambda: refuse("join" if self.mode=="lan" else "join-known",
                                                                   "заняты" if self.mode=="lan" else ""))
            if self.check_group=="admission" and not self.full_route:
                return
        # The four-Player run exercises two living and two dead recipients.
        for p in guests[3:]:
            p.command("leave");p.menu();p.close()
        host.roster(4)
        if self.check_group in ("network","voice"):
            self.case("positional voice in lobby",lambda:self.voice(host,guests[0],ids))
        capture = guests[0].state()
        if self.check_group in ("network","voice"):
            device = next((name for name in capture.get("captureDevices",[])
                           if name.casefold().startswith("cable output (vb-audio")),None)
            if device and device != capture.get("captureDevice"):
                guests[0].command("calibration-device",target=device)
                capture=guests[0].until(lambda st:st.get("captureDevice")==device and st["microphone"],
                                        "QA microphone switches to VB-CABLE",15)
        cable=find_output(capture.get("captureDevice","")) if self.check_group in ("network","voice") else None
        if cable is not None:
            def activation():
                guests[0].command("radio",mode=0,value=0)
                guests[0].until(lambda s:not s["speaking"],"silent virtual cable closes voice gate",6)
                with calibration_tone(cable):
                    guests[0].until(lambda s:s["speaking"],"calibrated tone opens voice gate",5)
                    metric = "decodedRms" if self.mode == "internet" else "rms"
                    received = host.until(lambda s:any(v["id"]==ids[guests[0].name] and v.get(metric, 0) > .001
                                                       for v in s["voices"]), "calibration tone at remote speaker", 5)
                    level = next(v[metric] for v in received["voices"] if v["id"]==ids[guests[0].name])
                guests[0].until(lambda s:not s["speaking"],"virtual cable silence closes voice gate",5)
                guests[0].command("radio",mode=2,value=0)
                return {"source":"379 Hz through VB-CABLE into Unity Microphone; no voice samples stored",
                        "receiver":host.name,"measurement":metric,"remoteSpeakerRms":level}
            self.case("voice activation responds to input level",activation)
        if self.full_route:
            self.case("cooperative five-floor route", lambda: self.floor_run(host,guests[:3],extra,ids))
        if self.check_group == "voice":
            self.enter_dungeon(host, guests[:3], extra, ids)
            return
        if self.mode == "lan" and "lanStandby" not in host.state():
            self.record("primary host survives abrupt standby termination while majority is reachable", "unverified",
                        reason="QA build predates reporting of the witnessed standby identity")
        elif self.mode == "lan":
            current = host.until(lambda st:bool(st.get("lanStandby")), "exclusive standby with authenticated witness")
            standby = next(peer for peer in guests[:3] if ids[peer.name]==current["lanStandby"])
            standby_index = guests.index(standby)
            standby.close()
            stable = host.roster(3)
            assert stable["host"] and stable["hostEpoch"] == first["hostEpoch"]
            guests[standby_index] = self.launch(standby.name,restart=True)
            returned = guests[standby_index]
            returned.menu()
            returned.command("join")
            assert returned.roster(4)["id"] == ids[standby.name]
            self.record("primary host survives abrupt standby termination while majority is reachable", standby=ids[standby.name])
        self.case("abrupt host process loss in dungeon", lambda: self.migration(host,guests[:3],ids,extra))


    def encounters(self, after_pickup):
        suffix = "After" if after_pickup else "Before"
        self.room = "Meow QA " + uuid.uuid4().hex[:10]
        host = self.launch("Keeper" + suffix)
        guest = self.launch("Scout" + suffix)
        host.menu()
        guest.menu()
        for attempt in range(3):
            host.command("host")
            result = host.until(lambda s: s["host"] or not s["busy"] and "PhotonCloudTimeout" in s["status"],
                                "open the encounter lobby", 55)
            if result["host"]:
                break
            if attempt == 2:
                raise RuntimeError(result["status"])
        host.roster(1)
        guest.command("join")
        identity = guest.roster(2)["id"]
        host_id = host.roster(2)["id"]
        host.command("encounter-checkpoint")
        host.until(lambda s: s["scene"] == "Floor5" and not s["cinema"], "Barracks arrival", 90)
        host.command("barracks-leave-lift")

        def full(state, count):
            foes = state.get("enemies") or []
            return state["scene"] == "Floor5" and not state["cinema"] and len(foes) == count and all(
                e["deployed"] for e in foes)

        def roster(state):
            return [(e["id"], e["kind"]) for e in state["enemies"]]

        def king(state):
            return next(e for e in state["enemies"] if len(e.get("ratPositions") or []) == 3)

        initial = host.until(lambda s: full(s, 3), "three deployed enemies in Barracks", 90)
        remote = guest.until(lambda s: full(s, 3), "three replicated enemies in Barracks")
        assert roster(initial) == roster(remote)
        host.command("protect-migration-actors")
        mimic = initial["mimicChestIndex"]
        real = 1 if mimic == 0 else 0
        host.command("use-station", text="Chest", index=real)
        host.command("use-station", text="Chest", index=real)
        host.command("use-station", text="Chest", index=mimic)
        opened = (1 << real) | (1 << mimic)
        guest.until(lambda s: s["openedChests"] == opened and
                    all(not e["disguised"] for e in s["enemies"]), "one looted chest and one awakened mimic")
        host.command("incubator-checkpoint")
        armed = guest.until(lambda s: s["incubatorActive"], "team checkpoint replicated")
        balance = self.at(armed, host_id)["coins"]
        host.command("kill-crew")
        guest.until(lambda s: all(actor["hp"] == 0 for actor in s["crew"]), "entire crew down")
        reborn = guest.until(lambda s: s["incubatorActive"] and all(actor["hp"] == 100 for actor in s["crew"]),
                             "entire crew reborn after one payment")
        assert self.at(reborn, host_id)["coins"] == balance
        host.command("protect-migration-actors")
        if after_pickup:
            host.command("place-artifact-in-hands", index=5, target=identity)
            host.command("barracks-leave-lift")
            guest.until(lambda s: full(s, 4) and s["finalArtifactTaken"], "fourth enemy after touching local artifact")
        host.command("touch-rat", target=identity, index=2)
        def has_sighting(state):
            rat_king = king(state)
            return rat_king.get("markedPlayer") == identity or any(scout.get("witness") == identity
                for scout in rat_king.get("ratScouts", []))

        tagged = guest.until(has_sighting, "a scout has the guest's last seen location")
        epoch = tagged["hostEpoch"]
        expected = roster(tagged)
        if self.mode == "internet":
            time.sleep(12)  # Fusion periodically uploads the host migration checkpoint.
        host.close()
        recovered = guest.until(lambda s: s["host"] and s["hostEpoch"] == epoch + 1 and
                                full(s, len(expected)), "surviving Player restores encounter", 95)
        assert roster(recovered) == expected and recovered["openedChests"] == opened
        assert recovered["finalArtifactTaken"] == after_pickup
        assert not any(e["disguised"] for e in recovered["enemies"])
        assert recovered["incubatorActive"]
        if self.mode == "lan":
            assert has_sighting(recovered) or king(recovered).get("victim") == identity
        if after_pickup:
            assert self.at(recovered, identity)["held"] == 5
        else:
            guest.command("damage", target=identity)
            guest.until(lambda s: self.at(s, identity)["hp"] == 0, "promoted host is down")
            guest.until(lambda s: self.at(s, identity)["hp"] == 100 and s["incubatorActive"],
                        "successor still auto-revives at the paid checkpoint")
            guest.command("place-artifact-in-hands", index=5, target=identity)
            guest.command("barracks-leave-lift")
        final = guest.until(lambda s: full(s, 4) and self.at(s, identity)["held"] == 5, "four enemies and the sole carrier")
        assert len(set(kind for _, kind in roster(final))) == 4
        returned = self.launch(host.name, restart=True)
        returned.menu()
        returned.command("join")
        rejoined = returned.until(lambda s: full(s, 4) and s["hostEpoch"] == epoch + 1,
                                  "returning player receives the promoted host's roster", 60)
        assert roster(rejoined) == roster(final) and rejoined["openedChests"] == opened
        assert rejoined["finalArtifactTaken"] and not any(e["disguised"] for e in rejoined["enemies"])
        assert self.at(rejoined, identity)["held"] == 5
        returned.command("leave")
        returned.menu()
        returned.close()
        self.record("Barracks host loss " + ("after" if after_pickup else "before") + " pickup",
                    players=2, roster=expected, successor=identity, beforeEpoch=epoch,
                    afterEpoch=recovered["hostEpoch"], openChestMask=opened, finalRoster=roster(final))
        guest.command("leave")
        guest.menu()
        guest.close()

    def enter_dungeon(self, host, guests, extra, ids):
        host.roster(4)
        host.command("choose-run")
        for peer in [host, *guests]:
            peer.until(lambda st: st["scene"] == "Floor1" and not st["movingMap"] and not st["cinema"], "new run Floor1", 90)
        if self.check_group == "migration":
            host.command("protect-migration-actors")
        extra.command("join")
        watch = extra.until(lambda st: st["scene"]=="Floor1" and self.at(st,st["id"])["hp"]==0, "late guest observes")
        self.record("late join is admitted as spectator", guest=watch["id"])
        if self.check_group in ("network", "voice") or self.mode == "internet":
            listener = guests[2]
            host.command("damage", target=ids[listener.name])
            listener.until(lambda st:self.at(st,ids[listener.name])["hp"] == 0, "second observer")
            self.case("observers use a separate voice channel", lambda: self.observer_voice(host,extra,listener,watch["id"]))
        extra.command("leave")
        extra.menu()

    def observer_voice(self, host, sender, listener, sender_id):
        capture = sender.state()
        if not capture["microphone"]:
            return {"status":"unverified","reason":"no capture device in spectator Player"}
        cable = self.select_cable(sender) if self.mode == "internet" else None
        try:
            sender.command("radio", mode=2, value=1)
            found = listener.until(lambda st:any(v["id"]==sender_id and v["spatial"]==0 and not v["muted"] for v in st["voices"]),
                                   "observer-to-observer audio source")
            if self.mode == "internet":
                if cable is None:
                    return {"status":"unverified","reason":"no virtual cable for checking decoded spectator audio"}
                with calibration_tone(cable):
                    signal = listener.until(lambda st:any(v["id"]==sender_id and v["decodedRms"]>.001
                                                          for v in st["voices"]), "observer decodes the calibration tone", 6)
                    heard = next(v["decodedRms"] for v in signal["voices"] if v["id"]==sender_id)
                    for _ in range(3):
                        opposite = [v for v in host.state()["voices"] if v["id"]==sender_id]
                        assert all(v["muted"] and v["decodedRms"] <= .001 for v in opposite), opposite
                        time.sleep(.15)
                return {"receiver":listener.name,"remoteDecodedRms":heard,"liveReceiver":host.name,
                        "oppositeChannelMaxRms":max((v["decodedRms"] for v in opposite),default=0)}
            assert all(v["id"]!=sender_id for v in host.state()["voices"])
            return {"receiver":listener.name,"scene":found["scene"],"liveReceiver":host.name}
        finally:
            sender.command("radio", mode=2, value=0)

    @staticmethod
    def select_cable(sender):
        capture = sender.state()
        device = next((name for name in capture["captureDevices"] if name.casefold().startswith("cable output (vb-audio")),None)
        if device and device != capture["captureDevice"]:
            sender.command("calibration-device",target=device)
            sender.until(lambda st:st["captureDevice"]==device and st["microphone"], "virtual cable selected", 15)
        return find_output(device or "")

    @staticmethod
    def slot_hashes(player):
        return [hashlib.sha256((player.exe.parent/"UserData/runs"/f"slot-{slot}.json").read_bytes()).hexdigest()
                for slot in (1,2,3)]

    def migration(self, host, guests, ids, extra):
        original_slots = {}
        for guest in guests:
            guest.command("fill-personal-run-slots")
            original_slots[guest.name] = self.slot_hashes(guest)
            assert len(set(original_slots[guest.name])) == 3
        self.enter_dungeon(host, guests, extra, ids)
        for index in (0, 1):
            host.command("use-station", text="KeyChest", index=index)
        host.command("use-station", text="Gate", index=0)
        if not host.state()["openDoors"] & 1:
            host.command("use-station", text="Door", index=0)
        def floor_progress(st):
            return st["keyChests"] == 3 and st["gateOpen"] and st["openDoors"] & 1
        for peer in guests:
            peer.until(floor_progress, "guests see both keys, unlocked gate and open door")
        inventory_player = guests[0]
        inventory_id = ids[inventory_player.name]
        inventory = ["QA battery", "QA lamp"]
        for item in inventory:
            host.command("put-in-quick-slot", target=inventory_id, text=item)
        def has_inventory(st):
            member = next((m for m in st["crew"] if m["id"]==inventory_id),None)
            return member is not None and member.get("quickSlots",[])[:2] == inventory
        def selected(st):
            return has_inventory(st) and self.at(st,inventory_id)["selectedSlot"] == 2
        inventory_player.until(has_inventory, "two inventory items replicated")
        inventory_player.command("select-second-slot")
        host.until(selected, "authority applies actual Digit2 input")
        inventory_player.command("leave")
        inventory_player.menu()
        inventory_player.close()
        host.until(lambda st:all(m["id"]!=inventory_id for m in st["crew"]), "guest disconnected")
        guests[0] = self.launch(inventory_player.name,restart=True)
        guests[0].menu()
        guests[0].command("join")
        guests[0].until(lambda st: st["connected"] and st["id"]==inventory_id and selected(st),
                        "restarted guest restores quick slots and selection on the same run")
        self.record("two quick-slot items and selected key restored after guest restart",guest=inventory_id,selected=2)
        carrier = guests[1]
        carrier_id = ids[carrier.name]
        # This check concerns handover. Establish one real authoritative owner through
        # normal station interaction without depending on mouse timing across two Players.
        host.command("place-artifact-in-hands", index=1, target=carrier_id)
        for peer in [host, *guests]:
            state = peer.until(lambda st: self.at(st,carrier_id)["held"] == 1, "artifact owner replicated")
        run_id, epoch = state["runId"], state["hostEpoch"]
        # Ensure the Fusion cloud has time to receive its periodic migration checkpoint.
        if self.mode == "internet":
            time.sleep(12)
        timers = {}
        if self.check_group == "migration":
            for peer in [host, *guests]:
                live = peer.until(lambda st:self.at(st,carrier_id)["held"]==1 and self.at(st,carrier_id)["hp"]>0
                                  and self.at(st,carrier_id)["biteProtection"]>0,"live carrier immediately before host loss")
                timers[peer.name] = self.at(live,carrier_id)["biteProtection"]
        host.close()
        for peer in guests:
            peer.until(lambda st: st["connected"] and st["hostEpoch"] == epoch+1 and st["runId"]==run_id and
                       st["scene"]=="Floor1" and len(st["crew"])==3, "authority transferred without resetting run", 95)
        authorities = [peer for peer in guests if peer.state()["host"]]
        assert len(authorities) == 1
        authority = authorities[0]
        state = authority.state()
        assert floor_progress(state)
        assert self.at(state,carrier_id)["held"]==1
        if timers:
            timer = self.at(state,carrier_id)["biteProtection"]
            assert 0 < timer <= max(timers.values()) + 1, (timer, timers)
            self.record("living carrier retains active combat timer after host loss",before=timers,after=timer,
                        ai=state["enemyMode"], carrier=carrier_id)
        assert sum(relic["owner"]==carrier_id for relic in state["relics"])==1
        assert state["enemyMode"] and state["enemyMode"] != "Off"
        sender = next(peer for peer in guests if self.at(state,ids[peer.name])["hp"] > 0)
        sender.command("say",text="after-handoff")
        for peer in guests:
            self.heard(peer,"after-handoff",ids[sender.name])
        restarted = self.launch(host.name,restart=True)
        restored_menu = restarted.menu()
        assert restored_menu["nameConfirmed"]
        restarted.command("join")
        restored = restarted.until(lambda st:st["connected"] and st["scene"]=="Floor1" and st["runId"]==run_id and
                                   st["id"]==ids[host.name], "old host rejoins as original player")
        assert floor_progress(restored)
        assert self.at(restored,ids[host.name])["hp"] > 0
        assert sum(relic["owner"]==carrier_id for relic in restored["relics"])==1
        assert selected(state)
        # Exercise input under the new epoch from the previous host, now a real
        # remote client. Verify each distinct press at both ends.
        returning_id = restored["id"]
        assert self.at(restored, returning_id)["selectedSlot"] == 0
        presses = []
        for expected in (2, 0):
            restarted.until(lambda st:not st["cinema"] and st["panel"]=="Play" and
                            self.at(st,returning_id)["hp"]>0 and self.at(st,returning_id)["reaction"]==0,
                            "returned player can submit an input")
            previous = self.at(authority.state(),returning_id)["lastInput"]
            restarted.command("select-second-slot")
            accepted = authority.until(lambda st:self.at(st,returning_id)["selectedSlot"]==expected and
                                       self.at(st,returning_id)["lastInput"]>previous, "new host applies remote slot press")
            restarted.until(lambda st:self.at(st,returning_id)["selectedSlot"]==expected,
                            "client receives acknowledged slot selection")
            presses.append(self.at(accepted, returning_id)["lastInput"])
        self.record("returning client sends two distinct slot actions to the successor",
                    hostEpoch=epoch+1,client=returning_id,selected=[2,0],acknowledged=presses)
        for peer in guests:
            assert self.slot_hashes(peer) == original_slots[peer.name]
        self.record("three occupied personal checkpoints on each guest retain all original bytes",
                    successor=authority.name,slotSHA256=original_slots[authority.name])
        checkpoint = authority.exe.parent/"UserData/runs/recovered"/run_id/"slot-1.json"
        saved = json.loads(checkpoint.read_text(encoding="utf-8-sig"))
        assert saved["runId"] == run_id and saved["floor"] == 1 and not saved["finished"]
        self.record("transferred host persists the entry checkpoint beside occupied personal slots",
                    run=run_id, path=str(checkpoint), quickSlots=inventory, selected=self.at(state,inventory_id)["selectedSlot"])
        if self.mode == "internet":
            receiver = next(p for p in guests if self.at(state,ids[p.name])["hp"] > 0)
            self.case("rejoined host transmits into the replacement voice room",
                      lambda: self.migrated_voice(restarted, receiver, ids[host.name]))
            if self.check_group == "migration":
                peers = [*guests, restarted]
                if self.case("one Q from reconnected guest drops the sole artifact on every Player",
                             lambda: self.migrated_drop(authority, carrier, restarted, peers)):
                    self.case("native Fusion snapshots continue on Floor2 after host migration",
                              lambda: self.migrated_next_floor(authority, restarted, peers, epoch+1))
        return {"successor":authority.name,"epoch":epoch+1,"run":run_id,"carrier":carrier_id,"returned":restored["id"]}

    def migrated_drop(self, authority, carrier, sender, peers):
        sender_id = sender.state()["id"]
        authority.command("protect-migration-actors")

        def held_by(st, owner):
            items = [item for item in st["relics"] if item["id"] == 1]
            holders = [cat["id"] for cat in st["crew"] if cat["held"] == 1]
            return (len(items) == 1 and items[0]["active"] and (items[0]["owner"] or "") == owner
                    and holders == ([owner] if owner else []))

        if not held_by(authority.state(), ""):
            carrier.command("drop")
        authority.until(lambda st:held_by(st, ""), "original artifact released")
        authority.command("prepare-remote-drop", target=sender_id)
        for peer in peers:
            peer.until(lambda st:held_by(st, sender_id), "sole artifact in returning player's hands")
        before = self.at(authority.state(), sender_id)["lastInput"]
        sender.command("drop")
        for peer in peers:
            peer.until(lambda st:held_by(st, ""), "single remote Q drops the artifact")
        after = self.at(authority.state(), sender_id)["lastInput"]
        assert after > before
        time.sleep(.6)
        assert all(held_by(p.state(), "") for p in peers)
        return {"players":len(peers),"sender":sender.name,"authority":authority.name,
                "ackBefore":before,"ackAfter":after,"fixture":"host prepares hands with RelicRules.Take, client presses Q once"}

    def migrated_next_floor(self, authority, guest, peers, epoch):
        authority.command("prepare-migration-exit", target=guest.state()["id"])
        for peer in peers:
            peer.until(lambda st:st["exitOpen"], "prepared artifact delivered")
        authority.command("exit-fixture")
        first = {}
        for peer in peers:
            arrived = peer.until(lambda st:st["scene"] == "Floor2" and not st["movingMap"] and not st["cinema"]
                                 and st["hostEpoch"] == epoch, "Floor2 after host handover", 90)
            first[peer.name] = arrived["snapshot"]
            peer.until(lambda st:st["scene"] == "Floor2" and st["snapshot"] >= arrived["snapshot"]+20,
                       "further Floor2 revisions")
            if peer is not authority:
                log = (peer.directory/"player.log").read_text(encoding="utf-8-sig",errors="replace")
                assert "MeowDeep: Fusion replicated Floor2 " in log, peer.name
        return {"firstFloor2Revision":first,"hostEpoch":epoch,
                "fixture":"host stages the delivery using RelicRules.Take/Offer and places living players on the exit"}

    def migrated_voice(self, sender, receiver, sender_id):
        sender.until(lambda s:s["microphone"], "admitted microphone on replacement runner")
        cable = self.select_cable(sender)
        if cable is None:
            return {"status":"unverified","reason":"no virtual cable to verify the replacement voice room"}
        try:
            sender.command("radio", mode=2, value=1)
            receiver.until(lambda st:any(v["id"]==sender_id and not v["muted"] for v in st["voices"]),
                           "new voice room links returning sender")
            with calibration_tone(cable):
                seen = receiver.until(lambda st:any(v["id"]==sender_id and v["decodedRms"]>.001 for v in st["voices"]),
                                      "audio received after authority handover", 6)
            return {"receiver":receiver.name,"remoteDecodedRms":next(v["decodedRms"] for v in seen["voices"] if v["id"]==sender_id)}
        finally:
            sender.command("radio", mode=2, value=0)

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

    def floor_run(self,host,guests,extra,ids):
        one,two,three=guests
        host.command("choose-run")
        def arrived(p,floor):
            return p.until(lambda s:s["scene"]=="Floor"+str(floor) and not s["movingMap"] and not s["cinema"],
                           f"floor {floor}",60)
        for p in [host,*guests]:
            arrived(p,1)
        self.record("slot selection starts the run for the current group",players=4)
        extra.command("join")
        watch = extra.until(lambda st: st["connected"] and st["scene"]=="Floor1" and self.at(st,st["id"])["hp"]==0,
                            "late entrant observes Floor1")
        self.record("first mid-run entry is spectator", guest=watch["id"], run=watch["runId"])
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
                extra.until(lambda st:st["scene"]=="Floor2" and self.at(st,st["id"])["hp"]>0, "late spectator joins next floor")
                extra.command("leave"); extra.menu()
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
            if floor == 5:
                viewer = self.launch("FinalViewer")
                viewer.menu()
                viewer.command("join")
                viewer.until(lambda st: st["scene"]=="Floor5" and self.at(st,st["id"])["hp"]==0, "final-only viewer")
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
            result=p.roster(5)
            assert result["victory"]>0 and result["unlocked"] >= 2
            progress = json.loads((p.exe.parent/"UserData/runs/progress.json").read_text(encoding="utf-8-sig"))
            assert len(progress["wins"]) == 1 and progress["unlocked"] >= 2
        viewer_result = viewer.roster(5)
        assert viewer_result["unlocked"] == 1
        viewer.command("leave"); viewer.menu(); viewer.close()
        host.roster(4)
        self.record("each participant earns one portable victory, final-only spectator earns none")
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
    parser.add_argument("--mode",choices=("lan","internet"),default="lan")
    parser.add_argument("--checks", default="network", choices=(
        "network", "admission", "migration", "voice", "encounters", "cats", "lobby", "compatibility",
        "navigation", "barracks", "barracks-migration", "barracks-skip", "barracks-skip-migration", "barracks-skip-leave",
        "lift-film-1", "lift-film-3", "lift-film-skip", "lift-film-leave", "lift-film-migration",
    ))
    parser.add_argument("--lan-ip",default="127.0.0.1",help="IPv4 for addressed LAN lookup, e.g. the host Radmin address")
    parser.add_argument("--full-route",action="store_true",help="also run the complete five-floor legacy gameplay route")
    parser.add_argument("--other-player", type=Path, help="QA Player with a different build version for compatibility checks")
    args=parser.parse_args()
    if (args.checks == "compatibility") != (args.other_player is not None):
        parser.error("--checks compatibility and --other-player are required together")
    exe=args.player.resolve(strict=True)
    CHECKS.mkdir(parents=True,exist_ok=True)
    # Keep large hard-linked installs in TEMP. Separate status paths make every run replayable.
    work=exe.parent.parent/("acceptance-"+uuid.uuid4().hex[:10])
    work.mkdir()
    suffix="" if args.checks=="network" else "-"+args.checks
    suite=Acceptance(exe,work,CHECKS/(args.mode+suffix+"-acceptance.json"),args.mode,args.checks,args.full_route,args.lan_ip)
    with (CHECKS/(args.mode+"-acceptance.lock")).open("a+b") as lock:
        if lock.tell()==0: lock.write(b"1");lock.flush()
        lock.seek(0)
        msvcrt.locking(lock.fileno(),msvcrt.LK_NBLCK,1)
        try:
            if args.mode=="lan":
                for port in (7770,7771):
                    with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as sock:
                        sock.setsockopt(socket.SOL_SOCKET,socket.SO_EXCLUSIVEADDRUSE,1)
                        sock.bind(("0.0.0.0",port))
            if args.other_player:
                suite.compatibility(args.other_player.resolve(strict=True))
            else:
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

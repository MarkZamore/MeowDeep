"""Add the measurement probe to an isolated QA project containing both installed SDKs."""
import argparse
from pathlib import Path
import shutil
import tempfile

source = Path(__file__).resolve().parent
parser = argparse.ArgumentParser()
parser.add_argument("project", type=Path)
args = parser.parse_args()
project = args.project.resolve(strict=True)
if Path(tempfile.gettempdir()).resolve() not in project.parents:
    parser.error("an isolated TEMP project is required")
assets = project / "Assets"
assemblies = assets / "Photon/Fusion/Assemblies"
debug = assemblies / "Debug"
if not (debug / "Fusion.Runtime.dll.debug").is_file():
    parser.error("install the official Fusion SDK, including Debug assemblies, into the source project")
for file in debug.glob("*.debug"):
    if file.name.endswith((".dll.debug", ".pdb.debug")):
        shutil.copy2(file, assemblies / file.stem)

probe = assets / "KittenFall/LanAcceptance"
probe.mkdir(exist_ok=True)
for file in [source / "PerformanceProbe.cs", source.parent / "Lan/LanAcceptanceDriver.cs"]:
    shutil.copy2(file, probe / file.name)
bridge = assets / "Photon/MeowDeepBridge"
for file in [source / "FusionConditions.cs", source.parent / "Lan/FusionAcceptanceAudio.cs"]:
    shutil.copy2(file, bridge / file.name)

def insert(path, before, after):
    text = path.read_text(encoding="utf-8-sig")
    if after in text:
        return
    if text.count(before) != 1:
        raise ValueError(f"expected one instrumented site in {path}: {before}")
    path.write_text(text.replace(before, after), encoding="utf-8")

insert(bridge / "PhotonRoom.cs", "args.StartGameCancellationToken = lifetime.Token;",
       "PerformanceConditions.ConfigureRoute(ref args);\n                args.StartGameCancellationToken = lifetime.Token;")
insert(bridge / "PhotonRoom.cs", "host = active.IsServer;",
       "host = active.IsServer;\n                PerformanceConditions.RecordRoute(active);")

stage = assets / "KittenFall/Actors/ActorStage.cs"
insert(stage, "session.Submit(input);", "PerformanceProbe.Submitted = input.sequence;\n            session.Submit(input);")
text = stage.read_text(encoding="utf-8")
if "PerformanceProbe.Replays++" not in text:
    if "foreach (var pending in unconfirmed) Predict(pending);" in text:
        insert(stage, "foreach (var pending in unconfirmed) Predict(pending);",
               "foreach (var pending in unconfirmed) { PerformanceProbe.Replays++; Predict(pending); }")
    elif "Predict(pending);" in text:
        insert(stage, "Predict(pending);", "PerformanceProbe.Replays++; Predict(pending);")
    else:
        print("Prediction replay instrumentation unavailable for this revision")
messages = assets / "KittenFall/Network/RadioLink.Messages.cs"
insert(messages, "game.ApplySnapshot(state);", "game.ApplySnapshot(state);\n                    if (ReferenceEquals(game.State, state)) PerformanceProbe.ArrivalObserved(state.snapshot, packet.data.Length);")

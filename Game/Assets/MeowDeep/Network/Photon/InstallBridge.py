"""Prepare the project's Fusion adapter in an installation of the official Fusion and Voice SDKs."""

import argparse
import json
from pathlib import Path
import re
import sys
import uuid


FUSION_ID = "905c5561-96c1-4f10-9524-5fcdad151977"
VOICE_ID = "246fa3ba-3b6a-44e0-89d3-6ed584db2e4d"


def replace_if_changed(path, content):
    if not path.exists() or path.read_bytes() != content:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(content)


def json_bytes(value):
    return (json.dumps(value, ensure_ascii=False, indent=2) + "\n").encode()


def locate(sdk, filename):
    matches = list(sdk.rglob(filename))
    if len(matches) != 1:
        raise ValueError(f"Expected one {filename} in {sdk}, found {len(matches)}")
    return matches[0]


def configuration(sdk):
    paths = [path for path in sdk.rglob("*.fusion") if "networkprojectconfig" in path.stem.lower().replace(".", "")]
    if len(paths) != 1:
        raise ValueError("Expected one NetworkProjectConfig .fusion asset from the official SDK")
    return paths[0]


def configure_app_ids(asset, fusion_id, voice_id):
    source = asset.read_text(encoding="utf-8-sig")
    for field, provided, default in [("AppIdFusion", fusion_id, FUSION_ID), ("AppIdVoice", voice_id, VOICE_ID)]:
        pattern = rf"(?m)^([ \t]*){field}:([^\r\n]*)"
        def configure(match):
            existing = match[2].strip()
            if not provided and existing:
                try:
                    if uuid.UUID(existing).int != 0:
                        return match[0]
                except ValueError:
                    pass
            value = uuid.UUID(provided or default)
            if value.int == 0:
                raise ValueError(f"{field} cannot be an empty UUID")
            return f"{match[1]}{field}: {value}"
        source, count = re.subn(pattern, configure, source)
        if count != 1:
            raise ValueError(f"Expected {field} in {asset}")
    return source.encode()


def install(project, fusion_id, voice_id):
    assets = project.resolve() / "Assets"
    sdk = assets / "Photon"
    source = Path(__file__).resolve().with_name("Runtime~")
    target = sdk / "MeowDeepBridge"
    if any(sdk.rglob("PhotonRealtime.asmdef")) or any(sdk.rglob("Photon3Unity3D.dll")):
        raise ValueError("This project still contains Photon Realtime 4. Use the Voice package for Fusion 2.1.")
    build = (sdk / "Fusion/build_info.txt").read_text(encoding="utf-8-sig")
    if "build: 2.1.4 Stable 2500" not in build.splitlines():
        raise ValueError("Expected Photon Fusion 2.1.4 Stable Build 2500")
    changes = (sdk / "PhotonVoice/changes-voice.txt").read_text(encoding="utf-8-sig")
    version = re.search(r"^v([\d.]+) ", changes, re.M)
    if not version or version[1] != "2.65":
        raise ValueError("Expected the Photon Voice 2.65 addon")
    for required in ("Fusion.Runtime.dll", "Photon.Realtime.asmdef", "PhotonVoice.Fusion.asmdef"):
        locate(sdk, required)
    app_asset = locate(sdk / "Fusion", "PhotonAppSettings.asset")
    app_data = configure_app_ids(app_asset, fusion_id, voice_id)
    config_path = configuration(sdk)
    config = json.loads(config_path.read_text(encoding="utf-8-sig"))
    for name in ("MeowDeep.Photon", "PhotonVoice.Fusion"):
        if name not in config["AssembliesToWeave"]:
            config["AssembliesToWeave"].append(name)
    config.setdefault("HostMigration", {}).update(EnableAutoUpdate=True, UpdateDelay=5)
    replace_if_changed(config_path, json_bytes(config))
    replace_if_changed(app_asset, app_data)
    for item in sorted(source.rglob("*")):
        if not item.is_file():
            continue
        dest = target / item.relative_to(source)
        if item.name == "FusionCheckpoint.prefab" and dest.is_file():
            # Unity adds and bakes the NetworkObject on first import, keeping the prefab GUID.
            continue
        elif item.name == "FusionCheckpoint.prefab.meta" and dest.is_file():
            # The SDK importer annotates this prefab with its lookup labels.
            continue
        else:
            data = item.read_bytes()
        replace_if_changed(dest, data)
    print(f"Installed MeowDeep Fusion bridge at {target}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, default=Path(__file__).resolve().parents[4])
    parser.add_argument("--fusion-id")
    parser.add_argument("--voice-id")
    args = parser.parse_args()
    try:
        install(args.project, args.fusion_id, args.voice_id)
    except (ValueError, OSError, KeyError) as error:
        print(f"Fusion setup: {error}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())

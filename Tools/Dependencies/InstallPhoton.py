"""Install the MeowDeep Windows runtime from the official Photon Voice 2.65 Unity package."""
import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import sys
import tarfile
import tempfile

SHA256 = "28a24e12fca69863c68808d4b70c97372273a6d1f107b7cf4abf8083ca090ce3"


def runtime(path):
    name = str(path)
    if name.startswith("Assets/Photon/PhotonRealtime/"):
        return True
    if name.startswith("Assets/Photon/PhotonLibs/"):
        return not {"Metro", "WebSocket"}.intersection(path.parts) and path.suffix not in (".xml", ".pdb")
    if name.startswith("Assets/Photon/PhotonVoice/PhotonVoiceLibs/"):
        return "x86_64" in path.parts or path.name in ("opus-COPYING", "WebRTC-LICENSE.txt")
    if name.startswith("Assets/Photon/PhotonVoice/PhotonVoiceApi/"):
        return not {"FMOD", "3rdparty"}.intersection(path.parts)
    if name.startswith("Assets/Photon/PhotonVoice/Code/"):
        return not {"FMOD", "Editor", "Fusion", "PUN", "UtilityScripts", "Unity"}.intersection(path.parts)
    return path.name == "changes-voice.txt"


def collect(package):
    with package.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != SHA256:
            raise ValueError("Expected the official Photon Voice SDK 2.65 (Realtime 4) .unitypackage.")
        stream.seek(0)
        members = {}
        # A Unity package stores the asset, its meta and its target pathname under one GUID.
        with tarfile.open(fileobj=stream, mode="r|gz") as bundle:
            for entry in bundle:
                if not entry.isfile():
                    continue
                guid, sep, leaf = entry.name.partition("/")
                if sep and leaf in ("asset", "asset.meta", "pathname"):
                    members.setdefault(guid, {})[leaf] = bundle.extractfile(entry).read()
    assets = {PurePosixPath(m["pathname"].decode("utf8").strip()): m for m in members.values() if "pathname" in m}
    wanted = {p for p in assets if runtime(p)}
    wanted |= {parent for p in wanted for parent in p.parents if parent in assets}
    result = {}
    for path in wanted:
        if path.parts[:2] != ("Assets", "Photon") or ".." in path.parts:
            raise ValueError(f"Unexpected SDK asset path {path}")
        m = assets[path]
        if "asset" in m:
            result[path] = m["asset"]
        if "asset.meta" in m:
            result[PurePosixPath(str(path) + ".meta")] = m["asset.meta"]
    asm = PurePosixPath("Assets/Photon/PhotonVoice/PhotonVoiceApi/PhotonVoice.API.asmdef")
    config = json.loads(result[asm])
    # This optional video backend ships separately. MeowDeep uses Opus audio.
    config["references"] = [ref for ref in config["references"] if ref != "uWindowCapture.Runtime"]
    result[asm] = (json.dumps(config, indent=2) + "\n").encode("utf8")
    return result


def install(project, entries):
    if not (project / "ProjectSettings/ProjectVersion.txt").is_file():
        raise ValueError(f"Expected a Unity project at {project}")
    missing = []
    for name, data in sorted(entries.items()):
        target = project / name
        if target.exists():
            if target.read_bytes() != data:
                raise ValueError(f"Existing file has different contents: {target}")
        else:
            missing.append((target, data))
    for target, data in missing:
        target.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.NamedTemporaryFile("wb", dir=target.parent, delete=False) as out:
            temp = Path(out.name)
            out.write(data)
        try:
            temp.replace(target)
        finally:
            temp.unlink(missing_ok=True)
    print(f"Photon Voice 2.65 / Realtime 4: {len(entries)} verified runtime files, {len(missing)} installed.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("package", type=Path)
    parser.add_argument("--project", type=Path, default=Path(__file__).resolve().parents[2] / "Game")
    args = parser.parse_args()
    try:
        install(args.project.resolve(strict=True), collect(args.package))
    except (ValueError, OSError, tarfile.TarError) as error:
        sys.exit(str(error))

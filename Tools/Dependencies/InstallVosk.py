"""Install the Vosk speech runtime and the small Russian, English and Kazakh models for voice commands."""

import argparse
import hashlib
from pathlib import Path, PurePosixPath
import shutil
import sys
import tempfile
import urllib.request
import uuid
from zipfile import ZipFile


VERSION = "0.3.45"
RUNTIME_ARCHIVE = f"vosk-win64-{VERSION}.zip"
RUNTIME = ("libvosk.dll", "libstdc++-6.dll", "libgcc_s_seh-1.dll", "libwinpthread-1.dll")
MODELS = {
    "ru": "vosk-model-small-ru-0.22",
    "en": "vosk-model-small-en-us-0.15",
    "kk": "vosk-model-small-kz-0.42",
}
ARCHIVES = {
    RUNTIME_ARCHIVE: (
        f"https://github.com/alphacep/vosk-api/releases/download/v{VERSION}/{RUNTIME_ARCHIVE}",
        "f1dcc9cca460630f81ea8f71794f69c80bed6556d2a4e6237b5785e1d2dff34b",
    ),
    "vosk-model-small-ru-0.22.zip": (
        "https://alphacephei.com/vosk/models/vosk-model-small-ru-0.22.zip",
        "961d5ff98a17f4aa6de69864d0aa71fa5bac682301d2b5d17a3f24c5c99a46d4",
    ),
    "vosk-model-small-en-us-0.15.zip": (
        "https://alphacephei.com/vosk/models/vosk-model-small-en-us-0.15.zip",
        "30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498",
    ),
    "vosk-model-small-kz-0.42.zip": (
        "https://alphacephei.com/vosk/models/vosk-model-small-kz-0.42.zip",
        "b6d6bfe6195c866805bd18b1f56723e4d2ba4866e81df1481006d0c5704fda4f",
    ),
}
NOTICE = Path(__file__).with_name("Vosk-NOTICE.txt")

# Native plugin for the Windows Editor and the Windows x64 Player, as MeowDeepFootage.dll is imported.
PLUGIN_META = """fileFormatVersion: 2
guid: {guid}
PluginImporter:
  externalObjects: {{}}
  serializedVersion: 3
  iconMap: {{}}
  executionOrder: {{}}
  defineConstraints: []
  isPreloaded: 0
  isOverridable: 0
  isExplicitlyReferenced: 0
  validateReferences: 1
  platformData:
  - first:
      Any:
    second:
      enabled: 0
      settings: {{}}
  - first:
      Editor: Editor
    second:
      enabled: 1
      settings:
        CPU: x86_64
        OS: Windows
  - first:
      Standalone: Win64
    second:
      enabled: 1
      settings:
        CPU: x86_64
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def digest(path):
    hash = hashlib.sha256()
    with open(path, "rb") as stream:
        for block in iter(lambda: stream.read(1 << 20), b""):
            hash.update(block)
    return hash.hexdigest()


def fetch(name, source, cache):
    """Return a verified local copy of one pinned archive, downloading it into the cache when needed."""
    url, expected = ARCHIVES[name]
    if source is not None:
        path = source / name
        if not path.is_file():
            raise ValueError(f"{name} is missing from {source}")
    else:
        path = cache / name
        if not path.is_file() or digest(path) != expected:
            cache.mkdir(parents=True, exist_ok=True)
            partial = path.with_suffix(".part")
            print(f"Downloading {url}")
            with urllib.request.urlopen(url, timeout=60) as response, open(partial, "wb") as stream:
                shutil.copyfileobj(response, stream, 1 << 20)
            partial.replace(path)
    actual = digest(path)
    if actual != expected:
        raise ValueError(f"{name}: SHA-256 {actual} does not match the pinned {expected}")
    return path


def members(archive, prefix):
    """Map each file under prefix/ to its path below that folder, refusing unsafe names."""
    found = {}
    for info in archive.infolist():
        name = PurePosixPath(info.filename)
        if info.is_dir() or not name.parts or name.parts[0] != prefix:
            continue
        relative = PurePosixPath(*name.parts[1:])
        if name.is_absolute() or ".." in relative.parts or not relative.parts:
            raise ValueError(f"Unsafe path in archive: {info.filename}")
        found[relative.as_posix()] = info
    return found


def place(path, data, changed):
    if path.is_file() and path.read_bytes() == data:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_name(path.name + ".tmp")
    temporary.write_bytes(data)
    temporary.replace(path)
    changed.append(path)


def install(project, source, cache):
    if not (project / "Assets/KittenFall/Voice/VoskNative.cs").is_file():
        raise ValueError(f"Expected the MeowDeep Unity project at {project}")
    plugins = project / "Assets/Vosk/Plugins/x86_64"
    models = project / "Assets/StreamingAssets/Vosk"
    changed = []

    with ZipFile(fetch(RUNTIME_ARCHIVE, source, cache)) as archive:
        files = members(archive, f"vosk-win64-{VERSION}")
        for name in RUNTIME:
            if name not in files:
                raise ValueError(f"{RUNTIME_ARCHIVE} has no {name}")
            place(plugins / name, archive.read(files[name]), changed)
            guid = uuid.uuid5(uuid.NAMESPACE_URL, f"meowdeep:vosk/{VERSION}/{name}").hex
            place(plugins / (name + ".meta"), PLUGIN_META.format(guid=guid).encode(), changed)

    for language, folder in MODELS.items():
        with ZipFile(fetch(folder + ".zip", source, cache)) as archive:
            files = members(archive, folder)
            for required in ("am/final.mdl", "conf/model.conf", "graph/HCLr.fst", "graph/Gr.fst"):
                if required not in files:
                    raise ValueError(f"{folder}.zip has no {required}")
            target = models / language
            for relative, info in files.items():
                place(target / relative, archive.read(info), changed)
            # A model left over from an older archive would mix two graphs.
            for stale in sorted(p for p in target.rglob("*") if p.is_file() and p.suffix != ".meta"):
                if stale.relative_to(target).as_posix() not in files:
                    stale.unlink()
                    changed.append(stale)

    place(models / "NOTICE.txt", NOTICE.read_bytes(), changed)
    place(models / "VERSION.txt", ("\n".join([f"vosk-api {VERSION}", *(f"{lang} {name}" for lang, name in MODELS.items())]) + "\n").encode(), changed)
    state = f"{len(changed)} files updated" if changed else "all files already match"
    print(f"Vosk {VERSION} with models {', '.join(MODELS.values())}: {state}.")
    print(f"  Runtime: {plugins}")
    print(f"  Models:  {models}")


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[2]
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, default=root / "Game")
    parser.add_argument("--source", type=Path, help="Folder with the four official archives already downloaded (offline install)")
    parser.add_argument("--cache", type=Path, default=root / "Build/Downloads/Vosk", help="Where downloaded archives are kept")
    args = parser.parse_args()
    try:
        install(args.project.resolve(strict=True), args.source and args.source.resolve(strict=True), args.cache)
    except (OSError, ValueError) as error:
        sys.exit(str(error))

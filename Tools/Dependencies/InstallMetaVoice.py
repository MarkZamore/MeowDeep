"""Install the pinned Windows voice runtime from Metater's Git repository."""

import argparse
import io
from pathlib import Path
import subprocess
import sys
import tempfile
from zipfile import ZipFile


REMOTE = "https://github.com/Metater/MetaVoiceChat.git"
REVISION = "4aa1feb2db10eb7f8028261674f54c0268056c7d"
CODEC = "Concentus.2.2.2/lib/netstandard2.0/Concentus.dll"
FILES = (
    "LICENSE", "VERSION.txt", "MetaVc.cs", "VcConfig.cs", "NetProviders/INetProvider.cs",
    "Output/VcAudioOutput.cs", "Output/VcOutputFilter.cs", "Output/VcJitter.cs",
    "Concentus.2.2.2/LICENSE", CODEC,
)
FOLDERS = ("Input", "Opus", "Utils", "Output/AudioSource")


def read_runtime(repository):
    archive = subprocess.check_output(["git", "-C", str(repository), "archive", "--format=zip", REVISION])
    with ZipFile(io.BytesIO(archive)) as bundle:
        names = set(bundle.namelist())
        missing = set(FILES) - names
        if missing:
            raise ValueError(f"Missing files in {REVISION}: {sorted(missing)}")
        wanted = set(FILES)
        for name in names:
            if name.endswith(".cs") and name.startswith(tuple(folder + "/" for folder in FOLDERS)):
                wanted.add(name)
        # Preserve upstream Unity GUIDs for scripts, plugins and their parent folders.
        for name in tuple(wanted):
            for part in (Path(name), *Path(name).parents):
                meta = part.as_posix() + ".meta"
                if meta in names:
                    wanted.add(meta)
        return {name: bundle.read(name) for name in sorted(wanted)}


def install(project, source):
    target = project / "Assets/MetaVoiceChat/Runtime"
    if not (target.parent / "MetaVoiceChat.Runtime.asmdef").is_file():
        raise ValueError(f"Expected the MeowDeep Unity project at {project}")
    with tempfile.TemporaryDirectory(prefix="meowdeep-voice-", dir=project) as work:
        scratch = Path(work)
        if source is None:
            source = scratch / "git"
            subprocess.run(["git", "init", "--bare", "--quiet", str(source)], check=True)
            subprocess.run(["git", "-C", str(source), "fetch", "--quiet", "--depth=1", REMOTE, REVISION], check=True)
        files = read_runtime(source)
        if target.exists():
            changed = [name for name, data in files.items()
                       if not (target / name).is_file() or (target / name).read_bytes() != data]
            if changed:
                raise ValueError("Existing MetaVoiceChat differs at " + ", ".join(changed)
                                 + ". Move Runtime outside Assets and run the installer again.")
        else:
            stage = scratch / "Runtime"
            for name, data in files.items():
                path = stage / name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_bytes(data)
            stage.rename(target)
    print(f"MetaVoiceChat {REVISION}: {len(files)} upstream files verified in {target}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, default=Path(__file__).resolve().parents[2] / "Game")
    parser.add_argument("--source", type=Path, help="Existing Git clone containing the pinned revision (offline install)")
    args = parser.parse_args()
    try:
        install(args.project.resolve(strict=True), args.source)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        sys.exit(str(error))

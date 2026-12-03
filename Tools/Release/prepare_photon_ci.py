"""Install the pinned Unity packages before the first Editor import on a clean runner."""
from pathlib import Path
import hashlib
import subprocess
import tarfile
import tempfile

PACKAGES = (
    ("827438942", "fa390a5b1e976d926906bff4c03077dd1fdbb9ba69d6fe9d8333a2b2211174eb"),
    ("827438967", "cec9055019a591b96d115bc76abc04be909a412d390e7097dd90b2d155093380"),
)


def unpack(package, project, digest):
    with package.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != digest:
            raise ValueError("Photon SDK checksum mismatch")
    with tarfile.open(package, "r:gz") as archive:
        members = {m.name.removeprefix("./"): m for m in archive if m.isfile()}
        for key, entry in members.items():
            if not key.endswith("/pathname"):
                continue
            prefix = key.rsplit("/", 1)[0]
            name = archive.extractfile(entry).read().decode("utf-8").strip()
            dest = (project / name).resolve()
            if not dest.is_relative_to((project / "Assets/Photon").resolve()):
                raise ValueError(f"Unexpected SDK path: {name}")
            dest.parent.mkdir(parents=True, exist_ok=True)
            asset = members.get(prefix + "/asset")
            if asset:
                dest.write_bytes(archive.extractfile(asset).read())
            else:
                dest.mkdir(exist_ok=True)
            meta = members.get(prefix + "/asset.meta")
            if meta:
                Path(str(dest) + ".meta").write_bytes(archive.extractfile(meta).read())


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as tmp:
        for asset_id, digest in PACKAGES:
            package = Path(tmp) / asset_id
            with package.open("wb") as output:
                subprocess.run(["gh", "api", "-H", "Accept: application/octet-stream",
                                "repos/MarkZamore/MeowDeep/releases/assets/" + asset_id],
                               stdout=output, check=True)
            unpack(package, Path("Game"), digest)

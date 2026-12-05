"""Build the portable MeowDeep entry point and validate a Windows x64 release."""

import argparse
from dataclasses import dataclass
import hashlib
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import struct
import subprocess
import sys
import tempfile
from zipfile import ZIP_DEFLATED, BadZipFile, ZipFile


PLAYER = "MeowDeep.exe"
DATA = "MeowDeep_Data"
VERSION_STAMP = f"{DATA}/MeowDeepVersion.txt"
PLAYER_SETTINGS = f"{DATA}/globalgamemanagers"
PRERELEASE_TAG = r"prerelease-[1-9][0-9]*"
RELEASE_FILENAME = rf"MeowDeep-Win64-({PRERELEASE_TAG})\.zip"
ROOT_FILES = {PLAYER, "UnityPlayer.dll", "UnityCrashHandler64.exe"}
FISHNET_BUILD_MARKER = "FishNet.SDK.Id"
RUNTIME_DIRS = {DATA, "MonoBleedingEdge", "D3D12"}
STEAM_AUDIO_FILES = {
    f"{DATA}/Managed/SteamAudioUnity.dll",
    f"{DATA}/StreamingAssets/ThirdParty/SteamAudio-LICENSE.txt",
    f"{DATA}/StreamingAssets/ThirdParty/SteamAudio-THIRDPARTY.txt",
}
EXPECTED = ROOT_FILES | {
    "D3D12/D3D12Core.dll",
    "MonoBleedingEdge/EmbedRuntime/mono-2.0-bdwgc.dll",
    f"{DATA}/boot.config",
    PLAYER_SETTINGS,
    f"{DATA}/Managed/MeowDeep.dll",
    *(f"{DATA}/Managed/{assembly}.dll" for assembly in (
        "FishNet.Runtime", "MetaVoiceChat.Runtime", "Concentus", "MeowDeep.Photon",
        "Fusion.Runtime", "Fusion.Unity", "Fusion.Realtime", "Fusion.Sockets", "PhotonClient", "Photon.Realtime",
        "PhotonVoice.Fusion", "PhotonVoice.API", "PhotonVoice"
    )),
    *(f"{DATA}/Plugins/x86_64/{dll}" for dll in (
        "MeowDeepFootage.dll",
        "libvosk.dll", "libstdc++-6.dll", "libgcc_s_seh-1.dll", "libwinpthread-1.dll",
        "lib_burst_generated.dll", "nanosockets.dll", "opus_egpv.dll"
    )),
    *(f"{DATA}/ThirdParty/{notice}" for notice in (
        "MetaVoiceChat-LICENSE.txt", "Concentus-LICENSE.txt", "libnanosockets_LICENSE.txt",
        "opus-COPYING", "WebRTC-LICENSE.txt", "Vosk-NOTICE.txt"
    )),
    f"{DATA}/StreamingAssets/Vosk/ru/am/final.mdl",
}


def diagnostics(name):
    p = PurePosixPath(name)
    return (
        p.suffix.lower() in {".pdb", ".mdb", ".ilk", ".map"}
        or p.name.endswith(".provenance.json")
        or any(part.lower().endswith(("donotship", "dontshipitwithyourgame")) for part in p.parts)
    )


def validate_names(names, *, russian_only=False):
    if len(names) != len({name.casefold() for name in names}):
        raise ValueError("Duplicate file in release.")
    for name in names:
        p = PurePosixPath(name)
        if p.as_posix() != name or not p.parts or p.is_absolute() or ".." in p.parts or ":" in name or "\\" in name:
            raise ValueError(f"Invalid ZIP path: {name}")
        if diagnostics(name) or (
            name not in ROOT_FILES and name != FISHNET_BUILD_MARKER and p.parts[0] not in RUNTIME_DIRS
        ):
            raise ValueError(f"Unexpected release file: {name}")
        obsolete_steam = "steam" in p.name.casefold() and name not in STEAM_AUDIO_FILES
        if obsolete_steam or p.name.casefold() == "photon3unity3d.dll":
            raise ValueError(f"Obsolete network component in release: {name}")
        # Keep old prereleases verifiable while requiring new exports to ship one model.
        vosk = (DATA, "StreamingAssets", "Vosk")
        if russian_only and p.parts[:3] == vosk and len(p.parts) > 4 and p.parts[3] != "ru":
            raise ValueError(f"Only the Russian Vosk model is included in new releases: {name}")
    if missing := EXPECTED.difference(names):
        raise ValueError("Missing release files: " + ", ".join(sorted(missing)))


def pe_header(image):
    if len(image) < 64 or image[:2] != b"MZ":
        raise ValueError("Executable is missing the DOS header.")
    pe = struct.unpack_from("<I", image, 60)[0]
    if image[pe:pe + 6] != b"PE\0\0\x64\x86" or struct.unpack_from("<H", image, pe + 24)[0] != 0x20B:
        raise ValueError("Executable must be a PE32+ AMD64 image.")
    return pe


def resources(image):
    """Extract the icon, group, version record and manifest from a PE resource tree."""
    pe = pe_header(image)
    optional = pe + 24
    count = struct.unpack_from("<H", image, pe + 6)[0]
    section_start = optional + struct.unpack_from("<H", image, pe + 20)[0]
    sections = [struct.unpack_from("<4I", image, section_start + i * 40 + 8) for i in range(count)]

    def file_offset(rva, length):
        for _, start, raw_length, offset in sections:
            if start <= rva and rva + length <= start + raw_length and offset + rva - start + length <= len(image):
                return offset + rva - start
        raise ValueError("Invalid resource address in executable.")

    rva, size = struct.unpack_from("<II", image, optional + 112 + 16)
    base = file_offset(rva, size)

    def entries(offset):
        named, numbered = struct.unpack_from("<HH", image, base + offset + 12)
        for idx in range(named + numbered):
            name, child = struct.unpack_from("<II", image, base + offset + 16 + idx * 8)
            if name & 0x80000000:
                address = base + (name & 0x7FFFFFFF)
                chars = struct.unpack_from("<H", image, address)[0]
                name = image[address + 2:address + 2 + chars * 2].decode("utf-16le")
            yield name, child & 0x7FFFFFFF

    values = {}
    for kind, names in entries(0):
        if kind not in (3, 14, 16, 24):
            continue
        for name, languages in entries(names):
            for language, data in entries(languages):
                address, length = struct.unpack_from("<II", image, base + data)
                off = file_offset(address, length)
                values[kind, name, language] = image[off:off + length]
    if {kind for kind, _, _ in values} != {3, 14, 16, 24}:
        raise ValueError("Unity export requires an application icon, icon group, file version, and manifest.")
    return values


def res_bytes(values):
    def aligned(blob):
        return blob + b"\0" * (-len(blob) % 4)

    def identifier(name):
        return struct.pack("<HH", 0xFFFF, name) if isinstance(name, int) else (name + "\0").encode("utf-16le")

    def record(kind, name, language, data):
        fields = aligned(identifier(kind) + identifier(name))
        fields += struct.pack("<IHHII", 0, 0x1030 if kind else 0, language, 0, 0)
        return struct.pack("<II", len(data), len(fields) + 8) + fields + aligned(data)

    return record(0, 0, 0, b"") + b"".join(record(*key, data) for key, data in values.items())


@dataclass
class VersionNode:
    name: str
    kind: int
    value: bytes
    children: list


def parse_version(version):
    def visit(start, limit):
        length, count, kind = struct.unpack_from("<HHH", version, start)
        end = start + length
        if length < 8 or end > limit:
            raise ValueError("Invalid Windows version record.")
        key_end = start + 6
        while key_end + 2 <= end and version[key_end:key_end + 2] != b"\0\0":
            key_end += 2
        key = version[start + 6:key_end].decode("utf-16le")
        value = (key_end + 5) & ~3
        value_end = value + count * (2 if kind == 1 else 1)
        if count and value_end > end:
            raise ValueError("Truncated Windows version value.")
        section = VersionNode(key, kind, version[value:value_end], [])
        child = (value_end + 3) & ~3
        while child + 6 <= end:
            node, next_offset = visit(child, end)
            section.children.append(node)
            child = (next_offset + 3) & ~3
        return section, end

    return visit(0, len(version))[0]


def encode_version(section):
    size = len(section.value) // (2 if section.kind == 1 else 1)
    data = bytearray(struct.pack("<HHH", 0, size, section.kind))
    data.extend((section.name + "\0").encode("utf-16le"))
    data.extend(b"\0" * (-len(data) % 4))
    data.extend(section.value)
    for child in section.children:
        data.extend(b"\0" * (-len(data) % 4))
        data.extend(encode_version(child))
    struct.pack_into("<H", data, 0, len(data))
    return bytes(data)


def language_tables(section):
    return [table for info in section.children if info.name == "StringFileInfo" for table in info.children]


def product_names(version):
    return {
        field.value.decode("utf-16le").rstrip("\0")
        for table in language_tables(parse_version(version))
        for field in table.children if field.name == "ProductName"
    }


def ensure_product(version):
    # Some Unity exports carry the engine version and copyright but omit ProductName.
    # Keep these fields and fill the application name for Windows Explorer.
    tree = parse_version(version)
    tables = language_tables(tree)
    if not tables:
        raise ValueError("Windows export has no version string table.")
    changed = False
    for table in tables:
        product = next((field for field in table.children if field.name == "ProductName"), None)
        if product is None:
            product = VersionNode("ProductName", 1, b"", [])
            table.children.append(product)
        value = product.value.decode("utf-16le").rstrip("\0")
        if value and value != "MeowDeep":
            raise ValueError(f"Wrong Unity product in source executable: {value}")
        if not value:
            product.value = "MeowDeep\0".encode("utf-16le")
            changed = True
    return encode_version(tree) if changed else version


def msvc_environment(work):
    if os.environ.get("VSCMD_ARG_TGT_ARCH", "").lower() == "x64" and shutil.which("cl.exe"):
        return dict(os.environ)
    program_files = Path(os.environ["ProgramFiles(x86)"])
    locator = program_files / "Microsoft Visual Studio/Installer/vswhere.exe"
    installation = subprocess.check_output([
        str(locator), "-latest", "-products", "*", "-requires", "Microsoft.VisualStudio.Component.VC.Tools.x86.x64",
        "-property", "installationPath", "-utf8",
    ], encoding="utf-8").strip()
    setup = Path(installation) / "Common7/Tools/VsDevCmd.bat"
    if not setup.is_file():
        raise ValueError("Install the MSVC x64 tools and Windows SDK.")
    (work / "msvc.cmd").write_text(
        f'@echo off\ncall "{setup}" -arch=x64 -host_arch=x64 -no_logo >nul\nif errorlevel 1 exit /b 1\nset\n',
        encoding="mbcs",
    )
    output = subprocess.check_output(["cmd.exe", "/d", "/u", "/c", "msvc.cmd"], cwd=work).decode("utf-16le")
    env = {}
    for line in output.splitlines():
        key, equals, value = line.partition("=")
        if equals and key:
            env[key.upper()] = value
    return env


def build_entry(original, work):
    icons = resources(original.read_bytes())
    for key in icons:
        if key[0] == 16:
            icons[key] = ensure_product(icons[key])
    res = work / "player.res"
    res.write_bytes(res_bytes(icons))
    env = msvc_environment(work)
    compiler = shutil.which("cl.exe", path=env.get("PATH", env.get("Path")))
    if not compiler:
        raise ValueError("MSVC compiler unavailable.")
    target = work / PLAYER
    source = Path(__file__).resolve().with_name("WindowsPlayer.cpp")
    subprocess.run([
        compiler, "/nologo", "/utf-8", "/O2", "/MT", "/EHsc", "/std:c++17", "/W4", "/wd4191",
        str(source), str(res), "/link", "/MANIFEST:NO", "/SUBSYSTEM:WINDOWS", "/MACHINE:X64",
        "/OUT:" + str(target), "shell32.lib", "user32.lib",
    ], cwd=work, env=env, check=True)
    if resources(target.read_bytes()) != icons:
        raise ValueError("Generated launcher lost its application resources.")
    return target


def validate_version(stamp, settings, expected_tag):
    lines = stamp.decode("utf-8").splitlines()
    if (len(lines) != 2 or not re.fullmatch(PRERELEASE_TAG, lines[0]) or
            not re.fullmatch(r"[0-9a-f]{64}", lines[1])):
        raise ValueError("Malformed MeowDeep version stamp.")
    tag, digest = lines
    if expected_tag is not None and tag != expected_tag:
        raise ValueError(f"Player built as {tag}, expected {expected_tag}.")
    if hashlib.file_digest(settings, "sha256").hexdigest() != digest:
        raise ValueError("MeowDeep version stamp does not match the Player settings.")


def validate_zip(path, expected_tag=None):
    with ZipFile(path) as bundle:
        names = bundle.namelist()
        validate_names(names)
        if VERSION_STAMP in names:
            named_release = re.fullmatch(RELEASE_FILENAME, path.name)
            if named_release and expected_tag is not None and named_release[1] != expected_tag:
                raise ValueError(f"ZIP filename uses {named_release[1]}, expected {expected_tag}.")
            tag = expected_tag or (named_release[1] if named_release else None)
            with bundle.open(PLAYER_SETTINGS) as settings:
                validate_version(bundle.read(VERSION_STAMP), settings, tag)
        elif expected_tag is not None:
            raise ValueError("ZIP is missing the MeowDeep prerelease version stamp.")
        strings = set()
        for (kind, _, _), value in resources(bundle.read(PLAYER)).items():
            if kind == 16:
                strings.update(product_names(value))
        if strings != {"MeowDeep"}:
            raise ValueError(f"Incorrect executable ProductName: {sorted(strings)}")
        if damaged := bundle.testzip():
            raise ValueError(f"Corrupt ZIP member: {damaged}")
        return len(names)


def sha256(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def package(player, target):
    if not player.is_dir() or target.is_relative_to(player):
        raise ValueError("Use a fresh Unity export and a ZIP outside the exported directory.")
    if target.exists() or (player / "UserData").exists():
        raise ValueError("Choose a new ZIP filename and an export that has not been launched.")
    named_release = re.fullmatch(RELEASE_FILENAME, target.name)
    if not named_release:
        raise ValueError("Use the ZIP filename MeowDeep-Win64-prerelease-N.zip.")
    tag = named_release[1]
    version_stamp = player / VERSION_STAMP
    if not version_stamp.is_file():
        raise ValueError(f"Build the Windows Player with -PrereleaseTag {tag} before packaging.")
    with (player / PLAYER_SETTINGS).open("rb") as settings:
        validate_version(version_stamp.read_bytes(), settings, tag)

    target.parent.mkdir(parents=True, exist_ok=True)
    files = {p.relative_to(player).as_posix(): p for p in player.rglob("*") if p.is_file()}
    files.pop(FISHNET_BUILD_MARKER, None)
    files = {name: path for name, path in files.items() if not diagnostics(name)}
    validate_names(files, russian_only=True)
    with tempfile.TemporaryDirectory(prefix="meowdeep-release-", dir=target.parent) as scratch:
        work = Path(scratch)
        files[PLAYER] = build_entry(files[PLAYER], work)
        archive = work / "candidate.zip"
        with ZipFile(archive, "x", compression=ZIP_DEFLATED, compresslevel=9) as bundle:
            for name, file in sorted(files.items()):
                bundle.write(file, name)
        validate_zip(archive, tag)
        archive.rename(target)
    print(f"{len(files)} files\nSHA-256 {sha256(target)}\n{target}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="verb", required=True)
    pack = sub.add_parser("pack")
    pack.add_argument("player", type=Path)
    pack.add_argument("zip", type=Path)
    verify = sub.add_parser("verify")
    verify.add_argument("zip", type=Path)
    verify.add_argument("downloaded", nargs="?", type=Path)
    verify.add_argument("--prerelease-tag")
    args = parser.parse_args()
    if args.verb == "pack":
        package(args.player.resolve(strict=True), args.zip.resolve())
        return
    if args.prerelease_tag is not None and not re.fullmatch(PRERELEASE_TAG, args.prerelease_tag):
        parser.error("--prerelease-tag must have the form prerelease-N")
    count = validate_zip(args.zip, args.prerelease_tag)
    digest = sha256(args.zip)
    if args.downloaded:
        if sha256(args.downloaded) != digest:
            raise ValueError("Downloaded ZIP differs from the local release.")
        validate_zip(args.downloaded, args.prerelease_tag)
    print(f"{count} verified files\nSHA-256 {digest}")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, struct.error, BadZipFile, subprocess.CalledProcessError) as error:
        sys.exit(str(error))

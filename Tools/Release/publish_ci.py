"""Publish and round-trip the CI-built Player through a commit-bound release draft."""
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

from package_win64 import sha256, validate_zip


def gh(*args):
    return subprocess.check_output(["gh", *args], text=True, encoding="utf-8").strip()


def verify_download(tag, archive):
    with tempfile.TemporaryDirectory() as tmp:
        gh("release", "download", tag, "--pattern", archive.name, "--dir", tmp)
        subprocess.run([sys.executable, str(Path(__file__).with_name("package_win64.py")),
                        "verify", str(archive), str(Path(tmp) / archive.name)], check=True)


def main():
    tag, commit = os.environ["RELEASE_TAG"], os.environ["GITHUB_SHA"]
    if not re.fullmatch(r"prerelease-[1-9][0-9]*", tag):
        raise ValueError("Expected prerelease-N")
    archive = Path("Build") / f"MeowDeep-Win64-{tag}.zip"
    validate_zip(archive)
    marker = f"<!-- meowdeep-build {commit} -->"
    notes = (f"{marker}\nWindows x64. Исходный коммит: {commit}.\n\n"
             f"SHA-256: `{sha256(archive)}`\n")
    if os.environ.get("RELEASE_NOTES"):
        notes += "\n" + os.environ["RELEASE_NOTES"] + "\n"
    pages = json.loads(gh("api", "--paginate", "--slurp", "repos/{owner}/{repo}/releases"))
    existing = next((r for page in pages for r in page if r["tag_name"] == tag), None)
    ref = subprocess.check_output(["git", "ls-remote", "origin", f"refs/tags/{tag}",
                                   f"refs/tags/{tag}^{{}}"], text=True).splitlines()
    if ref and (ref[-1].split()[0] != commit or existing is None):
        raise ValueError("Release tag already exists outside this build")
    if existing and (marker not in existing["body"] or existing["target_commitish"] != commit):
        raise ValueError("Release belongs to another build")
    if existing and not existing["draft"]:
        verify_download(tag, archive)
        return
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp) / "notes.md"
        path.write_text(notes, encoding="utf-8")
        if existing:
            gh("release", "edit", tag, "--notes-file", str(path))
        else:
            gh("release", "create", tag, "--draft", "--prerelease", "--target", commit,
               "--title", f"MeowDeep {tag}", "--notes-file", str(path))
    gh("release", "upload", tag, str(archive), "--clobber")
    verify_download(tag, archive)
    gh("release", "edit", tag, "--draft=false", "--prerelease")
    verify_download(tag, archive)
    url = gh("release", "view", tag, "--json", "url", "--jq", ".url")
    with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as out:
        print(f"[{tag}]({url}) · {commit}\n\nSHA-256: `{sha256(archive)}`", file=out)


if __name__ == "__main__":
    main()

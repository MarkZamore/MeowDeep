"""Location of the artists' working files outside the Unity repository."""
import os
from pathlib import Path


def artist_root(project):
    folder = Path(os.environ.get("MEOWDEEP_ART_SOURCE") or project.parent / "MeowDeep-ArtSource").resolve()
    if folder.is_relative_to(project.resolve()):
        raise ValueError("MEOWDEEP_ART_SOURCE must point outside the repository.")
    return folder


def artifact_models(project):
    root = project / "Game/Assets/MeowdeepArtifacts"
    return [root / name / (name + ".fbx") for name in ("Furnace", "Bell", "Jester", "Anchor", "Eye")]

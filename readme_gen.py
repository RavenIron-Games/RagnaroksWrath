"""Generated blocks for README.src.md (called by libs-Tools/readme-forge/forge_readme.py).

Every number here is read from the C# source, so the store page shows exactly what the DLL ships.
"""
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))

RUNE_SEALS = {
    "ᚺ": "the name: hail, the storm that breaks everything",
    "ᛞ": "what is new",
    "ᚾ": "what you need to know first",
    "ᛊ": "the seasons: the sun",
    "ᚦ": "the storms: Thor's thunder",
    "ᛇ": "the plague: the yew, poison that endures",
    "ᚲ": "the fire scars: the torch",
    "ᛒ": "the land that keeps score: growth",
    "ᛏ": "the land taking sides: justice",
    "ᚢ": "the nemesis: raw strength",
    "ᛜ": "the relics: a thing complete",
    "ᚨ": "the titles: a word spoken",
    "ᚠ": "the toolbox",
    "ᚷ": "multiplayer",
    "ᛗ": "other mods",
    "ᛚ": "the settings",
    "ᛟ": "the credits",
}


def _src(rel):
    with open(os.path.join(HERE, rel), encoding="utf-8-sig") as fh:
        return fh.read()


def settings(forge):
    """How many settings an owner can set: every Bind in ModConfig and ServerSyncSetup, less the layout stamp."""
    binds = re.compile(r"\.Bind\(")
    n = len(binds.findall(_src("RagnaroksWrath/Config/ModConfig.cs")))
    n += len(binds.findall(_src("RagnaroksWrath/Config/ServerSyncSetup.cs")))
    if "ConfigVersion = cfg.Bind(" not in _src("RagnaroksWrath/Config/ModConfig.cs"):
        raise SystemExit("readme_gen: the ConfigVersion stamp moved; recount settings()")
    return str(n - 1)

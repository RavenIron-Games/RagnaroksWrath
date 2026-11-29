#!/usr/bin/env python3
"""Fold the Ragnarok's Wrath release package (same rules as ThunderFeet's and DwarvenDefender's fold-package.py).

THE RULE (the owner, 2026-10-18): a RELEASE (plain Major.Minor.Patch) is ONE zip uploaded unchanged to Hexium AND
Thunderstore: HexiumDist/RagnaroksWrath-v<ver>.zip. A PRE-RELEASE (-alpha.N / -beta.N / -rc.N, manifest only) is
Hexium-only: HexiumDist/RagnaroksWrath-v<ver>-hexium.zip.

SOURCES (the repo root is the one source of truth; HexiumDist/ is staged from it at every fold and is gitignored)
    manifest.json, CHANGELOG.md, icon.png      at the repo root
    README.md                                  FORGED at every fold from README.src.md (README schema v3.1,
                                               ../libs-Tools/readme-forge/forge_readme.py); never edit it by hand
    RagnaroksWrath/bin/Release/RagnaroksWrath.dll + .pdb   from `dotnet build -c Release`

LAYOUT OF THE ZIP
    manifest.json, README.md, CHANGELOG.md, icon.png,
    plugins/RagnaroksWrath/RagnaroksWrath.dll + RagnaroksWrath.pdb (studio rule, 2026-11-20: the matching PDB ships)

    No LICENSE.md: this mod has never named a licence, and choosing one is the owner's call. Add LICENSE.md at the root
    and to ENTRIES the day one is chosen.

USAGE
    dotnet build RagnaroksWrath/RagnaroksWrath.csproj -c Release && python3 fold-package.py
    python3 fold-package.py --check-badges     ... and fetch every README badge once (200 + SVG)
    python3 fold-package.py --check-store      ... and ask Hexium and Thunderstore whether every pinned dependency exists
    python3 fold-package.py --check-store --hexium-only   ... for a zip going to Hexium alone (owner's call per release)
    python3 fold-package.py --out-dir DIR      write to DIR instead (trial builds)
    python3 fold-package.py --force            rebuild a zip that exists

An existing zip is left alone unless --force: an uploaded version is frozen; change anything that ships and bump the
version instead. The fold is deterministic (fixed timestamps and attributes).
"""
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import urllib.error
import urllib.request
import zipfile


def _libs_tools():
    for c in (os.environ.get("LIBS_TOOLS", ""), os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "libs-Tools"),
              os.path.expanduser("~/WubarrkCODING/libs-Tools")):
        if c and os.path.isfile(os.path.join(c, "pdb_match.py")):
            return os.path.abspath(c)
    raise SystemExit("libs-Tools/pdb_match.py not found (set LIBS_TOOLS)")


LIBS_TOOLS = _libs_tools()
sys.path.insert(0, LIBS_TOOLS)
from pdb_match import check as pdb_check  # noqa: E402

ROOT = os.path.dirname(os.path.abspath(__file__))
HEX = os.path.join(ROOT, "HexiumDist")
NAME = "RagnaroksWrath"
PROJECT = os.path.join(ROOT, NAME)
BUILT = os.path.join(PROJECT, "bin", "Release")
FORGE = os.path.join(LIBS_TOOLS, "readme-forge", "forge_readme.py")

STORE_FILES = ["manifest.json", "README.md", "CHANGELOG.md", "icon.png"]
PLUGIN_FILES = [f"plugins/{NAME}/{NAME}.dll", f"plugins/{NAME}/{NAME}.pdb"]
ENTRIES = STORE_FILES + PLUGIN_FILES
MAX_DESCRIPTION = 250   # Thunderstore's limit
PRE_RELEASE = r"-(alpha|beta|rc)\.[1-9][0-9]*"
CHECKS = 0   # every need() and every store lookup counts, so the summary has a true denominator


def md5(data):
    return hashlib.md5(data).hexdigest()


def read(path):
    with open(path, "rb") as fh:
        return fh.read()


def text(path):
    return read(path).decode("utf-8-sig") if os.path.isfile(path) else ""


def code_versions():
    csproj = re.search(r"<Version>([^<]+)</Version>", text(os.path.join(PROJECT, f"{NAME}.csproj")))
    plugin = re.search(r'PluginVersion\s*=\s*"([^"]+)"', text(os.path.join(PROJECT, f"{NAME}.cs")))
    return (csproj.group(1) if csproj else None, plugin.group(1) if plugin else None)


def newest_source():
    newest, which = 0.0, None
    for base, dirs, files in os.walk(PROJECT):
        dirs[:] = [d for d in dirs if d not in ("bin", "obj")]
        for f in files:
            if f.endswith((".cs", ".csproj")):
                t = os.path.getmtime(os.path.join(base, f))
                if t > newest:
                    newest, which = t, os.path.relpath(os.path.join(base, f), ROOT)
    return newest, which


def stage():
    """Copy the sources into HexiumDist/. Returns a list of problems (a missing source)."""
    problems = []
    os.makedirs(os.path.join(HEX, "plugins", NAME), exist_ok=True)
    for name in STORE_FILES:
        src = os.path.join(ROOT, name)
        if os.path.isfile(src):
            shutil.copyfile(src, os.path.join(HEX, name))
        else:
            problems.append(f"missing at the repo root: {name}")
    for ext in ("dll", "pdb"):
        src = os.path.join(BUILT, f"{NAME}.{ext}")
        if os.path.isfile(src):
            shutil.copyfile(src, os.path.join(HEX, "plugins", NAME, f"{NAME}.{ext}"))
        else:
            problems.append(f"no Release build output: {os.path.relpath(src, ROOT)} (dotnet build -c Release)")
    return problems


def validate():
    errors, notes = [], []
    global CHECKS

    def need(ok, message):
        global CHECKS
        CHECKS += 1
        if not ok:
            errors.append(message)

    csproj_version, plugin_version = code_versions()
    need(csproj_version and csproj_version == plugin_version,
         f"csproj <Version> ({csproj_version}) and PluginVersion ({plugin_version}) disagree")
    need(re.fullmatch(r"\d+\.\d+\.\d+", plugin_version or "") is not None,
         f"PluginVersion {plugin_version!r} must stay plain Major.Minor.Patch")

    for name in ENTRIES:
        need(os.path.isfile(os.path.join(HEX, name)), f"missing: HexiumDist/{name}")

    dll = os.path.join(BUILT, f"{NAME}.dll")
    if os.path.isfile(dll):
        # Test the build you ship: a DLL older than its source is not the code in this folder.
        t, which = newest_source()
        need(os.path.getmtime(dll) >= t, f"the Release DLL is older than {which}: rebuild (dotnet build -c Release)")
    for rel in PLUGIN_FILES:
        src, dst = os.path.join(BUILT, os.path.basename(rel)), os.path.join(HEX, rel)
        if os.path.isfile(src) and os.path.isfile(dst):
            need(md5(read(src)) == md5(read(dst)), f"HexiumDist/{rel} is not the Release build (stale copy)")
    staged_dll, staged_pdb = os.path.join(HEX, PLUGIN_FILES[0]), os.path.join(HEX, PLUGIN_FILES[1])
    if os.path.isfile(staged_dll) and os.path.isfile(staged_pdb):
        ok, msg = pdb_check(staged_dll, staged_pdb)
        need(ok, "PDB: " + msg)
        if ok:
            notes.append(msg)
        need(plugin_version is not None and plugin_version.encode("utf-16-le") in read(staged_dll),
             f"the staged DLL does not carry PluginVersion {plugin_version}")

    m = json.loads(text(os.path.join(HEX, "manifest.json")) or "{}")
    v = m.get("version_number") or ""
    need(m.get("name") == NAME, f"manifest name is {m.get('name')!r}, expected {NAME!r}")
    need(re.fullmatch(re.escape(csproj_version or "") + "(" + PRE_RELEASE + ")?", v) is not None,
         f"manifest version {v!r} does not match the plugin version {csproj_version}")
    need(len(m.get("description", "")) <= MAX_DESCRIPTION, f"description is over {MAX_DESCRIPTION} characters")
    need(bool(m.get("dependencies")), "manifest lists no dependencies")
    need(re.fullmatch(r"[A-Za-z0-9_]+", m.get("name") or "") is not None, "name may only hold letters, digits and _")
    need(m.get("website_url", "").startswith("https://"), "website_url must be https://")
    icon = read(os.path.join(HEX, "icon.png")) if os.path.isfile(os.path.join(HEX, "icon.png")) else b""
    need(icon[:8] == b"\x89PNG\r\n\x1a\n" and icon[16:24] == (256).to_bytes(4, "big") * 2, "icon.png must be a 256x256 PNG")

    readme = text(os.path.join(HEX, "README.md"))
    need(readme.startswith("<!-- README schema v3 -->\n<!-- README schema v3.1 -->"),
         "README lines 1-2 must be the schema v3 and v3.1 markers (forge it)")
    need("](#" not in readme and '<a href="#' not in readme, "README has jump links (stores break them)")
    need(re.search(r"!\[[^\]]*\]\((?!https://)", readme) is None, "README has an image without an https:// address")
    need(f"VERSION-{v.replace('-', '--')}-" in readme, f"README VERSION badge does not say {v}")
    need(f"NEW_IN_{v.replace('-', '--')}" in readme, f"README has no NEW IN {v} banner")
    need(f"## {v} " in text(os.path.join(HEX, "CHANGELOG.md")), f"CHANGELOG has no '## {v}' section")

    release = re.fullmatch(r"\d+\.\d+\.\d+", v) is not None
    notes.append("RELEASE: one zip for Hexium AND Thunderstore" if release
                 else "PRE-RELEASE: Hexium only (Thunderstore takes plain Major.Minor.Patch only)")
    return m, release, errors, notes


def check_store(manifest, hexium_only=False):
    """Every pinned dependency must resolve on both stores, or the install fails (CLAUDE.md, the dependency trap)."""
    global CHECKS
    errors = []
    for dep in manifest.get("dependencies", []):
        parts = dep.rsplit("-", 1)
        team, name = parts[0].split("-", 1)
        ver = parts[1]
        stores = [("Hexium", f"https://valheim.hexium.gg/api/experimental/package/{team}/{name}/{ver}/")]
        if not hexium_only:
            stores.append(("Thunderstore", f"https://thunderstore.io/api/experimental/package/{team}/{name}/{ver}/"))
        for store, url in stores:
            try:
                req = urllib.request.Request(url, headers={"User-Agent": "fold-package"})
                with urllib.request.urlopen(req, timeout=20) as r:
                    status = r.status
            except urllib.error.HTTPError as e:
                status = e.code
            except Exception as e:  # noqa: BLE001
                status = f"unreachable ({e.__class__.__name__})"
            CHECKS += 1
            print(f"    store: {store} {dep}: {status}")
            if status != 200:
                errors.append(f"{store} does not serve {dep} ({status})")
    return errors


def fold(out_path):
    tmp = out_path + ".tmp"
    with zipfile.ZipFile(tmp, "w", zipfile.ZIP_DEFLATED) as zf:
        for entry in ENTRIES:
            info = zipfile.ZipInfo(entry, date_time=(1980, 1, 1, 0, 0, 0))
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            zf.writestr(info, read(os.path.join(HEX, entry)))
    with zipfile.ZipFile(tmp) as zf:
        assert zf.testzip() is None, "zip integrity check failed"
        assert zf.namelist() == ENTRIES, f"unexpected entries: {zf.namelist()}"
        for entry in ENTRIES:
            assert zf.read(entry) == read(os.path.join(HEX, entry)), f"{entry} in the zip differs from the file on disk"
    os.replace(tmp, out_path)


def describe(path):
    with zipfile.ZipFile(path) as zf:
        m = json.loads(zf.read("manifest.json").decode("utf-8-sig"))
        dll = md5(zf.read(PLUGIN_FILES[0]))
        print(f"    {os.path.relpath(path, ROOT)}  {os.path.getsize(path):,} bytes  md5 {md5(read(path))}")
        for i in zf.infolist():
            print(f"      {i.file_size:>9,}  {i.filename}")
    print(f"    manifest: name={m['name']}  version={m['version_number']}  dependencies={', '.join(m['dependencies'])}")
    print(f"    inner DLL md5 {dll}")


def main(argv):
    force = "--force" in argv
    out_dir = None
    if "--out-dir" in argv:
        out_dir = os.path.abspath(argv[argv.index("--out-dir") + 1])
        os.makedirs(out_dir, exist_ok=True)

    forge = [sys.executable, "-I", FORGE, os.path.join(ROOT, "README.src.md"), os.path.join(ROOT, "README.md"),
             "--manifest", os.path.join(ROOT, "manifest.json"), "--code-root", PROJECT] \
        + (["--check-badges"] if "--check-badges" in argv else [])
    if subprocess.run(forge).returncode != 0:
        print("NOT FOLDING - the README did not forge")
        return 1
    shutil.rmtree(os.path.join(ROOT, "__pycache__"), ignore_errors=True)   # readme_gen.py's, left by the forge

    problems = stage()
    m, release, errors, notes = validate()
    errors = problems + errors
    if "--check-store" in argv:
        errors += check_store(m, hexium_only="--hexium-only" in argv)
    for note in notes:
        print("note:", note)
    checks = CHECKS + len(problems)
    if errors:
        print(f"NOT FOLDING - {len(errors)} failed of {checks} checks:")
        for e in errors:
            print("  -", e)
        return 1
    print(f"    0 failed of {checks} checks")

    v = m["version_number"]
    out_path = os.path.join(out_dir or HEX, f"{NAME}-v{v}.zip" if release else f"{NAME}-v{v}-hexium.zip")
    if os.path.exists(out_path) and not force:
        print(f"    {os.path.relpath(out_path, ROOT)} already exists - left alone (--force to rebuild; "
              "an uploaded version is frozen, bump the version instead)")
    else:
        fold(out_path)
        describe(out_path)
    if "--hexium-only" in argv:
        print("Hexium only for this release (owner's call): its pins were checked against Hexium alone.")
    else:
        print("Upload this same zip to Hexium AND Thunderstore." if release else "Pre-release: upload to Hexium only.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

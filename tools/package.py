"""Builds Talaria and packs the release ZIP that players and installers use.

    python tools/package.py [--ksp DIR] [--out DIR] [--allow-dirty]

Writes `Talaria-X.Y.Z.zip` and `Talaria-X.Y.Z.zip.sha256` to --out (default: bin\\package). The version is <Version> of
src/Directory.Build.props. The build goes to a temporary folder; nothing is copied into a game. --ksp is the install the
references come from (-p:KSPDir). Standard library only.
"""

import argparse
import hashlib
import os
import re
import struct
import subprocess
import sys
import tempfile
import time
import zipfile
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
PROPS = REPO / "src" / "Directory.Build.props"
PROJECT = REPO / "src" / "Talaria.UI" / "Talaria.UI.csproj"
VENDORED = REPO / "src" / "Talaria.UI" / "VENDORED.txt"
UNITY_HELPERS = VENDORED.with_name("UNITY-HELPERS-LICENSE.txt")
LIBRARIES = ["KodeUI", "KodeKit"]
DLLS = ["Talaria.dll", "Talaria.UI.dll"]


def fail(message):
    sys.exit(f"package.py: {message}")


def git(*args):
    result = subprocess.run(["git", "-C", str(REPO), *args], capture_output=True, encoding="utf-8", errors="replace")
    if result.returncode != 0:
        fail(f"git {args[0]} failed: {' '.join(result.stderr.split())}")
    return result.stdout.strip()


def read_version():
    found = re.search(r"<Version>\s*([^<]*?)\s*</Version>", PROPS.read_text(encoding="utf-8-sig"))
    if not found or not re.fullmatch(r"\d+\.\d+\.\d+", found.group(1)):
        fail(f"no <Version>X.Y.Z</Version> in {PROPS}")
    return found.group(1)


# What the comments in KodeUI say about where small pieces of it come from.
SMALL_PIECES = """\
Comments in the source code of KodeUI name the origin of these small pieces.

From Stack Overflow, whose contributions are under CC BY-SA; the version depends on the date of the contribution, see
https://stackoverflow.com/help/licensing:

- Touchable and VertiLinkLayoutGroup, by Fattie, modified:
  https://stackoverflow.com/questions/36888780/how-to-make-an-invisible-transparent-button-work
- WeightedRandomOne (in Unity-Helpers): https://stackoverflow.com/questions/56692/random-weighted-choice
- Shuffle (in Unity-Helpers): https://stackoverflow.com/questions/273313/randomize-a-listt-in-c-sharp

From Unity Answers:

- RectTransformExtensions:
  https://answers.unity.com/questions/1225118/solution-set-ui-recttransform-anchor-presets-from.html
- OrthographicBounds (in Unity-Helpers):
  http://answers.unity3d.com/questions/501893/calculating-2d-camera-bounds.html
- CopyComponent (in Unity-Helpers): http://answers.unity3d.com/questions/458207/copy-a-component-at-runtime.html"""


def read_licence(path):
    text = path.read_text(encoding="utf-8-sig").strip() if path.is_file() else ""
    if not text.startswith("The MIT License"):
        fail(f"{path} is missing, empty or not \"The MIT License\"")
    return text


def third_party_licences():
    found = re.search(r"^commit: ([0-9a-f]{40})\s*$", VENDORED.read_text(encoding="utf-8-sig"), re.MULTILINE)
    if not found:
        fail(f"no commit in {VENDORED}")
    parts = ["# Third-party licences",
             "Talaria.UI.dll includes these libraries, vendored from MechJeb2 (https://github.com/MuMech/MechJeb2) "
             f"at commit {found.group(1)}."]
    for library in LIBRARIES:
        parts += [f"## {library}", read_licence(VENDORED.parent / library / "LICENSE.md")]
    parts += ["## Unity-Helpers",
              "KodeUI includes files from Unity-Helpers (https://github.com/mikecann/Unity-Helpers).",
              read_licence(UNITY_HELPERS), "## Small pieces of code", SMALL_PIECES]
    return ("\n\n".join(parts) + "\n").encode("utf-8")


def build(folder, ksp):
    command = ["dotnet", "build", str(PROJECT), "-c", "Release", "--no-incremental", "-nologo", "-o", str(folder),
               "-p:CopyToKSP=false", "-p:CopyToMainKSP=false", "-p:UiAgent=false",
               "-p:DebugType=none", "-p:DebugSymbols=false", f"-p:PathMap={REPO}{os.sep}=/_/"]
    if ksp:
        command.append(f"-p:KSPDir={ksp.resolve()}")
    result = subprocess.run(command, cwd=REPO, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                            encoding="utf-8", errors="replace",
                            env={**os.environ, "DOTNET_CLI_UI_LANGUAGE": "en"})
    if result.returncode != 0 or re.search(r":\s*warning\b", result.stdout):
        print(result.stdout, flush=True)
    if result.returncode != 0:
        fail(f"dotnet build failed with exit code {result.returncode}")


def find_path(data, folders):
    """The first of the folders that the bytes mention (UTF-8 or UTF-16LE, any case, either slash), or None."""
    data = data.lower()
    for folder in folders:
        for text in (str(folder).replace("/", "\\"), str(folder).replace("\\", "/")):
            if any(text.encode(encoding).lower() in data for encoding in ("utf-8", "utf-16-le")):
                return text
    return None


def has_ui_agent(data):
    return any("UiAgent".encode(encoding) in data for encoding in ("utf-8", "utf-16-le"))


def file_version(data):
    """The file version from the DLL's Win32 version resource, or None."""
    start = data.find("VS_VERSION_INFO".encode("utf-16-le"))
    fixed = data.find(struct.pack("<I", 0xFEEF04BD), start) if start >= 0 else -1
    if fixed < 0:
        return None
    high, low = struct.unpack_from("<II", data, fixed + 8)
    return f"{high >> 16}.{high & 0xFFFF}.{low >> 16}.{low & 0xFFFF}"


def check_dll(name, data, version):
    found = find_path(data, [REPO, Path.home()])
    if found:
        fail(f"{name} contains the local path {found}")
    if name == "Talaria.UI.dll" and has_ui_agent(data):
        fail(f"{name} contains UiAgent, the agent of the automated UI tests")
    if file_version(data) != f"{version}.0":
        fail(f"{name} has file version {file_version(data)}, expected {version}.0")


def write_zip(path, files, timestamp):
    with zipfile.ZipFile(path, "w") as archive:
        for name, data in files.items():
            info = zipfile.ZipInfo(name, time.gmtime(timestamp)[:6])
            info.compress_type = zipfile.ZIP_DEFLATED
            archive.writestr(info, data)
    with zipfile.ZipFile(path) as archive:
        if archive.namelist() != list(files) or any(archive.read(name) != data for name, data in files.items()):
            fail("the ZIP read back differs from what was written")


def main():
    parser = argparse.ArgumentParser(description="Build Talaria and pack the release ZIP.")
    parser.add_argument("--ksp", type=Path, help="KSP install to take the references from")
    parser.add_argument("--out", type=Path, default=REPO / "bin" / "package", help="folder for the ZIP")
    parser.add_argument("--allow-dirty", action="store_true", help="pack although the tree has uncommitted changes")
    args = parser.parse_args()
    sys.stdout.reconfigure(errors="replace")

    version = read_version()
    if git("status", "--porcelain") and not args.allow_dirty:
        fail("the working tree is not clean; commit first or pass --allow-dirty")
    commit = git("rev-parse", "HEAD")
    timestamp = int(git("log", "-1", "--format=%ct"))
    licences = third_party_licences()
    print(f"Packing Talaria {version}, commit {commit}", flush=True)

    target = args.out.resolve() / f"Talaria-{version}.zip"
    checksum = target.with_name(target.name + ".sha256")
    partial = target.with_name(target.name + ".tmp")
    target.parent.mkdir(parents=True, exist_ok=True)
    # A ZIP of an earlier run must not pass for the result of a failed one.
    target.unlink(missing_ok=True)
    checksum.unlink(missing_ok=True)

    with tempfile.TemporaryDirectory(prefix="talaria-package-", ignore_cleanup_errors=True) as temporary:
        output = Path(temporary)
        build(output, args.ksp)
        files = {}
        for name in DLLS:
            data = (output / name).read_bytes()
            check_dll(name, data, version)
            files[f"GameData/Talaria/Plugins/{name}"] = data
        files["GameData/Talaria/Localization/KodeKit.cfg"] = (output / "KodeKit.cfg").read_bytes()
        files["GameData/Talaria/LICENSE"] = (REPO / "LICENSE").read_bytes()
        files["GameData/Talaria/THIRD-PARTY-LICENSES.md"] = licences

    try:
        write_zip(partial, files, timestamp)
        digest = hashlib.sha256(partial.read_bytes()).hexdigest()
        checksum.write_bytes(f"{digest}  {target.name}\n".encode("ascii"))
        partial.replace(target)
    finally:
        partial.unlink(missing_ok=True)
        if not target.exists():
            checksum.unlink(missing_ok=True)

    for name, data in files.items():
        print(f"{len(data):>10}  {name}")
    print(target)
    print(f"SHA-256 {digest}")


if __name__ == "__main__":
    main()

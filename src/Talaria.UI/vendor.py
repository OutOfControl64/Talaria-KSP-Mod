#!/usr/bin/env python3
"""
Vendors KodeUI and KodeKit into Talaria.UI from a MechJeb2 clone, pinned to one commit.

    python src/Talaria.UI/vendor.py <MechJeb2 clone> [--commit <sha>]

Both folders are read from the commit itself (git objects), not from the clone's working tree, so local edits
or another checkout in the clone cannot leak in. The only changes made to the sources are mechanical and listed in
VENDORED.txt: UTF-8 BOMs stripped, line endings as git checks them out here, and the localization key prefix
"#MechJeb_NewUI_" renamed to "#TalariaKodeKit_" (Talaria must work without MechJeb, whose localization holds those keys).
The English texts of the renamed keys are Talaria's own (the TEXTS table below, MIT like the project); the script writes
them into KodeKit.cfg, installed as GameData/Talaria/Localization/KodeKit.cfg. MechJeb2's localization is not read.
Running it twice gives the same files: never edit the vendored folders by hand, change this script instead.
"""

from __future__ import annotations

import argparse
import re
import shutil
import subprocess
import sys
from pathlib import Path

# the pin: MuMech/MechJeb2 dev
DEFAULT_COMMIT = "b3e30e0957a0458edbf99dc3b03bb51c3461332a"

# source folder in the clone -> folder next to this script
FOLDERS = {
    "MechJeb2.UI/KodeUI": "KodeUI",
    "MechJeb2.UI/KodeKit": "KodeKit",
}

# left out, with the reason recorded in VENDORED.txt
EXCLUDED = {
    "MechJeb2.UI/KodeKit/Agent/AgentServer.cs": "the agent bridge's local HTTP server; UiAgent.cs is called in process",
    "MechJeb2.UI/KodeKit/doc/": "the screenshots LAYOUTS.md shows (about 1 MB of JPGs); LAYOUTS.md stays",
}

OLD_PREFIX = "#MechJeb_NewUI_"
NEW_PREFIX = "#TalariaKodeKit_"

# Talaria's own English texts of the localization keys KodeKit uses (key without the prefix), under this
# project's MIT licence. A key the code names needs a text here, and every text here needs a use in the code.
TEXTS = {
    "BreadcrumbMore": "\u2026",
    "BreadcrumbMoreTip": "Show the hidden parts of the path.",
    "Cancel": "Cancel",
    "CanvasRemove": "Remove the selection",
    "ColorPresets": "Presets",
    "ColorRecent": "Recent",
    "ComboFilterHint": "Type to filter...",
    "ComboNoneChosen": "Nothing selected",
    "ComboRemoveChip": "Remove this item from the selection.",
    "FilePickerEmpty": "No files here",
    "FilePickerPath": "Folder",
    "FilePickerTitle": "Choose a file",
    "FilterNone": "No matches",
    "Form_Apply": "Apply",
    "Form_Defaults": "Defaults",
    "Form_Revert": "Revert",
    "KeyAltGr": "AltGr",
    "KeyLAlt": "LAlt",
    "KeyLCmd": "LCmd",
    "KeyLCtrl": "LCtrl",
    "KeyLShift": "LShift",
    "KeyLWin": "LWin",
    "KeyRAlt": "RAlt",
    "KeyRCmd": "RCmd",
    "KeyRCtrl": "RCtrl",
    "KeyRShift": "RShift",
    "KeyRWin": "RWin",
    "Label_EmptyRow": "Empty row",
    "Label_FollowEnd": "Follow the end",
    "Label_Status": "Status",
    "ListEmpty": "Nothing to show",
    "ListFailed": "Loading this list did not work",
    "ListLoading": "Loading...",
    "Menu_Close": "Close",
    "Meter_Busy": "<<1>>: working",
    "Meter_BusyText": "...",
    "Meter_Fair": "fair",
    "Meter_Good": "good",
    "Meter_High": "high",
    "Meter_HighBound": "high above <<1>>",
    "Meter_Low": "low",
    "Meter_LowBound": "low below <<1>>",
    "Meter_Mid": "in range",
    "Meter_Missing": "n/a",
    "Meter_NotAvailable": "<<1>>: no value",
    "Meter_OffScale": "outside the scale",
    "Meter_Poor": "poor",
    "Meter_Reading": "<<1>>: <<2>>",
    "Meter_Scale": "on a scale from <<1>> to <<2>>",
    "Meter_ZoneRated": "<<1>>, <<2>>",
    "OK": "OK",
    "Palette": "Command palette",
    "PaletteCantRun": "it cannot run right now",
    "PaletteCommands": "Commands",
    "PaletteConfirm": "Press Enter or click again to run: <<1>>",
    "PaletteFieldHint": "Type to find a command...",
    "PaletteKeys": "Arrow keys to pick a command, Enter to start it, Esc to leave",
    "PaletteNoMatch": "No matching commands",
    "PaletteSearch": "Search commands",
    "PaletteUnavailable": "<<1>> is unavailable: <<2>>",
    "PipsLabelledOf": "<<3>>: <<1>> of <<2>>",
    "PipsOf": "<<1>> of <<2>>",
    "Redo_tooltip": "Redo the change you have just undone in this window.",
    "ScrollNewLines": "New lines",
    "ShortcutAlt": "Right Alt and AltGr cannot be used in a shortcut.",
    "ShortcutKspBinding": "KSP already uses <<1>> for: <<2>>",
    "ShortcutKspKey": "KSP already uses <<1>>.",
    "ShortcutMissing": "missing window <<1>>",
    "ShortcutNoKey": "No key has been chosen.",
    "ShortcutNotAKey": "<<1>> cannot be the main key of a shortcut.",
    "ShortcutSystem": "Shortcuts with Command or Windows are left to your computer.",
    "ShortcutTaken": "<<1>> is already bound to: <<2>>",
    "ShortcutUiKey": "<<1>> is reserved for windows and dialogs.",
    "SplitButtonMore": "More actions",
    "TimeField_Day": "Day",
    "TimeField_Hour": "Hour",
    "TimeField_Minute": "Minute",
    "TimeField_Second": "Second",
    "TimeField_Year": "Year",
    "Undo_tooltip": "Undo the last change in this window.",
}

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
LOCALIZATION_OUT = HERE / "KodeKit.cfg"
RECORD = HERE / "VENDORED.txt"

BOM = b"\xef\xbb\xbf"
KEY_LITERAL = re.compile(r'"(' + re.escape(OLD_PREFIX) + r'[A-Za-z0-9_]*)"(\s*\+)?')


def git(clone: Path, *args: str, binary: bool = False):
    out = subprocess.run(["git", "-C", str(clone), *args], check=True, capture_output=True).stdout
    return out if binary else out.decode("utf-8").strip()


def read_blobs(clone: Path, shas: list[str]) -> dict[str, bytes]:
    """All blobs in one git cat-file --batch call."""
    proc = subprocess.run(["git", "-C", str(clone), "cat-file", "--batch"], check=True, capture_output=True,
                          input=("\n".join(shas) + "\n").encode("ascii"))
    data, pos, blobs = proc.stdout, 0, {}
    for sha in shas:
        eol = data.index(b"\n", pos)
        header = data[pos:eol].split()
        if len(header) != 3 or header[1] != b"blob":
            raise SystemExit(f"cat-file: unexpected header {data[pos:eol]!r} for {sha}")
        size = int(header[2])
        blobs[sha] = data[eol + 1:eol + 1 + size]
        pos = eol + 1 + size + 1
    return blobs


def checkout_eol(repo: Path) -> bytes:
    """The line ending git writes into this working tree (no .gitattributes here: core.autocrlf decides)."""
    r = subprocess.run(["git", "-C", str(repo), "config", "core.autocrlf"], capture_output=True)
    return b"\r\n" if r.stdout.decode().strip().lower() == "true" else b"\n"


def is_binary(content: bytes) -> bool:
    # git's own test: a NUL in the first 8000 bytes
    return b"\0" in content[:8000]


def to_text(content: bytes, eol: bytes) -> tuple[bytes, bool]:
    had_bom = content.startswith(BOM)
    if had_bom:
        content = content[len(BOM):]
    content = content.replace(b"\r\n", b"\n").replace(b"\r", b"\n")
    return content.replace(b"\n", eol), had_bom


def code_traces(text: str) -> list[tuple[int, str]]:
    """Lines that still name MechJeb outside a comment (a constant, a log tag): listed, not changed."""
    found = []
    for n, line in enumerate(text.splitlines(), 1):
        i = line.find("MechJeb")
        if i < 0:
            continue
        before = line[:i]
        if "//" in before or before.lstrip().startswith(("*", "/*")):
            continue
        found.append((n, line.strip()))
    return found


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("clone", type=Path, help="a MechJeb2 clone that has the commit")
    ap.add_argument("--commit", default=DEFAULT_COMMIT, help="commit to take (default: the pin)")
    args = ap.parse_args()

    clone = args.clone.resolve()
    sha = git(clone, "rev-parse", "--verify", "--quiet", args.commit + "^{commit}")
    if not sha:
        raise SystemExit(f"{args.commit} is not a commit in {clone}")
    if len(args.commit) == 40 and sha != args.commit.lower():
        raise SystemExit(f"{args.commit} resolved to {sha}")
    remote = git(clone, "remote", "get-url", "origin")
    commit_date = git(clone, "show", "-s", "--format=%cI", sha)
    eol = checkout_eol(REPO)
    eol_name = "CRLF" if eol == b"\r\n" else "LF"

    # the files of the commit: mode type sha<TAB>path, NUL-separated
    listing = git(clone, "ls-tree", "-r", "-z", "--full-tree", sha, "--", *FOLDERS, binary=True)
    entries, left_out = [], []
    for item in listing.split(b"\0"):
        if not item:
            continue
        meta, path = item.decode("utf-8").split("\t", 1)
        _, kind, blob = meta.split()
        if any(path.startswith(x) for x in EXCLUDED):
            left_out.append(path)
            continue
        if kind != "blob":
            raise SystemExit(f"{path}: {kind} entries are not handled")
        entries.append((path, blob))
    if not entries:
        raise SystemExit(f"nothing under {', '.join(FOLDERS)} at {sha}")

    blobs = read_blobs(clone, sorted({b for _, b in entries}))

    counts = {dest: 0 for dest in FOLDERS.values()}
    bom_files, renamed_files, renamed_total = [], [], 0
    literals: dict[str, bool] = {}  # key literal -> used as a prefix ("...Key" + name)
    traces = []
    outputs: list[tuple[str, bytes]] = []  # written only after the texts check
    for path, blob in sorted(entries):
        src_folder = next(f for f in FOLDERS if path.startswith(f + "/"))
        rel = FOLDERS[src_folder] + path[len(src_folder):]
        content = blobs[blob]
        if not is_binary(content):
            content, had_bom = to_text(content, eol)
            if had_bom:
                bom_files.append(rel)
            text = content.decode("utf-8")
            if rel.endswith(".cs"):
                for m in KEY_LITERAL.finditer(text):
                    literals[m.group(1)] = literals.get(m.group(1), False) or bool(m.group(2))
            n = text.count(OLD_PREFIX)
            if n:
                text = text.replace(OLD_PREFIX, NEW_PREFIX)
                renamed_files.append(rel)
                renamed_total += n
            if rel.endswith(".cs"):
                traces += [(rel, ln, s) for ln, s in code_traces(text)]
            content = text.encode("utf-8")
        outputs.append((rel, content))
        counts[FOLDERS[src_folder]] += 1

    # every key the code names needs a text: a literal is a key (and its "_tooltip" twin, which a label's key finds
    # its description by), or a prefix when the code appends to it
    wanted, missing = set(), []
    for lit, prefix in sorted(literals.items()):
        name = lit[len(OLD_PREFIX):]
        if prefix:
            hits = [k for k in TEXTS if k.startswith(name)]
            wanted.update(hits)
            if not hits:
                missing.append(name + "*")
            continue
        if name in TEXTS:
            wanted.add(name)
        else:
            missing.append(name)
        if name + "_tooltip" in TEXTS:
            wanted.add(name + "_tooltip")
    unused = sorted(set(TEXTS) - wanted)
    if missing or unused:
        raise SystemExit("TEXTS does not match the keys the code names; nothing was changed.\n"
                         f"  named in the code, no text: {', '.join(missing) or 'none'}\n"
                         f"  text that no code uses: {', '.join(unused) or 'none'}")

    for dest in FOLDERS.values():
        shutil.rmtree(HERE / dest, ignore_errors=True)
    for rel, content in outputs:
        out = HERE / rel
        out.parent.mkdir(parents=True, exist_ok=True)
        out.write_bytes(content)

    lines = [
        "// Generated by src/Talaria.UI/vendor.py: do not edit. The English texts of the localization keys",
        "// KodeKit uses: Talaria's own, under the project's MIT licence, from the TEXTS table in vendor.py.",
        "Localization",
        "{",
        "\ten-us",
        "\t{",
    ]
    lines += [f"\t\t{NEW_PREFIX}{k} = {TEXTS[k]}" for k in sorted(wanted)]
    lines += ["\t}", "}", ""]
    LOCALIZATION_OUT.parent.mkdir(parents=True, exist_ok=True)
    LOCALIZATION_OUT.write_bytes("\n".join(lines).encode("utf-8").replace(b"\n", eol))

    rec = [
        "Vendored by vendor.py (python src/Talaria.UI/vendor.py <MechJeb2 clone> [--commit <sha>]).",
        "Do not edit KodeUI/ or KodeKit/ by hand: change the script and run it again.",
        "",
        f"source repository: {remote}",
        f"commit: {sha}",
        f"commit date: {commit_date}",
        "",
        "taken:",
    ]
    rec += [f"  {src} -> {dest} ({counts[dest]} files)" for src, dest in FOLDERS.items()]
    rec += ["", "left out:"]
    for prefix, why in EXCLUDED.items():
        names = [p[len(prefix):] for p in left_out if p.startswith(prefix)]
        listed = ", ".join(names) if len(names) <= 5 else f"{len(names)} files"
        rec.append(f"  {prefix} ({listed}): {why}" if prefix.endswith("/") else f"  {prefix}: {why}")
    rec += [
        "",
        "changes (mechanical, by this script):",
        f"  UTF-8 BOM stripped: {len(bom_files)} files",
        f"  line endings: {eol_name} (as git checks them out here)",
        f"  {OLD_PREFIX} -> {NEW_PREFIX}: {renamed_total} occurrences in {len(renamed_files)} files",
        "",
        f"localization: {LOCALIZATION_OUT.name} (installed in GameData/Talaria/Localization), {len(wanted)} keys",
        "  texts: Talaria's own, under the project's MIT licence, from the TEXTS table in vendor.py",
        "",
        "MechJeb left in code (outside comments; kept as it is):",
    ]
    rec += [f"  {rel}:{ln}: {s}" for rel, ln, s in traces] or ["  none"]
    rec.append("")
    RECORD.write_bytes("\n".join(rec).encode("utf-8").replace(b"\n", eol))

    print(f"{sha[:8]}: {sum(counts.values())} files, {len(wanted)} keys, "
          f"{len(traces)} MechJeb traces in code")
    return 0


if __name__ == "__main__":
    sys.exit(main())

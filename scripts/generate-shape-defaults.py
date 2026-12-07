#!/usr/bin/env python3
"""Regenerate Data/shape-defaults.csv from an Icon Sticker reference dump.

Joins each circle/rectangle reference entry to an app slot by the entry's
menu hash: the reference menu sections carry the same hashes the app carries
in bundled default PNG filenames (editor/defaults/<gender>/<agent>/<skin>/
<skin>.<hash>[.crop].png) and Data/legacy-defaults.csv. Rows whose (agent,
skin) does not exist in the app roster are skipped; reference quirks (empty
hashes, typo'd sections, uppercase hashes) are normalized or skipped.

Usage: python3 scripts/generate-shape-defaults.py <reference-dir> [repo-root] [output]
"""

import argparse
import csv
import ntpath
import pathlib
import re
import struct
from collections import defaultdict

MENU_INIS = [
    "Icon Sticker (Character Menu)/Character_Menu.ini",
    "Icon Sticker (Character Menu)/Character_Menu_Skin.ini",
]
KIND_INIS = [
    ("Icon Sticker (Rect&Circle)/Circle.ini", "circle", "Icon Sticker (Rect&Circle)/Circle"),
    ("Icon Sticker (Rect&Circle)/Circle_Skin.ini", "circle", "Icon Sticker (Rect&Circle)/Circle"),
    ("Icon Sticker (Rect&Circle)/Small_Rectangle.ini", "rectangle", "Icon Sticker (Rect&Circle)/Small_Rectangle"),
    ("Icon Sticker (Rect&Circle)/Small_Rectangle_Skin.ini", "rectangle", "Icon Sticker (Rect&Circle)/Small_Rectangle"),
]
KIND_PREFIX = {"circle": "TextureOverrideCircle", "rectangle": "TextureOverrideSmallRectangle"}
MENU_SECTION = "TextureOverrideCharacterMenu"
HASH = re.compile(r"[0-9a-f]{8}")


def parse_ini(path):
    sections, current = {}, None
    text = pathlib.Path(path).read_text(encoding="utf-8-sig")
    for line in text.splitlines():
        line = line.strip()
        header = re.match(r"\[(.+?)\]", line)
        if header:
            current = sections[header.group(1)] = {}
        elif current is not None and "=" in line and not line.startswith(";"):
            key, value = line.split("=", 1)
            current[key.strip()] = value.strip()
    return sections


def normalize_skin(skin):
    # Mirrors DefaultIcons.NormalizeSkinId: skin-7 -> skin7.
    if skin.startswith("skin-") and len(skin) > 5 and skin[5:].isdigit():
        return f"skin{skin[5:]}"
    return skin


def app_menu_hashes(repo_root):
    hashes = defaultdict(set)
    defaults = pathlib.Path(repo_root, "editor", "defaults")
    for png in defaults.rglob("*.png"):
        parts = png.relative_to(defaults).parts
        match = re.search(r"\.([0-9a-fA-F]{8})(?:\..+)?\.png$", png.name)
        if len(parts) == 4 and match:
            hashes[match.group(1).lower()].add((parts[1], normalize_skin(parts[2])))
    legacy = pathlib.Path(repo_root, "Data", "legacy-defaults.csv")
    for row in csv.reader(legacy.open(encoding="utf-8")):
        if len(row) >= 5:
            hashes[row[1].lower()].add((row[3], normalize_skin(row[4])))
    return hashes


def dds_dimensions(path):
    with open(path, "rb") as header_file:
        header = header_file.read(32)
    # DDS stores height at 12 and width at 16 (DdsHeader in Core/DdsWriter.cs).
    height = struct.unpack("<I", header[12:16])[0]
    width = struct.unpack("<I", header[16:20])[0]
    return width, height


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reference", type=pathlib.Path, help="Icon Sticker reference dump folder")
    parser.add_argument("repo_root", type=pathlib.Path, nargs="?",
                        default=pathlib.Path(__file__).resolve().parent.parent)
    parser.add_argument("output", type=pathlib.Path, nargs="?", default=None)
    args = parser.parse_args()
    output = args.output or args.repo_root / "Data" / "shape-defaults.csv"

    by_hash = app_menu_hashes(args.repo_root)
    menu_sections = {}
    for ini in MENU_INIS:
        for name, values in parse_ini(args.reference / ini).items():
            if name.startswith(MENU_SECTION):
                for slot in by_hash.get(values.get("hash", "").lower(), ()):
                    menu_sections.setdefault(name, set()).add(slot)
    if not menu_sections:
        parser.exit(1, f"No menu entries joined the app roster in {args.reference}")

    rows = []
    for ini, shape, texture_folder in KIND_INIS:
        sections = parse_ini(args.reference / ini)
        prefix = KIND_PREFIX[shape]
        for name, values in sections.items():
            if not name.startswith(prefix):
                continue
            digest = values.get("hash", "").lower()
            if not HASH.fullmatch(digest):
                continue  # empty or malformed hash: a reserved slot, nothing to carry.
            resource = sections.get(values.get("this", ""), {})
            filename = resource.get("filename", "").replace("\\", "/")
            texture = (pathlib.Path(args.reference / texture_folder) / ntpath.basename(filename)
                       if filename else None)
            dimensions = dds_dimensions(texture) if texture and texture.is_file() else None
            if dimensions is None:
                continue  # texture not in the dump: the row carries no dimensions.
            for agent, skin in sorted(menu_sections.get(MENU_SECTION + name[len(prefix):], ())):
                rows.append((digest, agent, skin, shape, *dimensions))

    rows.sort()
    with output.open("w", encoding="utf-8", newline="\n") as handle:
        csv.writer(handle, lineterminator="\n").writerows(rows)
    print(f"{output}: {len(rows)} rows, {len({(r[1], r[2]) for r in rows})} slots")


if __name__ == "__main__":
    main()

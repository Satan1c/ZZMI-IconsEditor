#!/usr/bin/env python3
"""Package a portrait set or the profile avatars as a release ZIP.

Entries sit at the ZIP root (sources/... or profile-avatars/...).
That lets the archive be imported in the app or extracted straight into its editor folder.
"""

import argparse
import json
import re
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

SOURCES_ROOT = "sources/"
AVATARS_ROOT = "profile-avatars/"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
SEGMENT = re.compile(r"[A-Za-z0-9][A-Za-z0-9._-]{0,127}")
RESERVED_NAMES = {"CON", "PRN", "AUX", "NUL"}
RESERVED_NUMBERED = ("COM", "LPT")
# The importer matches these folders case-insensitively.
REJECTED_SOURCE_FOLDERS = ("custom", "mindscape")
# Fixed metadata keeps the archive byte-identical between runs.
ZIP_TIMESTAMP = (1980, 1, 1, 0, 0, 0)
ZIP_FILE_MODE = 0o100644 << 16
ZIP_UNIX = 3
# The importer's limits (ReleasePackImport, ArchiveFiles, Crop.MaxImportBytes, BoundedRead.MaxDataFileBytes).
MANIFEST_NAME = SOURCES_ROOT + "slots.json"
MAX_FILE_BYTES = 40 * 1024 * 1024
MAX_MANIFEST_BYTES = 16 * 1024 * 1024
MAX_ENTRIES = 4096
MAX_PACK_BYTES = 512 * 1024 * 1024
SLOT_PATH = re.compile(
    r"(?:female|male|unknown)/[A-Za-z0-9][A-Za-z0-9_-]*/[A-Za-z0-9][A-Za-z0-9_-]*/"
    r"[A-Za-z0-9][A-Za-z0-9_-]*\.(?:menu|circle|rectangle)\.[0-9A-Fa-f]{8}"
    r"(?:\.([+-]?[0-9]+)_([+-]?[0-9]+)_([+-]?[0-9]+)_([+-]?[0-9]+))?\.(?i:png)"
)


def valid_segment(part):
    """Mirror ReleasePackImport.ValidSegment so the importer never rejects a pack."""
    if SEGMENT.fullmatch(part) is None or part.endswith("."):
        return False

    stem = part.split(".", 1)[0].upper()
    numbered = len(stem) == 4 and stem[3] in "0123456789" and stem.startswith(RESERVED_NUMBERED)
    return stem not in RESERVED_NAMES and not numbered


def reject_case_duplicates(names):
    seen = set()
    for name in names:
        if name.lower() in seen:
            raise ValueError(f"Paths differ only by case: {name}")
        seen.add(name.lower())


def source_paths(directory, manifest):
    if not isinstance(manifest, dict) or not manifest:
        raise ValueError("slots.json must contain at least one slot")

    paths = set()
    for key, entry in manifest.items():
        match = SLOT_PATH.fullmatch(key)
        if match is None:
            raise ValueError(f"Invalid slot path: {key}")
        if match[1] is not None:
            left, top, right, bottom = map(int, match.groups())
            if right <= left or bottom <= top or any(
                not -(2**31) <= value < 2**31 for value in (left, top, right, bottom)
            ):
                raise ValueError(f"Invalid crop coordinates: {key}")

        width, height = entry["width"], entry["height"]
        if (
            type(width) is not int or type(height) is not int
            or min(width, height) <= 0 or width * height > 64_000_000
        ):
            raise ValueError(f"Invalid slot dimensions: {key}")

        source = entry["source"]
        parts = source.split("/")
        if (
            (len(parts) > 1 and parts[0].lower() in REJECTED_SOURCE_FOLDERS)
            or not all(map(valid_segment, parts))
            or not source.endswith(".png")
        ):
            raise ValueError(f"Invalid portrait path: {source}")

        path = directory.joinpath(*parts)
        if path.resolve() != path:
            raise ValueError(f"Portrait path contains a symbolic link: {source}")
        with path.open("rb") as image:
            if image.read(8) != PNG_SIGNATURE:
                raise ValueError(f"Invalid portrait PNG: {source}")
        paths.add(source)
    reject_case_duplicates(sorted(paths))
    return sorted(paths)


def avatar_paths(directory):
    paths = sorted(directory.iterdir())
    if not paths:
        raise ValueError("The avatar folder is empty")

    for path in paths:
        if not valid_segment(path.name) or not path.name.endswith(".webp"):
            raise ValueError(f"Invalid avatar name: {path.name}")
        if path.is_symlink() or not path.is_file():
            raise ValueError(f"Avatar must be a regular file: {path.name}")
        with path.open("rb") as image:
            header = image.read(12)
        if header[:4] != b"RIFF" or header[8:] != b"WEBP":
            raise ValueError(f"Invalid avatar WebP: {path.name}")
    reject_case_duplicates(path.name for path in paths)
    return paths


def portrait_entries(directory):
    manifest = directory / "slots.json"
    if manifest.is_symlink():
        raise ValueError("slots.json must be a regular file")

    data = manifest.read_bytes()
    sources = source_paths(directory, json.loads(data))
    entries = [(SOURCES_ROOT + manifest.name, data)]
    entries += [(SOURCES_ROOT + source, directory / source) for source in sources]
    return entries


def avatar_entries(directory):
    return [(AVATARS_ROOT + path.name, path) for path in avatar_paths(directory)]


def entry_size(content):
    return len(content) if isinstance(content, bytes) else content.stat().st_size


def check_limits(entries):
    """Reject a pack the importer would refuse, before any output is written."""
    if len(entries) > MAX_ENTRIES:
        raise ValueError(f"Too many entries: {len(entries)} (limit {MAX_ENTRIES})")

    total = 0
    for name, content in entries:
        size = entry_size(content)
        limit = MAX_MANIFEST_BYTES if name == MANIFEST_NAME else MAX_FILE_BYTES
        if size <= 0 or size > limit:
            raise ValueError(f"{name}: {size} bytes is outside 1..{limit}")
        total += size

    if total > MAX_PACK_BYTES:
        raise ValueError(f"Pack is {total} bytes uncompressed (limit {MAX_PACK_BYTES})")


def write_entries(archive, entries):
    for name, content in sorted(entries, key=lambda entry: entry[0]):
        info = ZipInfo(name, ZIP_TIMESTAMP)
        info.compress_type = ZIP_DEFLATED
        info.create_system = ZIP_UNIX
        info.external_attr = ZIP_FILE_MODE
        archive.writestr(info, content if isinstance(content, bytes) else content.read_bytes())


def package(entries, output):
    check_limits(entries)
    with TemporaryDirectory(dir=output.parent) as temporary:
        archive_path = Path(temporary) / output.name
        with ZipFile(archive_path, "w") as archive:
            write_entries(archive, entries)
        if archive_path.stat().st_size > MAX_PACK_BYTES:
            raise ValueError(f"The ZIP exceeds {MAX_PACK_BYTES} bytes")
        archive_path.replace(output)
    print(f"{output}: {len(entries)} entries")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path, help="Folder containing slots.json and the full portrait PNGs, or the avatar WebPs with --avatars")
    parser.add_argument("output", type=Path, help="Destination ZIP")
    parser.add_argument("--avatars", action="store_true", help="Package the profile-avatars folder instead of a portrait set")
    args = parser.parse_args()
    try:
        directory = args.input.resolve()
        entries = avatar_entries(directory) if args.avatars else portrait_entries(directory)
        package(entries, args.output)
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()

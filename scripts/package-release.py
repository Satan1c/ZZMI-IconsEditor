#!/usr/bin/env python3
"""Package the shared portrait manifest and full PNGs for a release."""

import argparse
import json
import re
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile

SOURCES_ROOT = "ZZMI-IconsEditor/editor/sources/"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
SLOT_PATH = re.compile(
    r"(?:female|male|unknown)/[A-Za-z0-9][A-Za-z0-9_-]*/[A-Za-z0-9][A-Za-z0-9_-]*/"
    r"[A-Za-z0-9][A-Za-z0-9_-]*\.(?:menu|circle|rectangle)\.[0-9A-Fa-f]{8}"
    r"(?:\.([+-]?[0-9]+)_([+-]?[0-9]+)_([+-]?[0-9]+)_([+-]?[0-9]+))?\.(?i:png)"
)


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
            parts[0].lower() == "custom"
            or any(part in ("", ".", "..") or "\\" in part or ":" in part for part in parts)
            or not source.lower().endswith(".png")
        ):
            raise ValueError(f"Invalid portrait path: {source}")

        path = directory.joinpath(*parts)
        if path.resolve() != path:
            raise ValueError(f"Portrait path contains a symbolic link: {source}")
        with path.open("rb") as image:
            if image.read(8) != PNG_SIGNATURE:
                raise ValueError(f"Invalid portrait PNG: {source}")
        paths.add(source)
    return sorted(paths)


def package(directory, output):
    manifest = directory / "slots.json"
    if manifest.is_symlink():
        raise ValueError("slots.json must be a regular file")
    data = manifest.read_bytes()
    sources = source_paths(directory, json.loads(data))
    with TemporaryDirectory(dir=output.parent) as temporary:
        archive_path = Path(temporary) / output.name
        with ZipFile(archive_path, "w", compression=ZIP_DEFLATED) as archive:
            archive.writestr(SOURCES_ROOT + manifest.name, data)
            for source in sources:
                archive.write(directory / source, SOURCES_ROOT + source)
        archive_path.replace(output)
    print(f"{output}: {len(sources)} full portraits")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sources", type=Path, help="Folder containing slots.json and the full portrait PNGs")
    parser.add_argument("output", type=Path, help="Destination shared image ZIP")
    args = parser.parse_args()
    try:
        package(args.sources.resolve(), args.output)
    except (OSError, ValueError, KeyError, TypeError, AttributeError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()

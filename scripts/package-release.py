#!/usr/bin/env python3
"""Add the default portraits to a platform build ZIP."""

import argparse
import shutil
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import BadZipFile, ZIP_DEFLATED, ZipFile

PACKAGE_ROOT = "ZZMI-IconsEditor/"
DEFAULTS_ROOT = PACKAGE_ROOT + "editor/defaults/"


def default_portraits(directory):
    portraits = sorted(path for path in directory.rglob("*") if path.suffix.lower() == ".png")
    if not portraits:
        raise ValueError(f"No default portraits found in {directory}")
    for path in portraits:
        if len(path.relative_to(directory).parts) != 4 or not path.is_file() or path.resolve() != path:
            raise ValueError(f"Invalid default portrait path: {path}")
    return portraits


def package(build, defaults, output):
    portraits = default_portraits(defaults)
    with TemporaryDirectory(dir=output.parent) as directory:
        archive_path = Path(directory) / output.name
        shutil.copyfile(build, archive_path)

        with ZipFile(archive_path, "a", compression=ZIP_DEFLATED) as archive:
            names = archive.namelist()
            if not names or any(not name.startswith(PACKAGE_ROOT) for name in names):
                raise ValueError(f"The build ZIP must have a {PACKAGE_ROOT} root")
            if any(name.casefold().startswith(DEFAULTS_ROOT.casefold()) for name in names):
                raise ValueError("The build ZIP already contains defaults")

            for portrait in portraits:
                archive.write(portrait, DEFAULTS_ROOT + portrait.relative_to(defaults).as_posix())

        archive_path.replace(output)

    print(f"{output}: {len(portraits)} default portraits")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("build", type=Path, help="Base build ZIP")
    parser.add_argument("defaults", type=Path, help="Directory containing the default PNG tree")
    parser.add_argument("output", type=Path, help="Destination release ZIP")
    args = parser.parse_args()
    try:
        package(args.build, args.defaults.resolve(), args.output)
    except (BadZipFile, OSError, ValueError) as error:
        parser.exit(1, f"{error}\n")


if __name__ == "__main__":
    main()

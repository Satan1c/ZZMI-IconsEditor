#!/usr/bin/env python3
"""Check that every language pack matches the English messages and manifests are valid JSON."""

import csv
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TEXT_DIR = ROOT / "Text"
REFERENCE = "en"
PLACEHOLDER = re.compile(r"\{([A-Za-z_][A-Za-z0-9_]*)\}")
OPTIONAL_KEY = re.compile(r"^(character|skin)\.")


def read_messages(path):
    with path.open(encoding="utf-8", newline="") as handle:
        return {row["key"]: row["text"] or "" for row in csv.DictReader(handle)}


def placeholders(text):
    return set(PLACEHOLDER.findall(text))


def compare_pack(reference, pack):
    problems = []
    missing = sorted(
        key for key in reference.keys() - pack.keys() if not OPTIONAL_KEY.match(key)
    )
    extra = sorted(pack.keys() - reference.keys())
    if missing:
        problems.append(f"missing keys: {', '.join(missing)}")
    if extra:
        problems.append(f"extra keys: {', '.join(extra)}")

    for key in sorted(reference.keys() & pack.keys()):
        expected = placeholders(reference[key])
        actual = placeholders(pack[key])
        if expected != actual:
            problems.append(
                f"{key}: placeholders {sorted(actual)} differ from {REFERENCE} {sorted(expected)}"
            )
    return problems


def check_manifest(path):
    try:
        json.loads(path.read_text(encoding="utf-8"))
    except json.JSONDecodeError as error:
        return f"invalid JSON: {error}"
    return None


def collect_problems(reference):
    problems = []
    for csv_path in sorted(TEXT_DIR.glob("*/messages.csv")):
        lang = csv_path.parent.name
        if lang == REFERENCE:
            continue
        problems.extend(f"[{lang}] {p}" for p in compare_pack(reference, read_messages(csv_path)))

    for manifest in sorted(TEXT_DIR.glob("*/manifest.json")):
        error = check_manifest(manifest)
        if error:
            problems.append(f"[{manifest.parent.name}] manifest.json {error}")
    return problems


def main():
    reference = read_messages(TEXT_DIR / REFERENCE / "messages.csv")
    problems = collect_problems(reference)
    if not problems:
        print(f"Language packs match {REFERENCE}.")
        return 0

    print("Language pack check failed:")
    for problem in problems:
        print(f"  {problem}")
    return 1


if __name__ == "__main__":
    sys.exit(main())

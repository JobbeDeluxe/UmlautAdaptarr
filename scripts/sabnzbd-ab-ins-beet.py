#!/usr/bin/env python3
import argparse
import os
from pathlib import Path
import sys


ORIGINAL_NAME = (
    "Ab.ins.Beet.Die.Garten-Soap.2014.S2026E10."
    "German.1080p.RTLP.WEB-DL.AAC2.0.H.264-GLOTZE.mkv"
)
CORRECTED_NAME = ORIGINAL_NAME.replace(".2014.S2026E10.", ".S22E10.")


def rename_episode(path, apply):
    if path.is_symlink() or not path.is_file():
        return
    if path.name.rstrip().casefold() != ORIGINAL_NAME.casefold():
        return

    destination = path.with_name(CORRECTED_NAME)
    if destination.exists() or destination.is_symlink():
        raise FileExistsError(f"Zieldatei existiert bereits: {destination.name}")
    if apply:
        path.rename(destination)
        print(f"Umbenannt: {destination.name}")
    else:
        print(f"Vorschau: {path.name} -> {destination.name}")


def main():
    try:
        complete_dir = os.environ.get("SAB_COMPLETE_DIR")
        if complete_dir:
            if os.environ.get("SAB_PP_STATUS") != "0":
                return 0
            directory = Path(complete_dir)
            if not directory.is_dir():
                raise NotADirectoryError(complete_dir)
            for path in directory.rglob("*"):
                rename_episode(path, apply=True)
            return 0

        parser = argparse.ArgumentParser(description="Benennt die bestätigte GLOTZE-Datei in S22E10 um.")
        parser.add_argument("file", type=Path, help="Pfad zur fertig entpackten MKV-Datei")
        parser.add_argument("--apply", action="store_true", help="Datei tatsächlich umbenennen")
        args = parser.parse_args()
        if not args.file.is_file():
            raise FileNotFoundError(args.file)
        rename_episode(args.file, apply=args.apply)
        return 0
    except OSError as error:
        print(error, file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())

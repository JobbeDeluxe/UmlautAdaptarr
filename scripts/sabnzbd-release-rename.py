#!/usr/bin/env python3
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import sys


EPISODE_TOKEN = "{episode}"
SEASON_TOKEN = "{season}"
TOKEN_PATTERNS = {
    EPISODE_TOKEN: r"(?P<episode>[0-9]{1,3})",
    SEASON_TOKEN: r"(?P<season>[0-9]{1,4})",
}
SUFFIX_BOUNDARY = r"(?=\Z|[. _]+(?![. _]|EP?[0-9]|[0-9]+(?:\Z|[. _-])))"
VIDEO_EXTENSIONS = {".mkv", ".mp4", ".m4v", ".avi", ".ts", ".m2ts", ".mov", ".wmv", ".mpg", ".mpeg", ".webm"}


def default_rules_path():
    script = Path(__file__).resolve()
    sibling = script.with_name("release-renames.json")
    if sibling.is_file():
        return sibling
    return script.parent.parent / "UmlautAdaptarr" / "release-renames.json"


def valid_stem(value):
    return (
        isinstance(value, str) and value and value == value.strip()
        and value not in {".", ".."} and not any(
            character in '/\\<>:"|?*' or ord(character) < 32 or 127 <= ord(character) <= 159
            for character in value
        )
    )


def season_mapping(rule):
    source_tokens = rule["from"].count(SEASON_TOKEN)
    target_tokens = rule["to"].count(SEASON_TOKEN)
    anchors = rule.get("seasonAnchors")
    if anchors is None and source_tokens == target_tokens == 0:
        return None
    if (
        source_tokens != 1 or target_tokens != 1 or not isinstance(anchors, list) or len(anchors) < 2
        or any(
            not isinstance(anchor, dict)
            or any(type(anchor.get(key)) is not int or not 1 <= anchor[key] <= 9999 for key in ("from", "to"))
            for anchor in anchors
        )
    ):
        raise ValueError("Eine fortlaufende Staffelregel braucht {season} in beiden Vorlagen und mindestens zwei gültige Staffelpaare.")

    sources = {anchor["from"] for anchor in anchors}
    offsets = {anchor["to"] - anchor["from"] for anchor in anchors}
    if len(sources) != len(anchors) or len(offsets) != 1:
        raise ValueError("Staffelpaare brauchen verschiedene Ausgangsstaffeln und denselben Abstand zu den Zielstaffeln.")
    return min(sources), offsets.pop()


def load_rules(path):
    definitions = json.loads(path.read_text(encoding="utf-8-sig"))
    if not isinstance(definitions, list):
        raise ValueError("Die Umbenennungsregeln müssen ein JSON-Array sein.")

    rules = []
    for rule in definitions:
        if not isinstance(rule, dict) or not valid_stem(rule.get("from")) or not valid_stem(rule.get("to")):
            raise ValueError("Jede Umbenennungsregel braucht ein gültiges from und to.")
        limit = rule.get("maxEpisode", 999)
        if type(limit) is not int or not 1 <= limit <= 999:
            raise ValueError("maxEpisode muss eine ganze Zahl zwischen 1 und 999 sein.")
        parts = rule["from"].split(EPISODE_TOKEN)
        replacement = rule["to"]
        if len(parts) > 2 or replacement.count(EPISODE_TOKEN) >= len(parts):
            raise ValueError("{episode} darf je Feld einmal vorkommen und muss zuerst in from stehen.")
        season = season_mapping(rule)
        parts = re.split(r"(\{episode\}|\{season\})", rule["from"])
        pattern = "".join(TOKEN_PATTERNS[part] if part in TOKEN_PATTERNS else re.escape(part) for part in parts)
        rules.append((re.compile(r"\A" + pattern + SUFFIX_BOUNDARY, re.IGNORECASE), replacement, limit, season))
    return rules


def correct_title(title, rules):
    for pattern, replacement, limit, season in rules:
        match = pattern.match(title)
        if match is None:
            continue
        episode = match.groupdict().get("episode")
        if episode is not None and not 1 <= int(episode) <= limit:
            continue
        corrected = replacement.replace(EPISODE_TOKEN, (episode or "").zfill(2))
        if season is not None:
            first_source, offset = season
            source = int(match.group("season"))
            target = source + offset
            if source < first_source or not 1 <= target <= 9999:
                continue
            corrected = corrected.replace(SEASON_TOKEN, f"{target:02}")
        return corrected + title[match.end():]
    return None


def download_year_rule():
    directory = default_rules_path().parent / "year-matches"
    enabled = directory / "enabled"
    if not enabled.is_file() or enabled.read_text(encoding="ascii") != "1":
        return None

    for key in ("SAB_FINAL_NAME", "SAB_FILENAME"):
        name = os.environ.get(key, "").strip()
        if not name:
            continue
        name = re.sub(r"\.nzb$", "", name, flags=re.IGNORECASE)
        normalized = re.sub(r"[. _]+", ".", name).lower()
        digest = hashlib.sha256(normalized.encode("utf-8")).hexdigest()
        path = directory / (digest + ".json")
        if not path.is_file():
            continue
        mapping = json.loads(path.read_text(encoding="utf-8"))
        if not isinstance(mapping, dict) or not valid_stem(mapping.get("from")) or not valid_stem(mapping.get("to")):
            raise ValueError("Ungültige Jahreszuordnung für diesen Download.")
        source = "[. _]+".join(re.escape(part) for part in re.split(r"[. _]+", mapping["from"]))
        pattern = re.compile(r"\A" + source + SUFFIX_BOUNDARY, re.IGNORECASE)
        return pattern, mapping["to"]
    return None


def rename_episode(path, rules, apply, year_rule=None):
    if path.is_symlink() or not path.is_file():
        return
    name = Path(path.name.rstrip())
    if name.suffix.lower() not in VIDEO_EXTENSIONS:
        return
    corrected = correct_title(name.stem, rules)
    if corrected is None and year_rule is not None:
        pattern, replacement = year_rule
        match = pattern.match(name.stem)
        if match:
            corrected = replacement + name.stem[match.end():]
    if corrected is None or corrected == name.stem:
        return

    destination = path.with_name(corrected + name.suffix)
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
            rules = load_rules(default_rules_path())
            year_rule = download_year_rule()
            for path in directory.rglob("*"):
                rename_episode(path, rules, apply=True, year_rule=year_rule)
            return 0

        parser = argparse.ArgumentParser(description="Korrigiert Serien-Dateinamen anhand von release-renames.json.")
        parser.add_argument("file", type=Path, help="Pfad zur fertig entpackten Videodatei")
        parser.add_argument("--rules", type=Path, default=default_rules_path(), help="Pfad zur JSON-Regeldatei")
        parser.add_argument("--apply", action="store_true", help="Datei tatsächlich umbenennen")
        args = parser.parse_args()
        if not args.file.is_file():
            raise FileNotFoundError(args.file)
        rename_episode(args.file, load_rules(args.rules), apply=args.apply)
        return 0
    except (OSError, ValueError) as error:
        print(error, file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())

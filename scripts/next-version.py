"""Choose the next release tag from the shared development and stable sequence."""

import re
import subprocess
import sys


def next_tag(tags, action):
    versions = {}
    for tag in tags:
        match = re.fullmatch(r"v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-dev)?", tag)
        if match:
            number = tuple(map(int, match.groups()[:3]))
            versions[number] = versions.get(number, False) or not match[4]

    if action not in ("fix", "minor", "stable"):
        raise ValueError(f"Unknown action: {action}")
    if action == "stable":
        if not versions or versions[max(versions)]:
            raise ValueError("There is no new development version to promote.")
        return "v{}.{}.{}".format(*max(versions))

    if not versions:
        return "v0.8.0-dev"

    major, minor, patch = max(versions)
    if action == "minor" or patch >= 24:
        minor += 1
        patch = 0
    else:
        patch += 1
    return f"v{major}.{minor}.{patch}-dev"


if __name__ == "__main__":
    tags = subprocess.check_output(["git", "tag", "--list"], text=True).splitlines()
    try:
        print(next_tag(tags, sys.argv[1]))
    except ValueError as error:
        sys.exit(str(error))

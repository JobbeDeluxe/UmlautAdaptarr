"""Use the script and release-specific match exported by YearMatchingRegression."""

import json
import os
from pathlib import Path
import subprocess
import sys


root = Path(sys.argv[1])
script = root / "sabnzbd-release-rename.py"
folder = root / "completed"
folder.mkdir()
name = "Human.Target.(2010).S02E09.Imbroglio.GERMAN.DUBBED.DL.720p.HDTV.x264-euHD"
source = folder / "Human.Target.S02E09.German.mkv"
target = folder / "Human.Target.(2010).S02E09.German.mkv"
other = folder / "Human.Target.S02E10.German.mkv"
other.touch()
source.touch()


def run(job, nzb=""):
    env = dict(os.environ, SAB_COMPLETE_DIR=str(folder), SAB_PP_STATUS="0",
               SAB_FINAL_NAME=job, SAB_FILENAME=nzb)
    subprocess.run([sys.executable, str(script)], env=env, check=True)
    assert other.is_file()


run(name.replace("euHD", "other"))
assert source.is_file()
run(name)
assert target.is_file() and not source.exists()
run(name)
target.rename(source)
run("another job", name.replace(".", " ") + ".nzb")
assert target.is_file()
target.rename(source)
flag = root / "year-matches" / "enabled"
flag.write_text("0")
run(name)
assert source.is_file()
flag.write_text("1")
rules = root / "release-renames.json"
rules.write_text(json.dumps([{"from": "Human.Target.S02E09", "to": "Custom.S02E09"}]))
run(name)
assert (folder / "Custom.S02E09.German.mkv").is_file()
print("Passed SABnzbd per-job matching, repeat runs, opt-out and custom precedence.")

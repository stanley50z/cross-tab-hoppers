"""End-to-end test for Cross-Tab Hoppers in the real game (Windows).

    python tests/run_e2e.py [--skip-build] [--timeout 600]

Builds and installs both mods, leaves a trigger for the test mod, launches the game and waits. The test mod
starts a throwaway new game, runs the hopper scenarios, deletes that save slot, restores the save-index
counters, writes results.txt and quits. This script then checks that every existing save file is unchanged
and that the save index is back to its earlier content, and prints the results. The settings test presses
Apply in the game. This script restores the original hopper settings file on exit. Exit code 0 means all passed.

One-time setup per machine (the game lets only the player approve mods):
  1. Run this script once; it installs the test mod and stops with "test mod is not active".
  2. In the game's Mods menu activate "Cross-Tab Hoppers Tests (dev only)" (it asks for the files
     capability for the three local game screenshots and throwaway slot cleanup) and "Cross-Tab Hoppers".
  3. Turn on Developer mode for both, so rebuilt DLLs load without a new approval. Quit the game.

Game folder: GameDir in local.props at the repo root, else PROBABLY_STOLEN_DIR, else the default Steam path.
Saves are read from %USERPROFILE%/AppData/LocalLow/Questing Goose Studio/Probably Stolen. Before the run the
script copies every save file to a temp folder; it deletes that copy only when the save check passes.
"""

import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TEST_PROJECT = ROOT / "tests" / "InGameTest"
TEST_MOD_ID = "cross_tab_hoppers_test"
EXE_NAME = "Probably Stolen.exe"
DATA_DIR = Path(os.environ.get("USERPROFILE", str(Path.home()))) / "AppData" / "LocalLow" / "Questing Goose Studio" / "Probably Stolen"
MOD_DATA = DATA_DIR / "ModData" / TEST_MOD_ID
PLAYER_LOG = DATA_DIR / "Player.log"
INDEX = DATA_DIR / "saves_index.es3"
TAG_CONFIG = DATA_DIR / "ModConfigs" / "cross_tab_hoppers.json"


def game_dir() -> Path:
    props = ROOT / "local.props"
    if props.exists():
        match = re.search(r"<GameDir>(.*?)</GameDir>", props.read_text(encoding="utf-8"))
        if match:
            return Path(match.group(1).strip())
    if os.environ.get("PROBABLY_STOLEN_DIR"):
        return Path(os.environ["PROBABLY_STOLEN_DIR"])
    return Path(r"C:\Program Files (x86)\Steam\steamapps\common\Probably Stolen")


def running_game_pids() -> list[int]:
    out = subprocess.run(["tasklist", "/FI", f"IMAGENAME eq {EXE_NAME}", "/FO", "CSV", "/NH"],
                         capture_output=True, text=True).stdout
    return [int(line.split('","')[1]) for line in out.splitlines() if line.startswith(f'"{EXE_NAME}"')]


def build() -> None:
    for project in (ROOT, TEST_PROJECT):
        result = subprocess.run(["dotnet", "build", "-c", "Release", "-nologo", "-v", "q"], cwd=project,
                                capture_output=True, text=True)
        if result.returncode != 0:
            sys.exit(f"build failed in {project}:\n{result.stdout}{result.stderr}")


def snapshot_saves() -> dict[str, str]:
    """sha256 of every save slot file, keyed by file name."""
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(DATA_DIR.glob("save_*.es3"))}


def read_index():
    raw = INDEX.read_bytes()
    try:
        return json.loads(raw.decode("utf-8"))
    except ValueError:
        return raw


def wait_for_log(pattern: str, deadline: float) -> bool:
    while time.time() < deadline:
        if PLAYER_LOG.exists() and pattern in PLAYER_LOG.read_text(encoding="utf-8", errors="replace"):
            return True
        if not running_game_pids():
            return False
        time.sleep(1)
    return False


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--skip-build", action="store_true", help="use the DLLs already installed in Mods/")
    parser.add_argument("--timeout", type=int, default=600, help="seconds to wait for the game run")
    parser.add_argument("--demo", action="store_true",
                        help="instead of the scenarios, open a five-tab Storage Bay with an Outlet Hopper in a "
                             "throwaway game and keep it until ModData/cross_tab_hoppers_test/demo-done.flag exists "
                             "(for the Workshop preview image; see docs/workshop/make_preview.py)")
    args = parser.parse_args()

    exe = game_dir() / EXE_NAME
    if not exe.exists():
        sys.exit(f"game not found: {exe} (set GameDir in local.props or PROBABLY_STOLEN_DIR)")
    if running_game_pids():
        sys.exit("Probably Stolen is running; quit it first")
    if not args.skip_build:
        build()

    saves_before = snapshot_saves()
    index_before = read_index()
    backup = Path(tempfile.mkdtemp(prefix="probably-stolen-saves-"))
    for path in DATA_DIR.glob("save*.es3"):
        shutil.copy2(path, backup / path.name)

    # Exercise the real Apply button without leaving test preferences in the user's profile.
    original = TAG_CONFIG.read_bytes() if TAG_CONFIG.exists() else None
    try:
        return run_game(args, exe, backup, saves_before, index_before)
    finally:
        if not args.demo:
            if original is None:
                TAG_CONFIG.unlink(missing_ok=True)
            elif not TAG_CONFIG.exists() or TAG_CONFIG.read_bytes() != original:
                TAG_CONFIG.write_bytes(original)


def run_game(args, exe, backup, saves_before, index_before):
    """Run the triggered game and check the throwaway save was cleaned up."""
    MOD_DATA.mkdir(parents=True, exist_ok=True)
    results_file = MOD_DATA / "results.txt"
    results_file.unlink(missing_ok=True)
    trigger = MOD_DATA / ("demo.flag" if args.demo else "run.flag")
    trigger.write_text("run\n", encoding="utf-8")

    log_mark = PLAYER_LOG.stat().st_mtime if PLAYER_LOG.exists() else 0
    print(f"launching {exe}")
    subprocess.Popen([str(exe)], cwd=exe.parent)
    deadline = time.time() + args.timeout

    # The game rewrites Player.log at launch; wait for the new one before reading it.
    while time.time() < deadline and (not PLAYER_LOG.exists() or PLAYER_LOG.stat().st_mtime <= log_mark):
        time.sleep(1)
    loaded = wait_for_log("Initialized: Cross-Tab Hoppers Tests", min(deadline, time.time() + 180))
    if not loaded:
        for pid in running_game_pids():
            subprocess.run(["taskkill", "/PID", str(pid), "/T", "/F"], capture_output=True)
        trigger.unlink(missing_ok=True)
        shutil.rmtree(backup, ignore_errors=True)
        print("test mod is not active: do the one-time setup in this script's docstring, then run again")
        return 2
    log_text = PLAYER_LOG.read_text(encoding="utf-8", errors="replace")
    if "Initialized: Cross-Tab Hoppers / " not in log_text:
        print("warning: Cross-Tab Hoppers itself did not load (activate it, and turn on Developer mode after rebuilds)")
    if not wait_for_log("TRIGGER found", min(deadline, time.time() + 120)) and running_game_pids():
        print("the test mod loaded but never started its run; stopping the game (see Player.log)")
        for pid in running_game_pids():
            subprocess.run(["taskkill", "/PID", str(pid), "/T", "/F"], capture_output=True)
    elif args.demo:
        if wait_for_log("DEMO ready", deadline):
            print(f"demo scene is open in the game; capture it, then create {MOD_DATA / 'demo-done.flag'}"
                  " and the game cleans up and quits")
    else:
        print("test run started; waiting for the game to quit")

    while time.time() < deadline and running_game_pids():
        time.sleep(2)
    if running_game_pids():
        for pid in running_game_pids():
            subprocess.run(["taskkill", "/PID", str(pid), "/T", "/F"], capture_output=True)
        print(f"timed out after {args.timeout}s; stopped the game")

    results = results_file.read_text(encoding="utf-8") if results_file.exists() else ""
    print(results or "no results.txt was written; see Player.log")

    problems = []
    saves_after = snapshot_saves()
    if saves_after != saves_before:
        changed = sorted(n for n in saves_before.keys() | saves_after.keys() if saves_before.get(n) != saves_after.get(n))
        problems.append("save files changed: " + ", ".join(changed))
    if read_index() != index_before:
        problems.append("saves_index.es3 differs from before the run")
    if problems:
        print("SAVE CHECK FAILED: " + "; ".join(problems) + f"\nyour saves from before the run are in {backup}")
        return 1
    shutil.rmtree(backup, ignore_errors=True)
    print("save check: every existing save file and the save index are unchanged")

    results_file.unlink(missing_ok=True)
    if args.demo:
        return 0 if "DEMO done" in results and "CLEANUP" in results else 1
    match = re.search(r"RESULT (\d+)/(\d+) passed", results)
    return 0 if match and match.group(1) == match.group(2) and "CLEANUP" in results else 1


if __name__ == "__main__":
    sys.exit(main())

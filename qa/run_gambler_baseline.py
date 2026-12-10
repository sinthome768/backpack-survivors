"""Paired, headless 15-wave campaigns. Run after building the Godot .NET project."""
import argparse
import concurrent.futures
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]
PREFIX = "GAMBLER_BASELINE "


def play(engine, cache, key):
    d, seed, route = key
    folder = cache / f"d{d}-{seed}-{route}"
    folder.mkdir(parents=True, exist_ok=True)
    log = folder / "trial.log"
    args = [str(engine), "--headless", "--audio-driver", "Dummy", "--fixed-fps", "60",
            "--disable-render-loop", "--path", str(ROOT), "--log-file", str(log),
            "res://qa/GamblerCampaignTrial.tscn", "--", "baseline", str(d), str(seed), route]
    result = subprocess.run(args, cwd=ROOT, capture_output=True, timeout=360,
                            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
                            env=dict(os.environ, APPDATA=str(folder), BACKPACK_SETTINGS_QA=str(folder)))
    lines = log.read_text(encoding="utf-8-sig").splitlines() if log.exists() else []
    rows = [line[len(PREFIX):] for line in lines if line.startswith(PREFIX)]
    errors = [line for line in lines if "ERROR:" in line]
    if result.returncode or len(rows) != 1 or "GAMBLER CAMPAIGN PASSED" not in lines or errors:
        raise RuntimeError(f"{folder.name}: {errors[:2]} {result.stderr[-500:]!r}")
    game = json.loads(rows[0])
    waves = game["waves"]
    if (game["difficulty"], game["seed"], game["route"]) != key or not 1 <= len(waves) <= 15:
        raise ValueError(f"Incomplete game: {key}")
    for i, w in enumerate(waves, 1):
        cleared = w["result"] == "cleared" and w["lastHealth"] > 0
        failed = w["result"] == "failed" and w["lastHealth"] == 0
        if w["number"] != i or not (cleared or failed and i == len(waves)):
            raise ValueError(f"Bad result: {key}, wave {i}")
        if cleared and (len(w["dice"]) != 5 or len(w["researchDice"]) != 2):
            raise ValueError(f"Missing payout: {key}, wave {i}")
    if cleared and len(waves) != 15:
        raise ValueError(f"Early exit: {key}")
    (folder / "game.json").write_text(rows[0], encoding="utf-8")
    return game


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("engine", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--jobs", type=int, default=6)
    parser.add_argument("--first", type=int, default=43253)
    parser.add_argument("--pairs", type=int, default=10)
    args = parser.parse_args()
    if args.pairs < 1:
        parser.error("Expected a positive pair count")
    cache = ROOT / ".godot" / args.output.stem
    keys = [(d, seed, route) for seed in range(args.first, args.first + args.pairs)
            for d in (5, 0, 3, 1, 4, 2) for route in ("cards", "revolver")]
    games = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        jobs = {pool.submit(play, args.engine, cache, key): key for key in keys}
        try:
            for job in concurrent.futures.as_completed(jobs):
                game = job.result()
                games.append(game)
                last = game["waves"][-1]
                print(len(games), jobs[job], last["result"], last["number"], flush=True)
        except Exception:
            for job in jobs:
                job.cancel()
            raise
    args.output.parent.mkdir(parents=True, exist_ok=True)
    games.sort(key=lambda g: (g["difficulty"], g["seed"], g["route"]))
    args.output.write_text("".join(json.dumps(g, ensure_ascii=False) + "\n" for g in games), encoding="utf-8")


if __name__ == "__main__":
    main()

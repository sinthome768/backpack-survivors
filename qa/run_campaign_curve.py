"""Run seeded campaigns with the three existing pilots, one result per game."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
import os
from pathlib import Path
import re
import subprocess
from run_gambler_baseline import ROOT, play as play_gambler

ROUTES = {"engineer": ["economy", "pulse", "mortar", "research"],
          "druid": ["evolution", "swarm"], "gambler": ["cards", "revolver"]}


def play(engine, cache, key):
    role, d, seed, route = key
    name = ROUTES[role][route]
    folder = cache / f"{role}-{d}-{seed}"
    folder.mkdir(parents=True, exist_ok=True)
    warnings = []
    if role == "gambler":
        raw = play_gambler(engine, folder, (d, seed, name))["waves"]
        waves = [dict(number=w["number"], hp=w["lastHealth"], hpIn=w["startHealth"],
                      maxHp=w["maxHealth"], minFraction=round(w["lowestHealth"]/w["maxHealth"], 5),
                      kills=w["kills"], kit=w["start"]["kit"], luck=w["start"]["luck"], rolls=w["rolls"])
                 for w in raw]
    else:
        log = folder / "trial.log"
        args = [str(engine), "--headless", "--audio-driver", "Dummy", "--fixed-fps", "60",
                "--disable-render-loop", "--path", str(ROOT), "--log-file", str(log),
                "res://qa/BalanceTrial.tscn", "--", str(seed), str(route),
                "druid" if role == "druid" else "progression", str(d)]
        result = subprocess.run(args, cwd=ROOT, capture_output=True, timeout=420,
                                creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
                                env=dict(os.environ, APPDATA=str(folder), BACKPACK_SETTINGS_QA=str(folder)))
        lines = log.read_text(encoding="utf-8-sig").splitlines() if log.exists() else []
        if result.returncode:
            raise RuntimeError(f"{folder}: {result.stderr[-900:]!r}")
        waves = []
        for i, line in enumerate(lines):
            if line.startswith("PROGRESSION,"):
                f = line.split(",")
                if (int(f[1]), int(f[2])) != (seed, route):
                    raise ValueError(f"Mismatched seed/route in {log}")
                waves.append(dict(number=int(f[3]), hp=int(f[5]), hpIn=int(f[4]), maxHp=int(f[6]),
                                  minFraction=float(f[7]), kills=int(f[8]), kit=f[14].split("|")))
            if "ERROR:" in line:
                if waves and re.fullmatch(r"ERROR: \d+ resources still in use at exit .*", line) and not any(
                        s.startswith("TRIAL,") for s in lines[i+1:]):
                    warnings.append(line)
                else:
                    raise RuntimeError(f"{log}: {line}")
        if sum(s.startswith("TRIAL,") for s in lines) != len(waves):
            raise ValueError(f"Incomplete wave report: {log}")
    if not 1 <= len(waves) <= 15 or any(w["number"] != i or w["hp"] <= 0 and i < len(waves)
                                      for i, w in enumerate(waves, 1)):
        raise ValueError(f"Bad wave sequence: {folder}")
    win = waves[-1]["hp"] > 0
    if win and len(waves) != 15:
        raise ValueError(f"Early exit: {folder}")
    game = dict(role=role, difficulty=d, seed=seed, route=name, win=win,
                death=None if win else len(waves), warnings=warnings, waves=waves)
    (folder / "result.json").write_text(json.dumps(game), encoding="utf-8")
    return game


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("engine", type=Path)
    p.add_argument("output", type=Path)
    p.add_argument("--jobs", type=int, default=8)
    p.add_argument("--first", type=int, default=43253)
    p.add_argument("--games", type=int, default=20)
    p.add_argument("--resume", action="store_true", help="Reuse successful results from the same build and parameters")
    p.add_argument("--roles", nargs="+", choices=tuple(ROUTES), default=list(ROUTES))
    opt = p.parse_args()
    cache = ROOT / ".godot" / opt.output.stem
    keys = [(role, d, opt.first+i, i % len(ROUTES[role])) for i in range(opt.games)
            for d in (5, 3, 4, 2, 1, 0) for role in dict.fromkeys(opt.roles)]
    results, pending = [], []
    for key in keys:
        role, d, seed, route = key
        path = cache / f"{role}-{d}-{seed}" / "result.json"
        if opt.resume and path.is_file():
            g = json.loads(path.read_text(encoding="utf-8"))
            if (g["role"], g["difficulty"], g["seed"], g["route"]) != (role, d, seed, ROUTES[role][route]):
                raise ValueError(f"Mismatched cache: {path}")
            results.append(g)
        else:
            pending.append(key)
    errors = []
    with ThreadPoolExecutor(max_workers=opt.jobs) as pool:
        jobs = {pool.submit(play, opt.engine, cache, k): k for k in pending}
        for job in as_completed(jobs):
            try:
                g = job.result()
            except Exception as err:
                errors.append(jobs[job])
                print("ERROR", jobs[job], err, flush=True)
                continue
            results.append(g)
            print(len(results), jobs[job], g["death"] or "WIN", flush=True)
    if errors:
        raise RuntimeError(f"Missing games: {errors}")
    results.sort(key=lambda g: (g["role"], g["difficulty"], g["seed"]))
    opt.output.parent.mkdir(parents=True, exist_ok=True)
    opt.output.write_text("".join(json.dumps(g) + "\n" for g in results), encoding="utf-8")


if __name__ == "__main__":
    main()

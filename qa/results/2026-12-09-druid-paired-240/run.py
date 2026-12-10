import csv
import hashlib
import json
import os
from pathlib import Path
from statistics import median
import subprocess
import tempfile
import traceback
from concurrent.futures import ThreadPoolExecutor
import msvcrt

OUT = Path(__file__).resolve().parent
ROOT = OUT.parents[2]
ENGINE = next((Path.home() / "Desktop/Godot/Godot_v4.6.1-stable_mono_win64").glob("*_console.exe"))
BASE = [str(ENGINE), "--headless", "--audio-driver", "Dummy", "--fixed-fps", "60",
        "--disable-render-loop", "--path", str(ROOT)]
SEEDS = list(range(43253, 43273))
ROUTES = ["EvolutionPath", "SwarmPath"]
MODULES = [("BeastCrest", "GuardianCharm", "BeastCrown"), ("PackWhistle", "SplitNest", "BurstSeed")]
CASES = [(d, s, r) for d in range(6) for s in SEEDS for r in range(2)]

def atomic(path, data):
    temp = path.with_suffix(path.suffix + ".tmp")
    temp.write_text(data, encoding="utf-8")
    os.replace(temp, path)

def remember(path, data):
    atomic(path, json.dumps(data, indent=2, ensure_ascii=False))

def execute(args, log):
    with tempfile.TemporaryDirectory(prefix="backpack-druid-240-") as directory:
        env = os.environ | {"APPDATA": directory, "BACKPACK_SETTINGS_QA": directory}
        with log.open("xb") as stream:
            result = subprocess.run(BASE + args, cwd=ROOT, env=env, stdout=stream,
                                    stderr=subprocess.STDOUT, timeout=240,
                                    creationflags=subprocess.CREATE_NO_WINDOW)
    return result.returncode

def play(case, prefix="game"):
    difficulty, seed, route = case
    key = f"{prefix}-{difficulty}-{seed}-{route}"
    destination = OUT / (key + ".json")
    if destination.exists():
        return json.loads(destination.read_text(encoding="utf-8"))
    logs = sorted(OUT.glob(key + ".*.log"))
    log = OUT / f"{key}.{len(logs)+1}.log"
    command = ["res://qa/BalanceTrial.tscn", "--", str(seed), str(route), "druid", str(difficulty)]
    try:
        code = execute(command, log)
        lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
        starts = [line for line in lines if line.startswith("DRUID_START,")]
        if len(starts) != 1 or starts[0].split(",")[1:] != [str(seed), str(difficulty), "WolfTotem"]:
            raise ValueError(f"Unexpected start {starts!r}")
        waves = [line.split(",")[1:] for line in lines if line.startswith("PROGRESSION,")]
        finishes = [i for i,line in enumerate(lines) if line.startswith("TRIAL,")]
        if not waves or len(waves) != len(finishes) or len(waves) > 15:
            raise ValueError("Missing or inconsistent wave records")
        for wave, row in enumerate(waves, 1):
            if list(map(int, row[:3])) != [seed, route, wave]:
                raise ValueError("Noncontiguous or mismatched wave record")
        end = waves[-1]
        alive = int(end[4]) > 0
        if code or (alive and len(waves) != 15):
            raise ValueError(f"Missing terminal outcome or invalid exit {code}")
        exit_warnings = []
        for i,line in enumerate(lines):
            if "ERROR:" not in line and "WARNING:" not in line:
                continue
            if i > finishes[-1] and ("ObjectDB instances leaked at exit" in line or "resources still in use at exit" in line):
                exit_warnings.append(line)
            else:
                raise ValueError(line)
        expected, other = ROUTES[route], ROUTES[1-route]
        selection = next((int(row[2]) for row in waves if expected in row[11].split("|")), None)
        if any(other in row[11].split("|") for row in waves) or (len(waves) >= 2 and selection != 2):
            raise ValueError(f"Route should first appear in wave 2, observed {selection}: {end[11]}")
        result = dict(difficulty=difficulty, seed=seed, route=expected,
                      selected=expected if selection else None, selection_wave=selection,
                      win=alive, highest_wave=len(waves), death_wave=None if alive else len(waves),
                      hp=int(end[4]), max_hp=int(end[5]),
                      min_hp_fraction=min(float(row[6]) for row in waves), rp=int(end[15]),
                      techs=end[11], end_kit=end[13], warnings=exit_warnings, log=log.name,
                      command=BASE + command)
        for module in MODULES[route]:
            for field, index in [("offered", 23), ("purchased", 24), ("equipped", 13)]:
                result[f"{module}_{field}"] = next((int(row[2]) for row in waves if module in row[index].split("|")), None)
        remember(destination, result)
        return result
    except Exception:
        atomic(log.with_suffix(".error.txt"), traceback.format_exc())
        raise

def summarize(rows):
    fields = list(dict.fromkeys(k for row in rows for k in row))
    target = OUT / "games.csv"
    temp = target.with_suffix(".tmp")
    with temp.open("w", newline="", encoding="utf-8-sig") as stream:
        writer = csv.DictWriter(stream, fieldnames=fields)
        writer.writeheader()
        writer.writerows(rows)
    os.replace(temp, target)
    groups = []
    for difficulty in range(6):
        by_route = [{row["seed"]:row for row in rows if row["difficulty"] == difficulty and row["route"] == route}
                    for route in ROUTES]
        left, right = by_route
        paired = sorted(left.keys() & right.keys())
        g = dict(difficulty=difficulty, paired=len(paired),
                 evolution_only=sum(left[s]["win"] and not right[s]["win"] for s in paired),
                 swarm_only=sum(right[s]["win"] and not left[s]["win"] for s in paired))
        for route, by_seed, modules in zip(ROUTES, by_route, MODULES):
            group = list(by_seed.values())
            g[route] = dict(n=len(group), wins=sum(r["win"] for r in group),
                            warnings=sum(bool(r["warnings"]) for r in group),
                            selected=sum(bool(r["selected"]) for r in group),
                            median_wave=median(r["highest_wave"] for r in group) if group else None,
                            death_waves=[r["death_wave"] for r in group if not r["win"]],
                            median_hp=median(r["hp"] for r in group) if group else None,
                            median_rp=median(r["rp"] for r in group) if group else None,
                            modules={m: {field:sum(bool(r[f"{m}_{field}"]) for r in group)
                                         for field in ("offered", "purchased", "equipped")} for m in modules})
        groups.append(g)
    remember(OUT / "summary.json", groups)

def main():
    # Windows releases the byte-range lock when the owning process exits.
    with (OUT / "batch.lock").open("a+b") as lock:
        if not lock.tell():
            lock.write(b" ")
            lock.flush()
        lock.seek(0)
        try:
            msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        except OSError:
            return
        remember(OUT / "owner.json", {"pid": os.getpid()})
        inputs = [ROOT / "project.godot", ROOT / ".godot/mono/temp/bin/Debug/BackpackSurvivors.dll",
                  *sorted((ROOT / "scripts").rglob("*.cs")), ROOT / "qa/BalanceTrial.cs", ROOT / "qa/DruidTrial.cs"]
        manifest = dict(seeds=SEEDS, cases=CASES, command=BASE, workers=2,
                        sha256={str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in inputs})
        manifest["cases"] = [list(case) for case in CASES]
        saved = OUT / "manifest.json"
        if saved.exists() and json.loads(saved.read_text(encoding="utf-8")) != manifest:
            raise RuntimeError("The build or inputs changed. Restore matching inputs before resuming this batch.")
        remember(saved, manifest)
        smoke = OUT / "mechanics.passed.json"
        if not smoke.exists():
            log = OUT / f"mechanics.{len(list(OUT.glob('mechanics.*.log'))) + 1}.log"
            code = execute(["res://qa/DruidTrial.tscn"], log)
            if code or "DRUID TRIAL PASSED" not in log.read_text(encoding="utf-8", errors="replace"):
                raise RuntimeError(f"Druid mechanics preflight failed: {log}")
            remember(smoke, {"log": log.name, "exit_code": code})
        with ThreadPoolExecutor(max_workers=2) as pool:
            list(pool.map(lambda route: play((2,43252,route), "preflight"), range(2)))
            pending = [(case, pool.submit(play, case)) for case in CASES]
            rows = []
            failures = []
            for case, future in pending:
                try:
                    rows.append(future.result())
                except Exception as error:
                    failures.append(dict(case=case, reason=str(error)))
            summarize(rows)
            remember(OUT / "status.json", {"valid":len(rows), "failures":failures, "planned":240})

if __name__ == "__main__":
    try:
        main()
    except Exception:
        atomic(OUT / "batch.error.txt", traceback.format_exc())
        raise

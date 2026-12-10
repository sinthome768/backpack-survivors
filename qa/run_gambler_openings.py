"""Measure the opening wave in independent seeded runs. Requires a built Godot .NET project."""
import argparse
from concurrent.futures import ThreadPoolExecutor, as_completed
import json
import os
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def run(engine, cache, difficulty, first, count):
    folder = cache / f"d{difficulty}-{first}"
    folder.mkdir(parents=True, exist_ok=True)
    log = folder / "trial.log"
    args = [str(engine), "--headless", "--audio-driver", "Dummy", "--fixed-fps", "60",
            "--disable-render-loop", "--path", str(ROOT), "--log-file", str(log),
            "res://qa/GamblerCampaignTrial.tscn", "--", "opening", str(difficulty), str(first), str(count)]
    proc = subprocess.run(args, cwd=ROOT, capture_output=True, timeout=300,
                          creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
                          env=dict(os.environ, APPDATA=str(folder), BACKPACK_SETTINGS_QA=str(folder)))
    lines = log.read_text(encoding="utf-8-sig").splitlines() if log.exists() else []
    if proc.returncode or "GAMBLER CAMPAIGN PASSED" not in lines or any("ERROR:" in s for s in lines):
        raise RuntimeError(f"{log}: {proc.stderr[-700:]!r}")
    fields = "difficulty seed hp minimumHp maxHp kills spawned".split()
    rows = [dict(zip(fields, map(int, s.split(",")[1:]), strict=True))
            for s in lines if s.startswith("OPENING,")]
    if [(r["difficulty"], r["seed"]) for r in rows] != [(difficulty, first+i) for i in range(count)]:
        raise ValueError(f"Missing trial in {log}")
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("engine", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--jobs", type=int, default=6)
    parser.add_argument("--first", type=int, default=43253)
    parser.add_argument("--games", type=int, default=100)
    opts = parser.parse_args()
    if opts.games < 1:
        parser.error("Expected a positive game count")
    cache = ROOT / ".godot" / opts.output.stem
    rows = []
    with ThreadPoolExecutor(max_workers=opts.jobs) as pool:
        jobs = [pool.submit(run, opts.engine, cache, d, opts.first+i, min(10, opts.games-i))
                for i in range(0, opts.games, 10) for d in range(6)]
        try:
            for job in as_completed(jobs):
                block = job.result()
                rows.extend(block)
                print(len(rows), block[0]["difficulty"], block[0]["seed"],
                      sum(r["hp"] > 0 for r in block), flush=True)
        except Exception:
            for job in jobs:
                job.cancel()
            raise
    rows.sort(key=lambda r: (r["difficulty"], r["seed"]))
    opts.output.parent.mkdir(parents=True, exist_ok=True)
    opts.output.write_text("".join(json.dumps(r) + "\n" for r in rows), encoding="utf-8")


if __name__ == "__main__":
    main()

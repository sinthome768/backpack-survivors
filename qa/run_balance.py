"""Run a batch of games with a built Godot .NET project; keep per-wave observations."""
import argparse
import concurrent.futures
import csv
import pathlib
import re
import statistics
import subprocess

ROOT = pathlib.Path(__file__).resolve().parents[1]
CAMPAIGN_WAVES = 15
FIELDS = "seed route wave hp_in hp_out spawned gold_after kit".split()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("godot", type=pathlib.Path)
    parser.add_argument("output", type=pathlib.Path)
    parser.add_argument("--seed", type=int, default=37101)
    parser.add_argument("--games", type=int, default=20, help="Number of games in the batch.")
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--resume", action="store_true", help="Reuse completed logs for this exact round and build.")
    parser.add_argument("--progression", action="store_true", help="Use current research, refits, rewards and expansion modules.")
    args = parser.parse_args()
    if args.games < 1:
        parser.error("--games must be positive")
    def log_path(seed):
        return args.output.with_name(f".{args.output.stem}-{seed}.log")


    def play(index):
        seed, route = args.seed + index, index % 4
        command = [str(args.godot), "--headless", "--audio-driver", "Dummy", "--fixed-fps", "60",
                   "--disable-render-loop", "--path", str(ROOT), "--log-file",
                   str(log_path(seed)),
                   "res://qa/BalanceTrial.tscn", "--", str(seed), str(route)]
        if args.progression:
            command.append("progression")
        log = log_path(seed)
        if not (args.resume and log.exists()):
            run = subprocess.run(command, capture_output=True, encoding="utf-8", errors="replace",
                                 creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0), timeout=240)
            if run.returncode:
                raise RuntimeError(f"seed {seed}: {run.stderr[-1800:]}")
        lines = log.read_text(encoding="utf-8-sig").splitlines()
        rows = [line.split(",")[1:] for line in lines if line.startswith("TRIAL,")]
        last = max((i for i, line in enumerate(lines) if line.startswith("TRIAL,")), default=-1)
        for i, line in enumerate(lines):
            if "ERROR:" in line:
                if i > last and re.fullmatch(r"ERROR: \d+ resources still in use at exit \(run with --verbose for details\)\.", line):
                    print(f"seed {seed}, after result: {line}", flush=True)
                else:
                    raise RuntimeError(f"seed {seed}: {line}")
        if (not rows or len(rows) > CAMPAIGN_WAVES or any(int(r[0]) != seed or int(r[1]) != route for r in rows)
                or [int(row[2]) for row in rows] != list(range(1, len(rows) + 1))
                or (int(rows[-1][4]) > 0 and len(rows) != CAMPAIGN_WAVES)):
            raise RuntimeError(f"seed {seed}: incomplete game in {log}")
        return rows

    args.output.parent.mkdir(parents=True, exist_ok=True)
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.jobs) as pool:
        games = list(pool.map(play, range(args.games)))
    with args.output.open("w", encoding="utf-8", newline="") as stream:
        writer = csv.writer(stream)
        writer.writerow(FIELDS)
        for game in games:
            writer.writerows(game)
    hp_caps = {}
    if args.progression:
        with args.output.with_suffix(".progression.csv").open("w", encoding="utf-8", newline="") as stream:
            writer = csv.writer(stream)
            writer.writerow("seed route wave hp_start hp_end max_hp_end min_hp_fraction kills spawned level tier techs picks_before_wave equipment_during_wave rp_start rp_end waiting_for_tech rp_shortfall encounter arrival_seconds encounter_hp burrowed broods shop_offers_before_wave purchases_before_wave".split())
            for game in games:
                lines = log_path(int(game[0][0])).read_text(encoding="utf-8-sig").splitlines()
                details = [line.split(",")[1:] for line in lines if line.startswith("PROGRESSION,")]
                if [r[:3] for r in details] != [r[:3] for r in game]:
                    raise RuntimeError("Missing progression observations.")
                writer.writerows(details)
                hp_caps.update(((r[0], r[2]), int(r[5])) for r in details)
    for game in games:
        log = log_path(int(game[0][0]))
        if "ERROR:" not in log.read_text(encoding="utf-8-sig"):
            log.unlink()
    for n in range(CAMPAIGN_WAVES):
        rows = [g[n] for g in games if len(g) > n]
        if rows:
            hp = [int(r[4]) for r in rows]
            loss = [hp_caps.get((r[0], r[2]), int(r[3])) - int(r[4]) for r in rows]
            print(f"W{n+1:2}: {len(rows):2} enter, {sum(h>0 for h in hp):2} clear, "
                  f"avg loss {statistics.mean(loss):5.1f}, median hp {statistics.median(hp):4.0f}")
    print("wins by route", [sum(len(g) == CAMPAIGN_WAVES and int(g[-1][4]) > 0 for g in games[i::4]) for i in range(4)])

if __name__ == "__main__":
    main()

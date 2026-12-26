"""Reads the fixture's CSVs and prints the M0 figures, per phase. Units are VF's (10 cm); 30 ticks a second.

usage: analyze.py <run.csv>... [--reload <run.csv> <tick the save was made at>]
The first run is the one a reload run is compared with.
"""
import csv
import math
import sys

HZ = 30
NAMES = ["x", "z", "yaw", "v", "held", "up", "ax", "az"]


def read(path):
    rows = []
    with open(path, newline="") as f:
        for r in csv.reader(f):
            row = {"phase": r[0], "tick": int(r[1])}
            for who, start in (("t", 2), ("r", 10)):
                for i, n in enumerate(NAMES):
                    row[who + n] = float(r[start + i])
            row["gx"], row["gy"], row["gz"], row["links"] = float(r[18]), float(r[19]), float(r[20]), int(r[21])
            row["gap"] = math.hypot(row["gx"], row["gz"])
            row["art"] = math.degrees((row["tyaw"] - row["ryaw"] + math.pi) % (2 * math.pi) - math.pi)
            rows.append(row)
    return rows


def rms(values):
    return math.sqrt(sum(v * v for v in values) / len(values)) if values else 0.0


def fit_circle(points):
    """Least squares (Kasa) radius of a path."""
    n = len(points)
    mx, my = sum(p[0] for p in points) / n, sum(p[1] for p in points) / n
    u = [(x - mx, y - my) for x, y in points]
    suu = sum(a * a for a, _ in u)
    svv = sum(b * b for _, b in u)
    suv = sum(a * b for a, b in u)
    ru = sum(a * (a * a + b * b) for a, b in u) / 2
    rv = sum(b * (a * a + b * b) for a, b in u) / 2
    det = suu * svv - suv * suv
    cx, cy = (ru * svv - rv * suv) / det, (rv * suu - ru * suv) / det
    return math.sqrt(cx * cx + cy * cy + (suu + svv) / n)


def cross_track(point, path):
    best = float("inf")
    for (ax, ay), (bx, by) in zip(path, path[1:]):
        dx, dy = bx - ax, by - ay
        length = dx * dx + dy * dy
        s = 0 if length == 0 else max(0, min(1, ((point[0] - ax) * dx + (point[1] - ay) * dy) / length))
        best = min(best, math.hypot(point[0] - ax - s * dx, point[1] - ay - s * dy))
    return best


def chatter(rows):
    """Lag-1 autocorrelation of the gap's tick-to-tick change: near -1 is a buzz at the tick rate, near +1 is smooth."""
    d = [b["gap"] - a["gap"] for a, b in zip(rows, rows[1:])]
    if len(d) < 3:
        return 0.0
    m = sum(d) / len(d)
    var = sum((x - m) ** 2 for x in d)
    return 0.0 if var < 1e-9 else sum((a - m) * (b - m) for a, b in zip(d, d[1:])) / var


def summarize(path):
    rows = read(path)
    print(f"\n== {path}")
    print(f"{'phase':9} {'ticks':>5} {'topv':>5} {'gapmax':>7} {'gaprms':>7} {'vgapmax':>7} {'artmax':>6} {'chat':>5} "
          f"{'heldT':>5} {'heldR':>5} {'upR':>5} links")
    phases = {}
    for r in rows:
        phases.setdefault(r["phase"], []).append(r)
    for name, p in phases.items():
        print(f"{name:9} {len(p):5} {max(abs(r['tv']) for r in p):5.0f} {max(r['gap'] for r in p):7.3f} "
              f"{rms([r['gap'] for r in p]):7.3f} {max(abs(r['gy']) for r in p):7.3f} {max(abs(r['art']) for r in p):6.1f} "
              f"{chatter(p):5.2f} {sum(r['theld'] for r in p):5.0f} {sum(r['rheld'] for r in p):5.0f} "
              f"{min(r['rup'] for r in p):5.2f} {min(r['links'] for r in p)}")

    if "stop" in phases:
        p = phases["stop"]
        turned = math.degrees((p[-1]["tyaw"] - p[0]["tyaw"] + math.pi) % (2 * math.pi) - math.pi)
        print(f"stop: the tower turned {turned:.0f} deg while braking from {p[0]['tv']:.0f}")
    # A control run has no hitch: nothing below means anything for its trailer.
    if all(r["links"] == 0 for r in rows):
        print("unhitched control run")
        return rows
    if "circle" in phases:
        steady = phases["circle"][-300:]
        tower = fit_circle([(r["tax"], r["taz"]) for r in steady])
        trailer = fit_circle([(r["rax"], r["raz"]) for r in steady])
        art = sum(abs(r["art"]) for r in steady) / len(steady)
        # The single-track figure for the same radius: the hitch 8 behind the rear axle, a 17.5 drawbar.
        model = tower - math.sqrt(max(tower ** 2 + 8 ** 2 - 17.5 ** 2, 0))
        print(f"circle: tower rear-axle radius {tower:.1f}, trailer axle radius {trailer:.1f}, off-tracking {tower - trailer:.2f} "
              f"(no-slip model {model:.2f}), articulation {art:.1f} deg")
    if "slalom" in phases:
        p = phases["slalom"]
        path_ = [(r["tax"], r["taz"]) for r in p]
        errors = [cross_track((r["rax"], r["raz"]), path_) for r in p[60:]]
        print(f"slalom: trailer axle off the tower's rear-axle path: max {max(errors):.2f}, rms {rms(errors):.2f}")
    if "reverse" in phases:
        p = phases["reverse"]
        times = []
        for limit in (10, 30, 60):
            hit = next((r["tick"] for r in p if abs(r["art"]) > limit), None)
            times.append(f"{limit} deg at {'never' if hit is None else f'{hit / HZ:.2f} s'}")
        backing = [abs(r["tv"]) for r in p if r["tv"] < -1]
        print(f"reverse (2 deg seed): {', '.join(times)}; backing speed {sum(backing) / max(len(backing), 1):.0f}")
    if "stop" in phases:
        p = phases["stop"]
        print(f"stop: gap at rest {p[-1]['gap']:.3f} (lateral/long {p[-1]['gx']:.3f}/{p[-1]['gz']:.3f})")
    if "park" in phases:
        p = phases["park"]
        first = {w: next((r["tick"] for r in p if r[w + "held"]), None) for w in "tr"}
        print(f"park: tower first held at tick {first['t']}, trailer at {first['r']}, final gap {p[-1]['gap']:.3f}")
    return rows


def main(args):
    reload = None
    if "--reload" in args:
        i = args.index("--reload")
        reload, args = (args[i + 1], int(args[i + 2])), args[:i]
    runs = [summarize(a) for a in args]
    if reload:
        rows = summarize(reload[0])
        # The first tick after a load is logged before the towing system has restored its links. Positions are not compared
        # with the unbroken run: the framework saves no route, so the tower stands and sets off again.
        at = next((i for i, r in enumerate(rows) if r["phase"] == "circle" and r["tick"] > 0 and r["links"] == 0), None)
        if at is None:
            print("reload: the load is not in the circle")
            return
        after = rows[at + 1:at + 61]
        print(f"reload (saved at world tick {reload[1]}): load at circle tick {rows[at]['tick']}; gap before {rows[at - 1]['gap']:.3f}, "
              f"at most {max(r['gap'] for r in after):.3f} in the 60 ticks after, links {min(r['links'] for r in after)}; "
              f"tower speed before {rows[at - 1]['tv']:.0f}, after {rows[at]['tv']:.0f}")


if __name__ == "__main__":
    main(sys.argv[1:])

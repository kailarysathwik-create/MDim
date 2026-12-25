"""Generate editable centre-line stroke data from Sacramento-Regular.ttf using skeletonization.

Outputs src/MDim.Overlay/Assets/Fonts/sacramento-centerlines.json normalized to 1.0 em
with baseline at y = 0.0 (y increases downward, matching Direct2D).
"""

from __future__ import annotations

import json
import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from skimage.morphology import skeletonize

ROOT = Path(__file__).resolve().parent.parent
FONT_PATH = ROOT / "src" / "MDim.Overlay" / "Assets" / "Fonts" / "Sacramento-Regular.ttf"
OUT_PATH = ROOT / "src" / "MDim.Overlay" / "Assets" / "Fonts" / "sacramento-centerlines.json"

EM_SIZE = 200
PAD = 60
BASELINE_Y = PAD + int(EM_SIZE * 0.90)
ORIGIN_X = PAD + 40

NEIGHBORS = [
    (-1, -1), (0, -1), (1, -1),
    (-1, 0),           (1, 0),
    (-1, 1),  (0, 1),  (1, 1),
]


def rdp(points: list[tuple[float, float]], eps: float) -> list[tuple[float, float]]:
    if len(points) <= 2:
        return points
    x1, y1 = points[0]
    x2, y2 = points[-1]
    dx, dy = x2 - x1, y2 - y1
    seg_len_sq = dx * dx + dy * dy
    max_dist = -1.0
    max_idx = 0
    for i in range(1, len(points) - 1):
        px, py = points[i]
        if seg_len_sq == 0:
            dist = math.hypot(px - x1, py - y1)
        else:
            t = max(0.0, min(1.0, ((px - x1) * dx + (py - y1) * dy) / seg_len_sq))
            dist = math.hypot(px - (x1 + t * dx), py - (y1 + t * dy))
        if dist > max_dist:
            max_dist = dist
            max_idx = i
    if max_dist > eps:
        left = rdp(points[: max_idx + 1], eps)
        right = rdp(points[max_idx:], eps)
        return left[:-1] + right
    return [points[0], points[-1]]


def smooth_points(points: list[tuple[float, float]], passes: int = 2) -> list[tuple[float, float]]:
    if len(points) < 4:
        return points
    pts = list(points)
    for _ in range(passes):
        nxt = [pts[0]]
        for i in range(1, len(pts) - 1):
            x = (pts[i - 1][0] + 2.0 * pts[i][0] + pts[i + 1][0]) * 0.25
            y = (pts[i - 1][1] + 2.0 * pts[i][1] + pts[i + 1][1]) * 0.25
            nxt.append((x, y))
        nxt.append(pts[-1])
        pts = nxt
    return pts


def edge_key(a: tuple[int, int], b: tuple[int, int]) -> tuple[tuple[int, int], tuple[int, int]]:
    return (a, b) if a < b else (b, a)


def trace_skeleton(skel: np.ndarray) -> list[list[tuple[float, float]]]:
    ys, xs = np.nonzero(skel)
    if len(xs) == 0:
        return []

    nodes = set(zip(xs.tolist(), ys.tolist()))
    adj: dict[tuple[int, int], list[tuple[int, int]]] = {}
    for x, y in nodes:
        nbrs = []
        for dx, dy in NEIGHBORS:
            np_ = (x + dx, y + dy)
            if np_ in nodes:
                nbrs.append(np_)
        adj[(x, y)] = nbrs

    # Prune short spurs (<= 6 pixels from degree-1 tip to first branch).
    changed = True
    while changed:
        changed = False
        tips = [n for n, ns in adj.items() if len(ns) == 1]
        for tip in tips:
            if tip not in adj or len(adj[tip]) != 1:
                continue
            path = [tip]
            cur = adj[tip][0]
            prev = tip
            while cur in adj and len(adj[cur]) == 2 and len(path) <= 7:
                path.append(cur)
                nxt = adj[cur][0] if adj[cur][1] == prev else adj[cur][1]
                prev, cur = cur, nxt
            if cur in adj and len(adj[cur]) >= 3 and len(path) <= 6:
                for p in path:
                    for nb in adj.get(p, []):
                        if nb in adj and p in adj[nb]:
                            adj[nb].remove(p)
                    adj.pop(p, None)
                changed = True

    visited_edges: set[tuple[tuple[int, int], tuple[int, int]]] = set()

    def unvisited(n: tuple[int, int]) -> list[tuple[int, int]]:
        return [nb for nb in adj.get(n, []) if edge_key(n, nb) not in visited_edges]

    def trace_from(start: tuple[int, int]) -> list[tuple[float, float]]:
        stroke: list[tuple[float, float]] = [(float(start[0]), float(start[1]))]
        cur = start
        prev_dir: tuple[float, float] | None = None

        while True:
            options = unvisited(cur)
            if not options:
                break
            if len(options) == 1 or prev_dir is None:
                # Prefer moving rightward slightly at initial ties.
                nxt = max(options, key=lambda nb: (nb[0] - cur[0]) * 1.0 - abs(nb[1] - cur[1]) * 0.2)
            else:
                pdx, pdy = prev_dir
                def score(nb: tuple[int, int]) -> float:
                    dx, dy = float(nb[0] - cur[0]), float(nb[1] - cur[1])
                    ln = math.hypot(dx, dy) or 1.0
                    return (dx * pdx + dy * pdy) / ln
                nxt = max(options, key=score)

            visited_edges.add(edge_key(cur, nxt))
            dx, dy = float(nxt[0] - cur[0]), float(nxt[1] - cur[1])
            ln = math.hypot(dx, dy) or 1.0
            prev_dir = (dx / ln, dy / ln)
            cur = nxt
            stroke.append((float(cur[0]), float(cur[1])))

        return stroke

    strokes: list[list[tuple[float, float]]] = []

    # First pass: trace starting from leftmost endpoints (natural handwriting start).
    endpoints = sorted([n for n, ns in adj.items() if len(ns) == 1], key=lambda p: (p[0], p[1]))
    for ep in endpoints:
        while unvisited(ep):
            s = trace_from(ep)
            if len(s) >= 2:
                strokes.append(s)

    # Second pass: closed loops or remaining edges starting from leftmost remaining node.
    remaining = sorted(adj.keys(), key=lambda p: (p[0], p[1]))
    for node in remaining:
        while unvisited(node):
            s = trace_from(node)
            if len(s) >= 2:
                strokes.append(s)

    # Filter tiny specks.
    cleaned: list[list[tuple[float, float]]] = []
    for s in strokes:
        length = sum(math.hypot(s[i][0] - s[i - 1][0], s[i][1] - s[i - 1][1]) for i in range(1, len(s)))
        if length < 3.0 and len(strokes) > 1:
            continue
        smoothed = smooth_points(s, passes=2)
        simplified = rdp(smoothed, eps=1.35)
        if len(simplified) >= 2:
            cleaned.append(simplified)

    # Sort strokes naturally: main body strokes left-to-right, tiny dots/crossbars last.
    def sort_key(s: list[tuple[float, float]]) -> tuple[int, float, float]:
        length = sum(math.hypot(s[i][0] - s[i - 1][0], s[i][1] - s[i - 1][1]) for i in range(1, len(s)))
        avg_y = sum(p[1] for p in s) / len(s)
        is_diacritic = 1 if (length < 48.0 and avg_y < BASELINE_Y - EM_SIZE * 0.36) else 0
        # Ensure stroke starts on the left side when it's mostly horizontal.
        return (is_diacritic, s[0][0], s[0][1])

    cleaned.sort(key=sort_key)

    # For diacritic-like horizontal bars (e.g. t crossbar), ensure left->right orientation.
    for i, s in enumerate(cleaned):
        if len(s) >= 2 and s[-1][0] < s[0][0] - 20 and abs(s[-1][1] - s[0][1]) < abs(s[-1][0] - s[0][0]) * 0.55:
            cleaned[i] = list(reversed(s))

    return cleaned


def main() -> None:
    font = ImageFont.truetype(str(FONT_PATH), EM_SIZE)
    glyphs: dict[str, dict] = {}

    for code in range(32, 127):
        ch = chr(code)
        advance_px = float(font.getlength(ch))
        if ch == " ":
            glyphs[ch] = {"advance": round(advance_px / EM_SIZE, 4), "strokes": []}
            continue

        canvas_w = max(240, int(advance_px) + PAD * 2 + 120)
        canvas_h = EM_SIZE + PAD * 2 + 120
        img = Image.new("L", (canvas_w, canvas_h), 0)
        draw = ImageDraw.Draw(img)
        draw.text((ORIGIN_X, BASELINE_Y), ch, fill=255, font=font, anchor="ls")

        arr = np.array(img)
        binary = arr > 96
        if not binary.any():
            glyphs[ch] = {"advance": round(advance_px / EM_SIZE, 4), "strokes": []}
            continue

        skel = skeletonize(binary)
        raw_strokes = trace_skeleton(skel)

        norm_strokes = []
        for s in raw_strokes:
            norm_strokes.append([
                [round((x - ORIGIN_X) / EM_SIZE, 4), round((y - BASELINE_Y) / EM_SIZE, 4)]
                for x, y in s
            ])

        glyphs[ch] = {
            "advance": round(advance_px / EM_SIZE, 4),
            "strokes": norm_strokes,
        }

    # Verify a few key letters got clean strokes.
    payload = {
        "font": "Sacramento-Regular.ttf",
        "license": "SIL Open Font License 1.1",
        "unitsPerEm": 1.0,
        "glyphs": glyphs,
    }
    OUT_PATH.write_text(json.dumps(payload, separators=(",", ":")), encoding="utf-8")
    total_strokes = sum(len(g["strokes"]) for g in glyphs.values())
    print(f"Wrote {OUT_PATH} ({OUT_PATH.stat().st_size} bytes), {len(glyphs)} glyphs, {total_strokes} strokes")
    for sample in ["S", "o", "f", "t", "r", "a", "i", "n", "m", "l", "g", "h"]:
        g = glyphs[sample]
        pts = sum(len(s) for s in g["strokes"])
        print(f"  '{sample}': advance={g['advance']:.3f}, strokes={len(g['strokes'])}, points={pts}")


if __name__ == "__main__":
    main()

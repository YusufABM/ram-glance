"""Draws the README illustrations as SVG, using the same sizes and colours as RamGlance.cs.

Run:  python docs/make_illustrations.py
The numbers are example values, not a live reading.
"""
from pathlib import Path

OUT = Path(__file__).parent
FONT = "'Segoe UI Variable Text','Segoe UI',-apple-system,BlinkMacSystemFont,'Helvetica Neue',Arial,sans-serif"
SEMI = "'Segoe UI Variable Text Semibold','Segoe UI Semibold','Segoe UI',-apple-system,BlinkMacSystemFont,Arial,sans-serif"

PILL = "rgba(20,20,22,0.91)"
WHITE, DIM, FAINT = "#ffffff", "#cbcbcc", "#9a9a9e"
TRACK = "rgba(255,255,255,0.27)"
GOOD, WARN, CRIT = "#6ccb5f", "#ffb900", "#ff6b6b"
DIVIDER = "rgba(255,255,255,0.18)"
H = 38


def level(p, normal):
    return CRIT if p >= 90 else WARN if p >= 75 else normal


def text(x, y, s, size, color, weight=400, anchor="start", family=FONT):
    return (f'<text x="{x}" y="{y}" font-family="{family}" font-size="{size}" font-weight="{weight}" '
            f'fill="{color}" text-anchor="{anchor}" dominant-baseline="central">{s}</text>')


def bar(x, y, w, p):
    fill = max(4, w * min(max(p, 0), 100) / 100)
    return (f'<rect x="{x}" y="{y}" width="{w}" height="4" rx="2" fill="{TRACK}"/>'
            f'<rect x="{x}" y="{y}" width="{fill:.1f}" height="4" rx="2" fill="{level(p, GOOD)}"/>')


# ---- pills -----------------------------------------------------------------------------------
def pill_rows(x, y, metrics):
    """1-2 metrics: name, bar, percentage right after it, detail right-aligned (width 236)."""
    w = 236
    out = [f'<g transform="translate({x},{y})">', f'<rect width="{w}" height="{H}" rx="8" fill="{PILL}"/>']
    ys = [11] if len(metrics) == 1 else [3, 19]
    for ry, (name, p, detail) in zip(ys, metrics):
        c = ry + 8
        out.append(text(9, c, name, 12, WHITE, 700))
        out.append(bar(59, ry + 6, 52, p))
        out.append(text(117, c, f"{p}%", 12, level(p, WHITE), 700))
        out.append(text(w - 9, c + 0.5, detail, 11.3, DIM, anchor="end"))
    out.append("</g>")
    return "".join(out), w


def pill_cols(x, y, metrics, widths):
    """3+ metrics: name and detail on top, bar with the percentage right after it below."""
    w = 10 * 2 + sum(widths) + 13 * (len(metrics) - 1)
    out = [f'<g transform="translate({x},{y})">', f'<rect width="{w}" height="{H}" rx="8" fill="{PILL}"/>']
    cx = 10
    for i, ((name, p, detail), cw) in enumerate(zip(metrics, widths)):
        if i:
            out.append(f'<rect x="{cx - 7}" y="8" width="1" height="22" fill="{DIVIDER}"/>')
        out.append(text(cx, 10, name, 12, WHITE, 700))
        out.append(text(cx + cw, 10.5, detail, 11.3, DIM, anchor="end"))
        out.append(bar(cx, 26, 56, p))
        out.append(text(cx + 62, 28, f"{p}%", 12, level(p, WHITE), 700))
        cx += cw + 13
    out.append("</g>")
    return "".join(out), w


def svg(w, h, body, scale=2, bg=True):
    back = (f'<defs><linearGradient id="wp" x1="0" x2="1"><stop offset="0" stop-color="#4f6178"/>'
            f'<stop offset=".5" stop-color="#77848f"/><stop offset="1" stop-color="#9c8467"/></linearGradient></defs>'
            f'<rect width="{w}" height="{h}" rx="10" fill="url(#wp)"/>') if bg else ""
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{w * scale}" height="{h * scale}" '
            f'viewBox="0 0 {w} {h}">{back}{body}</svg>\n')


def label(x, y, s, size=11.5, color="#ffffff", weight=600):
    return text(x, y, s, size, color, weight, family=SEMI)


RAM_W, COMMIT_W, CPU_W, CLAUDE_W = 112, 128, 112, 96


def system_cols(ram, commit, cpu, ram_gb, commit_gb, top):
    return [("RAM", ram, f"{ram_gb:.1f} / 15.7 GB"), ("Commit", commit, f"{commit_gb:.1f} / 30.7 GB"), ("CPU", cpu, top)]


# ---- 1. hero: the two pills stacked, large ----------------------------------------------------
def hero():
    a, wa = pill_rows(0, 0, [("RAM", 64, "10.1 / 15.7 GB"), ("CPU", 23, "firefox 9%")])
    b, wb = pill_cols(0, 0, [("5h", 32, "17:30"), ("Week", 70, "Mon 12:00"), ("Fable", 93, "Mon 12:00")], [CLAUDE_W] * 3)
    W = max(wa, wb) + 28
    body = (f'<g transform="translate({(W - wa) / 2},14)">{a}</g>'
            f'<g transform="translate({(W - wb) / 2},{14 + H + 12})">{b}</g>')
    (OUT / "pills.svg").write_text(svg(W, 14 + H + 12 + H + 14, body, scale=3), encoding="utf-8")


# ---- logo: a dark tile with three level bars (green, yellow, red) -------------------------------
def logo():
    bars = [(GOOD, 0.46), (WARN, 0.78), (CRIT, 0.93)]
    out = ['<svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" viewBox="0 0 128 128">',
           '<defs><linearGradient id="t" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#2a2a2e"/>'
           '<stop offset="1" stop-color="#141416"/></linearGradient></defs>',
           '<rect x="4" y="4" width="120" height="120" rx="28" fill="url(#t)" stroke="#3e3e42" stroke-width="2"/>']
    for i, (col, f) in enumerate(bars):
        y = 34 + i * 26
        out.append(f'<rect x="26" y="{y}" width="76" height="12" rx="6" fill="rgba(255,255,255,0.16)"/>')
        out.append(f'<rect x="26" y="{y}" width="{76 * f:.1f}" height="12" rx="6" fill="{col}"/>')
    out.append('</svg>\n')
    (OUT / "logo.svg").write_text("".join(out), encoding="utf-8")


# ---- 2. levels: the same pill at 30 / 70 / 80 / 90 % ------------------------------------------
def levels():
    rows = [
        (30, 34, 4.7, 10.4, "30%", "Plenty of room", GOOD),
        (70, 66, 11.0, 20.3, "70%", "Busy, still fine", GOOD),
        (80, 78, 12.6, 23.9, "80%", "Getting close (75%+)", WARN),
        (90, 92, 14.1, 28.2, "90%", "Critical (90%+)", CRIT),
    ]
    body, y = [], 14
    for ram, commit, rg, cg, big, desc, col in rows:
        body.append(f'<circle cx="22" cy="{y + 19}" r="5" fill="{col}"/>')
        body.append(label(34, y + 12, big, 15, "#ffffff", 700))
        body.append(label(34, y + 28, desc, 11, "rgba(255,255,255,0.85)", 500))
        p, _ = pill_rows(180, y, [("RAM", ram, f"{rg:.1f} / 15.7 GB"), ("Commit", commit, f"{cg:.1f} / 30.7 GB")])
        body.append(p)
        y += 52
    (OUT / "levels.svg").write_text(svg(430, y + 2, "".join(body)), encoding="utf-8")


# ---- 3. layouts: 1, 2 and 3 metrics ------------------------------------------------------------
def layouts():
    body, y = [], 14
    items = [
        ("1 shown", "one row", lambda yy: pill_rows(150, yy, [("RAM", 64, "10.1 / 15.7 GB")])),
        ("2 shown", "stacked rows", lambda yy: pill_rows(150, yy, [("RAM", 64, "10.1 / 15.7 GB"), ("Commit", 61, "18.9 / 30.7 GB")])),
        ("3 shown", "columns", lambda yy: pill_cols(150, yy, system_cols(64, 61, 23, 10.1, 18.9, "firefox 9%"), [RAM_W, COMMIT_W, CPU_W])),
    ]
    W = 0
    for title, sub, make in items:
        body.append(label(18, y + 12, title, 14, "#ffffff", 700))
        body.append(label(18, y + 28, sub, 11, "rgba(255,255,255,0.85)", 500))
        p, w = make(y)
        body.append(p)
        W = max(W, 150 + w + 16)
        y += 52
    (OUT / "layouts.svg").write_text(svg(W, y + 2, "".join(body)), encoding="utf-8")


# ---- hover cards -------------------------------------------------------------------------------
CARD_BG, CARD_BORDER, CARD_WHITE, CARD_DIM, CARD_FAINT = "#202022", "#3e3e42", "#f5f5f5", "#a0a0a4", "#78787c"


class Card:
    """Same structure as the Tip class in RamGlance.cs: title, notes, gaps and aligned tables."""

    def __init__(self, width):
        self.w, self.y, self.parts = width, 11, []

    def title(self, s, color=CARD_WHITE):
        self.parts.append(text(14, self.y + 10, s, 13, color, 600, family=SEMI)); self.y += 20; return self

    def note(self, s, color=CARD_DIM):
        self.parts.append(text(14, self.y + 10, s, 12.5, color)); self.y += 20; return self

    def gap(self):
        self.y += 10; return self

    def table(self, cols, header, rows):
        """cols: list of (width, align). rows: list of (cells, colors)."""
        def cells(vals, font, size, weight, colors):
            x = 14
            for (cw, align), v, c in zip(cols, vals, colors):
                ax, anchor = (x + cw, "end") if align == "r" else (x, "start")
                self.parts.append(text(ax, self.y + 10, v, size, c, weight, anchor=anchor, family=font))
                x += cw + 22
        total = sum(c[0] for c in cols) + 22 * (len(cols) - 1)
        cells(header, SEMI, 11, 600, [CARD_FAINT] * len(cols))
        self.parts.append(f'<rect x="14" y="{self.y + 18}" width="{total}" height="1" fill="{CARD_BORDER}"/>')
        self.y += 20
        for vals, colors in rows:
            cells(vals, FONT, 12.5, 400, colors)
            self.y += 20
        return self

    def render(self, x, y):
        h = self.y + 11
        return (f'<g transform="translate({x},{y})"><rect x="0.5" y="0.5" width="{self.w - 1}" height="{h - 1}" rx="6" '
                f'fill="{CARD_BG}" stroke="{CARD_BORDER}"/>{"".join(self.parts)}</g>'), h


def ram_card(left, ram_used, commit_used, commit_pct, apps, busiest):
    c = Card(424)
    c.title(f"{left:.1f} GB left before Windows runs out of memory", level(commit_pct, CARD_WHITE))
    c.note(f"RAM {ram_used:.1f} of 15.7 GB · Commit {commit_used:.1f} of 30.7 GB")
    c.gap()
    W, D, F = CARD_WHITE, CARD_DIM, CARD_FAINT
    c.table([(130, "l"), (44, "l"), (76, "r"), (76, "r")], ["BIGGEST APPS", "", "IN RAM", "RESERVED"],
            [([n, k, f"{r:.1f} GB", f"{s:.1f} GB"], [W, F, D, W]) for n, k, r, s in apps])
    c.gap().note("Reserved = memory promised to the app. It counts toward Commit.", CARD_FAINT)
    c.gap()
    c.table([(118, "l"), (40, "r")], ["BUSIEST APPS", "CPU"], [([n, f"{p}%"], [W, W]) for n, p in busiest])
    return c


def hover_ram():
    cards = [
        ("Relaxed", GOOD, ram_card(19.6, 5.2, 11.1, 36,
            [("firefox", "×18", 1.6, 2.1), ("code", "×9", 0.8, 1.2), ("Slack", "×7", 0.3, 0.7), ("svchost", "×94", 0.9, 0.5), ("explorer", "", 0.2, 0.4), ("Teams", "×5", 0.2, 0.4)],
            [("firefox", 4), ("code", 2), ("svchost", 1)])),
        ("Getting tight", WARN, ram_card(6.4, 12.6, 24.3, 79,
            [("firefox", "×36", 4.9, 5.7), ("node", "×26", 1.1, 3.2), ("code", "×12", 1.4, 2.0), ("Slack", "×7", 0.3, 0.7), ("svchost", "×96", 1.0, 0.6), ("explorer", "", 0.3, 0.6)],
            [("firefox", 15), ("node", 9), ("code", 3)])),
        ("Critical", CRIT, ram_card(2.3, 14.4, 28.4, 92,
            [("firefox", "×41", 5.8, 8.9), ("node", "×31", 2.4, 6.1), ("code", "×14", 1.9, 3.0), ("Docker", "×6", 1.2, 2.4), ("svchost", "×96", 1.0, 0.6), ("Slack", "×7", 0.3, 0.7)],
            [("node", 41), ("firefox", 22), ("MsMpEng", 6)])),
    ]
    body, x, H_ = [], 14, 0
    for name, col, card in cards:
        body.append(f'<circle cx="{x + 6}" cy="22" r="5" fill="{col}"/>')
        body.append(label(x + 18, 22, name, 14, "#ffffff", 700))
        g, h = card.render(x, 38)
        body.append(g); H_ = max(H_, h)
        x += card.w + 16
    (OUT / "hover-ram.svg").write_text(svg(x - 2, 38 + H_ + 14, "".join(body), scale=1.6), encoding="utf-8")


def claude_card(rows, updated="14:01", warn=None):
    c = Card(476)
    c.title("Claude plan limits").gap()
    W, D = CARD_WHITE, CARD_DIM
    c.table([(104, "l"), (40, "r"), (128, "l"), (110, "l")], ["LIMIT", "USED", "RESETS", "AT THIS PACE"],
            [([n, f"{p}%", r, pace], [W, level(p, W), D, WARN if full else D]) for n, p, r, pace, full in rows])
    c.gap()
    if warn:
        c.note("⚠ " + warn, WARN)
    c.note(f"Updated {updated} · refreshes every minute", CARD_FAINT)
    return c


def hover_claude():
    cards = [
        ("On track", GOOD, claude_card([
            ("5-hour", 22, "17:30 · in 3h 27m", "~58% at reset", False),
            ("Weekly", 31, "Mon 12:00", "~62% at reset", False),
            ("Fable weekly", 38, "Mon 12:00", "~74% at reset", False)])),
        ("Will run out", WARN, claude_card([
            ("5-hour", 61, "17:30 · in 3h 27m", "full 15:52", True),
            ("Weekly", 70, "Mon 12:00", "full Sun 09:17", True),
            ("Fable weekly", 93, "Mon 12:00", "full Sat 19:15", True)], warn=None)),
        ("Offline", CRIT, claude_card([
            ("5-hour", 61, "17:30 · in 3h 27m", "full 15:52", True),
            ("Weekly", 70, "Mon 12:00", "full Sun 09:17", True),
            ("Fable weekly", 93, "Mon 12:00", "full Sat 19:15", True)], updated="13:42", warn="Offline")),
    ]
    body, y, W = [], 14, 0
    for name, col, card in cards:
        body.append(f'<circle cx="20" cy="{y + 8}" r="5" fill="{col}"/>')
        body.append(label(32, y + 8, name, 14, "#ffffff", 700))
        g, h = card.render(14, y + 24)
        body.append(g)
        y += 24 + h + 18
        W = card.w + 28
    (OUT / "hover-claude.svg").write_text(svg(W, y - 4, "".join(body), scale=1.6), encoding="utf-8")


if __name__ == "__main__":
    logo(); hero(); levels(); layouts(); hover_ram(); hover_claude()
    print("written:", ", ".join(sorted(p.name for p in OUT.glob("*.svg"))))

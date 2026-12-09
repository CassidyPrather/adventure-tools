#!/usr/bin/env python3
"""Draws the presence diagram: who sees and hears whom.

    tools/presence_diagram.py           # write the SVG and export the PNG
    tools/presence_diagram.py --svg     # write the SVG only

Writes Documentation~/presence-diagram.svg and, with Inkscape (on PATH, at
$INKSCAPE, or where Windows installs it), Documentation~/presence-diagram.png
at 2048 px. The README shows the PNG, and wirenook-world hangs it in the hall.

Every word on it is a name the menu uses or one of "sees", "hears", "can't
see", "can't hear". What each line says is worked out below by the rule of
Runtime/Core/PresenceModel.cs, written again in a few lines: change one and
change the other.

The pictures are the menu's own icons and the colours are the wirenook
palette's, both from the sibling wirenook-assets checkout, which sits next to
this repo both as a submodule and as a separate clone.
"""

import json
import os
import pathlib
import re
import shutil
import subprocess
import sys
from dataclasses import dataclass

REPO = pathlib.Path(__file__).resolve().parents[1]
ASSETS = REPO.parent / "wirenook-assets" / "Packages" / "net.wirenook.assets"
OUT = REPO / "Documentation~" / "presence-diagram.svg"
WIDTH, HEIGHT = 2048, 1152

# ---------------------------------------------------------------- the rule (PresenceModel)

EVERYONE, BACKSTAGE, CHOSEN = "everyone", "backstage", "chosen"


@dataclass(frozen=True)
class Viewer:
    backstage: bool = False
    audience: bool = False
    chosen: bool = False
    sees_audience: bool = False


@dataclass(frozen=True)
class Wearer:
    tragedian: bool
    shown: str
    heard: str
    to_audience: bool = False
    unseen: bool = False


def inner(wearer: Wearer, viewer: Viewer) -> bool:
    if wearer.tragedian:
        return viewer.backstage or (wearer.to_audience and viewer.audience)
    return viewer.audience or viewer.sees_audience


def reaches(wearer: Wearer, reach: str, viewer: Viewer) -> bool:
    return inner(wearer, viewer) or reach == EVERYONE or (reach == CHOSEN and viewer.chosen)


def seen(wearer: Wearer, viewer: Viewer) -> bool:
    return reaches(wearer, wearer.shown, viewer) and (not wearer.unseen or viewer.backstage)


def audible(wearer: Wearer, viewer: Viewer) -> bool:
    return reaches(wearer, wearer.heard, viewer) or (wearer.tragedian and viewer.audience and wearer.heard == CHOSEN)


# The menu's presets, in its order, with its icons (Editor/Presence.cs).
PRESETS = [
    ("Everyone", "on-stage", EVERYONE, EVERYONE),
    ("Backstage", "backstage", BACKSTAGE, BACKSTAGE),
    ("Narrate", "narrate", BACKSTAGE, EVERYONE),
    ("Whisper", "whisper", BACKSTAGE, CHOSEN),
    ("Appear", "appear", CHOSEN, CHOSEN),
]

TRAGEDIAN = Viewer(backstage=True, sees_audience=True)  # "See the audience" loads on
AUDIENCE = Viewer(audience=True)
PLAYER = Viewer()
THE_CHOSEN = Viewer(chosen=True)

# As each side loads: a tragedian Backstage, the audience shown to and heard by the audience.
LOADED_TRAGEDIAN = Wearer(True, BACKSTAGE, BACKSTAGE)
LOADED_AUDIENCE = Wearer(False, BACKSTAGE, BACKSTAGE)

# ---------------------------------------------------------------- the house look

_LAYOUT = ASSETS / "Textures" / "wirenook-palette.json"
if not _LAYOUT.exists():
    raise SystemExit(f"presence-diagram: missing {_LAYOUT}; check out wirenook-assets beside this repository")
PALETTE = {name: swatch["color"] for name, swatch in json.loads(_LAYOUT.read_text(encoding="utf-8"))["swatches"].items()}

GROUND = PALETTE["night-1"]
PANEL = PALETTE["night-4"]
TEXT = PALETTE["ice"]
QUIET = PALETTE["lilac-0"]
YES = PALETTE["leaf"]
NO = PALETTE["glow-red"]
MAYBE = PALETTE["glow-orange"]
RULE = PALETTE["grey-dark"]

SIDES = {
    # name, icon, rim
    "tragedians": ("Tragedians", "game-master", PALETTE["lavender"]),
    "audience": ("Audience", "audience", PALETTE["teal"]),
    "players": ("Players", "player", PALETTE["brass"]),
}

FONT = "Arial, Helvetica, sans-serif"

# ---------------------------------------------------------------- the menu's icons

ICONS = ASSETS / "Icons"
_symbols: dict[str, str] = {}
_shared: list[str] = []


def icon(name: str) -> str:
    """The id of a <symbol> holding the menu icon of that name."""
    if name not in _symbols:
        path = ICONS / f"{name}.svg"
        if not path.exists():
            raise SystemExit(f"presence-diagram: no icon {path}")
        source = path.read_text(encoding="utf-8")
        style = re.search(r"<style>.*?</style>", source, re.S).group(0)
        extrude = re.search(r'<filter id="extrude".*?</filter>', source, re.S).group(0)
        if not _shared:
            _shared.extend([style, extrude])
        elif [style, extrude] != _shared:
            raise SystemExit(f"presence-diagram: {name}.svg has a style of its own; every icon is to share one")
        body = re.search(r'<g filter="url\(#extrude\)">(.*?)</g>\s*</svg>', source, re.S).group(1)
        _symbols[name] = f'<symbol id="icon-{name}" viewBox="0 0 256 256"><g filter="url(#extrude)">{body}</g></symbol>'
    return f"icon-{name}"


def place(name: str, cx: float, cy: float, size: float) -> str:
    """A menu icon centred on a point. The drawing is composed around (122, 122) of 256."""
    scale = size / 256
    x, y = cx - 122 * scale, cy - 122 * scale
    return f'<use href="#{icon(name)}" x="{x:.1f}" y="{y:.1f}" width="{size:.1f}" height="{size:.1f}"/>'


# Two sides have no control of their own on any menu, so no icon. They are
# drawn here in the icons' own words (Icons/README.md): "a solid bust is
# somebody seen" for the players, and the audience as the row of lavender
# busts it is in "see-audience", "seen-by-audience" and "shown-audience".
DRAWN = {
    "player": '<path class="body" d="M 60,206 Q 60,128 122,128 Q 184,128 184,206 Z"/>'
              '<circle class="body" cx="122" cy="76" r="34"/>',
    "audience": '<circle class="soft" cx="58" cy="108" r="24"/><circle class="soft" cx="122" cy="96" r="26"/>'
                '<circle class="soft" cx="186" cy="108" r="24"/>'
                '<path class="soft" d="M 22,190 L 22,170 Q 22,140 58,140 Q 94,140 94,170 L 94,190 Z"/>'
                '<path class="soft" d="M 150,190 L 150,170 Q 150,140 186,140 Q 222,140 222,170 L 222,190 Z"/>'
                '<path class="soft" d="M 82,196 L 82,166 Q 82,130 122,130 Q 162,130 162,166 L 162,196 Z"/>',
}


def picture(name: str, cx: float, cy: float, size: float) -> str:
    """A menu icon, or one of the two drawn here, centred on a point."""
    if name in DRAWN:
        icon("presence")  # the shared style and extrusion, whichever icon brings them
        _symbols.setdefault(f"drawn-{name}", f'<symbol id="icon-{name}" viewBox="0 0 256 256">'
                                             f'<g filter="url(#extrude)">{DRAWN[name]}</g></symbol>')
        scale = size / 256
        return f'<use href="#icon-{name}" x="{cx - 122 * scale:.1f}" y="{cy - 122 * scale:.1f}" width="{size:.1f}" height="{size:.1f}"/>'
    return place(name, cx, cy, size)


# ---------------------------------------------------------------- drawing

def text(x, y, words, size, fill=TEXT, bold=False, anchor="start") -> str:
    weight = ' font-weight="bold"' if bold else ""
    return f'<text x="{x}" y="{y}" font-size="{size}"{weight} fill="{fill}" text-anchor="{anchor}">{words}</text>'


def says(sees: bool | None, hears: bool | None) -> list[tuple[str, str]]:
    """The two short lines an edge carries: what the viewer gets of the one seen."""
    lines = []
    if sees is not None:
        lines.append(("sees", YES) if sees else ("can't see", NO))
    if hears is not None:
        lines.append(("hears", YES) if hears else ("can't hear", NO))
    return lines


def label(x, y, lines, size=34, anchor="middle", gap=40) -> str:
    return "".join(text(x, y + i * gap, words.replace("'", "&#8217;"), size, colour, True, anchor)
                   for i, (words, colour) in enumerate(lines))


def colour_of(lines) -> str:
    colours = {colour for _, colour in lines}
    return colours.pop() if len(colours) == 1 else QUIET


def arrow(d: str, colour: str) -> str:
    marker = {YES: "yes", NO: "no"}.get(colour, "quiet")
    return f'<path d="{d}" fill="none" stroke="{colour}" stroke-width="6" stroke-linecap="round" marker-end="url(#head-{marker})"/>'


def badge(names: list[str], cx: float, cy: float, size: float = 76) -> str:
    """The menu switches that change an edge, on a disc of the panel so the line stops at them."""
    out = []
    width = size * len(names) + 8 * (len(names) - 1)
    out.append(f'<rect x="{cx - width / 2 - 10:.1f}" y="{cy - size / 2 - 10:.1f}" width="{width + 20:.1f}" '
               f'height="{size + 20:.1f}" rx="{size / 2 + 10:.1f}" fill="{PANEL}" stroke="{RULE}" stroke-width="3"/>')
    for i, name in enumerate(names):
        out.append(place(name, cx - width / 2 + size / 2 + i * (size + 8), cy, size))
    return "".join(out)


def node(key: str, cx: float, cy: float, r: float = 108, below: bool = False) -> str:
    """A side: its picture in a ring of its colour, and its name over it (or under it)."""
    name, icon_name, rim = SIDES[key]
    return (f'<circle cx="{cx}" cy="{cy}" r="{r}" fill="{PALETTE["night-0"]}" stroke="{rim}" stroke-width="7"/>'
            + picture(icon_name, cx, cy, r * 1.45) + text(cx, cy + r + 52 if below else cy - r - 26, name, 42, rim, True, "middle"))


def eye_and_ear(cx, cy, colour, struck=False) -> str:
    """The eye and the ear that stand over heads (not menu icons: the shapes in the world)."""
    out = [f'<g transform="translate({cx},{cy}) scale(1.25)" fill="{colour}" stroke="{colour}">',
           '<use href="#eye"/><use href="#ear" y="62"/>']
    if struck:
        out.append('<line x1="-21" y1="21" x2="21" y2="-21" stroke-width="6"/>'
                   '<line x1="-21" y1="83" x2="21" y2="41" stroke-width="6"/>')
    out.append("</g>")
    return "".join(out)


def loaded_graph() -> list[str]:
    """Left: the three sides as everyone loads, and on each line the menu switch that changes it."""
    out = [f'<rect x="40" y="150" width="1010" height="962" rx="24" fill="{PANEL}"/>',
           text(80, 212, "As it loads", 36, QUIET, True)]
    t, a, p = (290, 470), (800, 470), (545, 900)
    r = 108

    def edge(sees, hears):
        lines = says(sees, hears)
        return lines, colour_of(lines)

    # Each side sees its own: a loop on its outer side.
    lines, colour = edge(seen(LOADED_TRAGEDIAN, TRAGEDIAN), audible(LOADED_TRAGEDIAN, TRAGEDIAN))
    out.append(arrow(f"M {t[0] - 76},{t[1] - 78} C {t[0] - 250},{t[1] - 170} {t[0] - 250},{t[1] + 170} {t[0] - 92},{t[1] + 66}", colour))
    out.append(label(t[0] - 196, t[1] + 172, lines))
    lines, colour = edge(seen(LOADED_AUDIENCE, AUDIENCE), audible(LOADED_AUDIENCE, AUDIENCE))
    out.append(arrow(f"M {a[0] + 76},{a[1] - 78} C {a[0] + 250},{a[1] - 170} {a[0] + 250},{a[1] + 170} {a[0] + 92},{a[1] + 66}", colour))
    out.append(label(a[0] + 196, a[1] + 172, lines))

    # Tragedians and audience, both ways.
    middle = (t[0] + a[0]) / 2
    lines, colour = edge(seen(LOADED_AUDIENCE, TRAGEDIAN), audible(LOADED_AUDIENCE, TRAGEDIAN))
    out.append(arrow(f"M {t[0] + r + 12},{t[1] - 48} L {a[0] - r - 22},{a[1] - 48}", colour))
    out.append(badge(["see-audience"], middle, a[1] - 48))
    out.append(label(middle, t[1] - 146, lines))
    lines, colour = edge(seen(LOADED_TRAGEDIAN, AUDIENCE), audible(LOADED_TRAGEDIAN, AUDIENCE))
    out.append(arrow(f"M {a[0] - r - 12},{a[1] + 48} L {t[0] + r + 22},{t[1] + 48}", colour))
    out.append(badge(["seen-by-audience"], middle, a[1] + 48))
    out.append(label(middle, t[1] + 136, lines))

    # Players, who carry no presence, toward each side.
    def toward(start, end, gap_start, gap_end):
        dx, dy = end[0] - start[0], end[1] - start[1]
        length = (dx * dx + dy * dy) ** 0.5
        ux, uy = dx / length, dy / length
        return (start[0] + ux * gap_start, start[1] + uy * gap_start), (end[0] - ux * gap_end, end[1] - uy * gap_end)

    lines, colour = edge(seen(LOADED_TRAGEDIAN, PLAYER), audible(LOADED_TRAGEDIAN, PLAYER))
    (x1, y1), (x2, y2) = toward(p, t, r + 12, r + 22)
    out.append(arrow(f"M {x1:.0f},{y1:.0f} L {x2:.0f},{y2:.0f}", colour))
    out.append(badge(["presence"], (x1 + x2) / 2, (y1 + y2) / 2))
    out.append(label((x1 + x2) / 2 - 70, (y1 + y2) / 2 + 100, lines, anchor="end"))
    lines, colour = edge(seen(LOADED_AUDIENCE, PLAYER), audible(LOADED_AUDIENCE, PLAYER))
    (x1, y1), (x2, y2) = toward(p, a, r + 12, r + 22)
    out.append(arrow(f"M {x1:.0f},{y1:.0f} L {x2:.0f},{y2:.0f}", colour))
    out.append(badge(["shown-everyone", "heard-everyone"], (x1 + x2) / 2, (y1 + y2) / 2, 66))
    out.append(label((x1 + x2) / 2 + 70, (y1 + y2) / 2 + 100, lines, anchor="start"))

    out += [node("tragedians", *t, r), node("audience", *a, r), node("players", *p, r, below=True)]
    return out


def presets_table() -> list[str]:
    """Right: what each of a tragedian's presets lets players, the chosen and the audience get."""
    left, top, right = 1080, 150, 2008
    out = [f'<rect x="{left}" y="{top}" width="{right - left}" height="662" rx="24" fill="{PANEL}"/>',
           place("game-master", left + 64, top + 58, 64),
           text(left + 112, top + 70, "Tragedian presets", 36, QUIET, True)]
    columns = [("Players", "player", PLAYER, PALETTE["brass"]),
               ("The chosen", "choose", THE_CHOSEN, PALETTE["pink"]),
               ("Audience", "audience", AUDIENCE, PALETTE["teal"])]
    x0, step = left + 420, 206
    for i, (name, icon_name, _, colour) in enumerate(columns):
        cx = x0 + i * step
        out.append(picture(icon_name, cx, top + 132, 72))
        out.append(text(cx, top + 200, name, 30, colour, True, "middle"))
    out.append(f'<line x1="{left + 36}" y1="{top + 222}" x2="{right - 36}" y2="{top + 222}" stroke="{RULE}" stroke-width="3"/>')

    rows = [(name, icon_name, Wearer(True, shown, heard)) for name, icon_name, shown, heard in PRESETS]
    y = top + 268
    for index, (name, icon_name, wearer) in enumerate(rows):
        if index % 2 == 0:
            out.append(f'<rect x="{left + 24}" y="{y - 30}" width="{right - left - 48}" height="66" rx="12" fill="{GROUND}" opacity="0.45"/>')
        out.append(place(icon_name, left + 76, y + 6, 58))
        out.append(text(left + 124, y + 18, name, 32, TEXT, True))
        for i, (_, _, viewer, _) in enumerate(columns):
            out.append(label(x0 + i * step, y - 2, says(seen(wearer, viewer), audible(wearer, viewer)), size=28, gap=31))
        y += 66

    # The invisible switch hides the wearer from all three, whatever the preset; hearing is the preset's.
    out.append(f'<line x1="{left + 36}" y1="{y - 22}" x2="{right - 36}" y2="{y - 22}" stroke="{RULE}" stroke-width="3"/>')
    hidden = [seen(Wearer(True, shown, heard, unseen=True), viewer)
              for _, _, shown, heard in PRESETS for _, _, viewer, _ in columns]
    assert not any(hidden), "the invisible switch is to hide a tragedian from everyone but backstage"
    y += 6
    out.append(place("unseen", left + 76, y + 6, 58))
    out.append(text(left + 124, y + 18, "Invisible", 32, TEXT, True))
    for i in range(len(columns)):
        out.append(label(x0 + i * step, y + 14, says(False, None), size=28))
    return out


def over_heads() -> list[str]:
    """Bottom right: the eye and the ear over the heads of people with presence."""
    left, top, right = 1080, 834, 2008
    out = [f'<rect x="{left}" y="{top}" width="{right - left}" height="278" rx="24" fill="{PANEL}"/>',
           text(left + 40, top + 62, "Over their heads", 36, QUIET, True)]
    signs = [(YES, False, says(True, True)),
             (MAYBE, False, [("the chosen", MAYBE)]),
             (NO, True, says(False, False))]
    for i, (colour, struck, lines) in enumerate(signs):
        cx = left + 110 + i * 300
        out.append(eye_and_ear(cx, top + 136, colour, struck))
        out.append(label(cx + 56, top + 162 + (20 if len(lines) == 1 else 0), lines, size=30, anchor="start", gap=38))
    return out


def svg() -> str:
    body = [f'<rect width="{WIDTH}" height="{HEIGHT}" fill="{GROUND}"/>',
            text(64, 104, "Who sees and hears whom", 60, TEXT, True)]
    body += loaded_graph() + presets_table() + over_heads()
    markers = "".join(
        f'<marker id="head-{key}" viewBox="0 0 10 10" refX="8" refY="5" markerWidth="5" markerHeight="5" orient="auto-start-reverse">'
        f'<path d="M0,0 L10,5 L0,10 z" fill="{colour}"/></marker>'
        for key, colour in (("yes", YES), ("no", NO), ("quiet", QUIET)))
    signs = ('<g id="eye"><circle r="17" fill="none" stroke-width="7"/><circle r="7"/></g>'
             '<g id="ear"><circle r="6"/><path d="M 14,-14 A 20,20 0 0 1 14,14 M 22,-22 A 31,31 0 0 1 22,22 '
             'M -14,-14 A 20,20 0 0 0 -14,14 M -22,-22 A 31,31 0 0 0 -22,22" fill="none" stroke-width="5.5" stroke-linecap="round"/></g>')
    defs = "\n    ".join(_shared + [markers, signs] + list(_symbols.values()))
    return (f'<?xml version="1.0" encoding="UTF-8"?>\n'
            f'<!-- Who sees and hears whom under presence (net.wirenook.adventure-tools).\n'
            f'     Written by tools/presence_diagram.py; edit that, not this. The icons are\n'
            f'     net.wirenook.assets\' menu icons, the colours its palette. -->\n'
            f'<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" '
            f'width="{WIDTH}" height="{HEIGHT}" viewBox="0 0 {WIDTH} {HEIGHT}" font-family="{FONT}">\n'
            f'  <defs>\n    {defs}\n  </defs>\n  ' + "\n  ".join(body) + "\n</svg>\n")


def inkscape() -> str:
    for candidate in (os.environ.get("INKSCAPE"), shutil.which("inkscape"),
                      r"C:\Program Files\Inkscape\bin\inkscape.exe"):
        if candidate and pathlib.Path(candidate).exists():
            return candidate
    raise SystemExit("presence-diagram: no Inkscape; put it on PATH or set $INKSCAPE, or pass --svg")


def main() -> int:
    document = svg()
    with open(OUT, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(document)
    print(f"wrote {OUT.relative_to(REPO)}")
    if "--svg" in sys.argv[1:]:
        return 0
    png = OUT.with_suffix(".png")
    subprocess.run([inkscape(), str(OUT), "-o", str(png), "-w", str(WIDTH)], check=True)
    print(f"wrote {png.relative_to(REPO)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())

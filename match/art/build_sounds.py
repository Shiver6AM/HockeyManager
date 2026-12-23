"""Cuts the game's recorded sounds out of recordings that are free for any use (Creative Commons 0), each named with who made it.

    blender -b --factory-startup -P match/art/build_sounds.py -- <folder with the recordings> match/unity/Assets/Match/Resources/Sounds [sheet.png]

The recordings aren't in the repository, only what's cut from them. Each is on https://freesound.org/s/<number>/ (its preview file, <number>_*.mp3).
What has no recording here (pads, gloves, the buzzer, the tunes) is still made by match/core/Sound.
"""
import glob
import os
import sys

import aud
import numpy as np

RATE = 44100
CREDITS = {
    161996: ("Hockey - Huge Body Check Hit Into Boards", "producerdan"), 450719: ("hockey outdoor puck hit board clean cu", "kyles"),
    593623: ("Skates on Ice", "Rehanjo"), 379329: ("Skating", "13FPanska_Marval_Lukas"), 154778: ("Hockey Stick On Ground", "jpkweli"),
    416981: ("Ice Hockey Practice round", "simonlabelle"), 542620: ("Hockey game_behind goal_wide_2", "fi2lcallpeace"),
    702099: ("Hockey arena goal horn with crowd applause", "SEF7"), 706497: ("Rogers Arena - NHL game atmosphere", "SEF7"),
    218318: ("Referee whistle blow, gymnasium", "SpliceSound"), 577098: ("Crowd, large outrage then booing reaction, hockey game, 2011", "TRP"),
    619007: ("crowd oh - disappointed", "mrrap4food"), 829453: ("Millerntor Stadium Crowd Reaction Excited 01", "itmightgetloud"),
    130568: ("RoaringCrowd", "benfree"), 435223: ("Tube hit 08, high+ringing", "dersinnsspace"), 617148: ("Metal Pole Smack", "adh.dreaming"),
    406490: ("hit - metallic - basketball hoop pipe 01", "Anthousai"), 504626: ("BODY FALL - V HVY - DIRT", "leonelmail"),
    264499: ("Crowd Ooohs and Ahhhs in Excitement", "noah0189"),
}
# sound: how loud its loudest moment is, how much of the building rings after it, and its takes: each a list of
# (recording, from, to, share, Hz below which it's cut, Hz above which it's cut) laid over one another.
CUTS = {
    "SlapShot": (.90, .16, [[(416981, 129.283, 129.74, 1, 90, 0), (450719, 3.915, 4.05, .35, 0, 1500)], [(416981, 209.0, 209.75, 1, 80, 0), (450719, 7.995, 8.12, .35, 0, 1500)], [(542620, 173.535, 174.25, 1, 80, 0), (450719, .335, .47, .4, 0, 1500)]]),
    "WristShot": (.55, .12, [[(542620, 75.93, 76.30, 1, 120, 0)], [(542620, 166.63, 167.10, 1, 90, 0)], [(416981, 113.375, 113.60, 1, 150, 0)]]),
    "Pass": (.38, .10, [[(154778, 12.87, 13.05, 1, 150, 0)], [(154778, 7.21, 7.40, 1, 150, 0)], [(154778, 15.60, 15.78, 1, 150, 0)], [(154778, 5.66, 5.84, 1, 150, 0)]]),
    "Receive": (.34, .10, [[(154778, 1.975, 2.12, 1, 150, 4500)], [(154778, 2.14, 2.30, 1, 150, 4500)], [(154778, 14.95, 15.10, 1, 150, 4500)]]),
    "Drop": (.45, .16, [[(154778, 15.60, 15.80, 1, 100, 3500), (450719, 12.775, 12.95, .3, 0, 0)]]),
    "Boards": (.80, .20, [[(450719, .33, .90, 1, 0, 0)], [(450719, 3.905, 4.45, 1, 0, 0)], [(450719, 7.985, 8.50, 1, 0, 0)], [(450719, 12.77, 13.30, 1, 0, 0)]]),
    "Glass": (.75, .10, [[(416981, 214.665, 215.60, 1, 60, 0)], [(416981, 117.33, 118.30, 1, 60, 0)]]),
    "Post": (.85, .18, [[(435223, 0, 1.9, 1, 250, 0), (617148, 0, .12, .7, 100, 0)]]),
    "Crossbar": (.85, .18, [[(406490, 0, 1.8, 1, 150, 0), (617148, 0, .12, .5, 100, 0)]]),
    "Hit": (.80, .20, [[(504626, .395, 1.0, 1, 0, 0), (450719, 3.915, 4.10, .22, 0, 900)], [(504626, .50, 1.1, 1, 0, 0), (450719, .335, .50, .30, 0, 900)]]),
    "Bump": (.45, 0, [[(504626, .395, .80, 1, 0, 1400)], [(504626, .50, .90, 1, 0, 1100)], [(504626, .395, .75, 1, 60, 800), (161996, 4.90, 5.2, .10, 0, 1200)]]),
    "Crash": (.95, .06, [[(161996, 4.66, 6.30, 1, 0, 0)], [(161996, 4.90, 6.40, 1, 0, 0), (450719, 7.99, 8.4, .6, 0, 2500)]]),
    "Stop": (.55, .08, [[(593623, 2.06, 2.62, 1, 200, 0)], [(593623, 4.72, 5.40, 1, 200, 0)], [(593623, 5.96, 6.50, 1, 200, 0)]]),
    "Stride": (.28, 0, [[(593623, .40, .78, 1, 300, 0)], [(593623, 1.62, 1.95, 1, 300, 0)], [(593623, 3.45, 3.86, 1, 300, 0)], [(379329, 1.88, 2.20, 1, 300, 0)], [(379329, 2.42, 2.72, 1, 300, 0)]]),
    "Whistle": (.55, .12, [[(218318, .055, 1.6, 1, 400, 0)]]),
    "Horn": (.92, 0, [[(702099, 3.55, 9.4, 1, 0, 0)]]),
    "Roar": (.90, 0, [[(829453, 33.2, 43.5, 1, 60, 0)], [(829453, 21.8, 28.0, 1, 60, 0)]]),
    "Ooh": (.70, .05, [[(577098, 1.72, 4.4, 1, 80, 0), (264499, 6.02, 7.5, .35, 150, 0)], [(577098, 11.0, 13.2, 1, 80, 0), (264499, 11.2, 12.9, .5, 150, 0)]]),
    "Groan": (.65, .10, [[(619007, .33, 2.2, 1, 80, 0), (706497, 10.0, 11.9, .3, 60, 0)]]),
    "Boo": (.60, 0, [[(577098, 16.9, 21.0, 1, 80, 0)]]),
}
LOOPS = {"Murmur": (.5, [(706497, 9.0, 21.0, 1, 50, 0)]), "Cheer": (.8, [(130568, 1.0, 18.5, 1, 60, 0), (829453, 34.0, 40.0, .55, 50, 0)])}


def band(a, low, high):
    """Cut below low and above high (Hz), gently."""
    if not low and not high:
        return a
    f, s = np.fft.rfftfreq(len(a), 1 / RATE), np.fft.rfft(a)
    if low:
        s *= 1 / np.sqrt(1 + (low / np.maximum(f, 1e-3)) ** 6)
    if high:
        s *= 1 / np.sqrt(1 + (f / high) ** 4)
    return np.fft.irfft(s, len(a))


def ringing(a, share, rng):
    """The building: a second of dull echo."""
    if not share:
        return a
    n = int(1.1 * RATE)
    t = np.arange(n) / RATE
    tail = band(rng.normal(size=n) * np.exp(-t * 5.5) * (t > .018), 120, 3200)
    tail /= np.sqrt((tail ** 2).sum())
    size = len(a) + n
    wet = np.fft.irfft(np.fft.rfft(a, size) * np.fft.rfft(tail, size), size)
    out = np.concatenate([a, np.zeros(n)])
    return out + wet * share * np.abs(a).max() / (np.abs(wet).max() + 1e-9) * 2


def faded(a, first, last):
    a = a.copy()
    i, j = max(1, int(first * RATE)), max(1, int(last * RATE))
    a[:i] *= np.linspace(0, 1, i)
    a[-j:] *= np.linspace(1, 0, j) ** 1.5
    return a


# How long before its loudest a sound may start: a knock has to be heard as the puck leaves the stick.
ATTACK = {"Crash": .012, "Stop": .05, "Stride": .03}
KNOCKS = ("SlapShot", "WristShot", "Pass", "Receive", "Drop", "Boards", "Glass", "Post", "Crossbar", "Hit", "Bump")


def prompt(name, a):
    lead = ATTACK.get(name, .004 if name in KNOCKS else None)
    if lead is None:
        return a
    loud = np.abs(a)
    start = max(0, int(np.argmax(loud > loud.max() * (.6 if name in KNOCKS else .75))) - int(lead * RATE))
    return faded(a[start:], min(.0015, lead), .05)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    source, out = args[0], args[1]
    os.makedirs(out, exist_ok=True)
    rng = np.random.default_rng(3)
    tapes = {}
    for k in CREDITS:
        file = glob.glob(os.path.join(source, f"{k}_*.mp3"))[0]
        tapes[k] = aud.Sound.file(file).resample(RATE, aud.RESAMPLE_QUALITY_HIGH if hasattr(aud, "RESAMPLE_QUALITY_HIGH") else 3).data().mean(1).astype(np.float64)

    def cut(k, a, b, low, high, first=.0015, last=None):
        piece = band(tapes[k][int(a * RATE):int(b * RATE)], low, high)
        return faded(piece / (np.abs(piece).max() + 1e-9), first, last if last is not None else min(.45 * (b - a), 1.6))

    def laid(parts, **how):
        pieces = [(cut(k, a, b, low, high, **how), share) for k, a, b, share, low, high in parts]
        mix = np.zeros(max(len(p) for p, _ in pieces))
        for p, share in pieces:
            mix[:len(p)] += p * share
        return mix

    def save(name, a, loud):
        # A few stray peaks are rounded off, so that the rest can be as loud as it should.
        top = np.percentile(np.abs(a), 99.93)
        a = np.tanh(a / max(top, 1e-9) * .9) / np.tanh(.9 * np.abs(a).max() / max(top, 1e-9)) * loud
        aud.Sound.buffer(a.astype(np.float32)[:, None], RATE).write(os.path.join(out, name + ".ogg"), RATE, 1, aud.FORMAT_FLOAT32, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 128000)
        print("CUT", name, round(len(a) / RATE, 2), "s, rms", round(float(np.sqrt((a ** 2).mean())), 3))

    for name, (loud, ring, takes) in CUTS.items():
        crowd = name in ("Roar", "Ooh", "Groan", "Boo")
        for i, parts in enumerate(takes):
            save(f"{name} {i + 1}", prompt(name, ringing(laid(parts, first=.12 if crowd else .0015), ring, rng)), loud)
    for name, (loud, parts) in LOOPS.items():
        n = int((parts[0][2] - parts[0][1]) * RATE)
        a = np.zeros(n)
        for k, start, end, share, low, high in parts:
            p = band(tapes[k][int(start * RATE):int(end * RATE)], low, high)
            # even: a crowd that swells on every round gives the loop away
            size = int(.8 * RATE)
            env = np.sqrt(np.convolve(p ** 2, np.ones(size) / size, "same")) + 1e-6
            p = p / env
            p = np.resize(np.concatenate([p, p[::-1]]), n) if len(p) < n else p
            a += p * share
        # its end runs into its beginning
        x = int(1.5 * RATE)
        t = np.linspace(0, 1, x)
        a[:x] = a[:x] * np.sqrt(t) + a[-x:] * np.sqrt(1 - t)
        save(name + " 1", a[:-x], loud)
    with open(os.path.join(out, "Credits.txt"), "w", encoding="utf8", newline="\n") as f:
        f.write("The recordings these were cut from, all given to the public domain (Creative Commons 0 1.0) on freesound.org:\n\n")
        for k, (title, who) in CREDITS.items():
            f.write(f"{title}, by {who}: https://freesound.org/s/{k}/\n")


main()

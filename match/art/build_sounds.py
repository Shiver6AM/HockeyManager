"""Cuts the game's recorded sounds out of recordings that are free for any use (Creative Commons 0), or free if who made them is named (Creative
Commons Attribution 4.0: NAMED). Either way each is in Credits.txt with who made it.

    blender -b --factory-startup -P match/art/build_sounds.py -- <folder with the recordings> match/unity/Assets/Match/Resources/Sounds

The recordings aren't in the repository, only what's cut from them. Each is on https://freesound.org/s/<number>/ (its preview file, <number>_*.mp3).
A take whose recording isn't in the folder is left as it is. Two of the crowd recordings (268932, 268938) have music in places: nothing is cut there.

A second step needs no recordings, only those cuts, and makes the rest: the crowd (long beds in which nobody can be made out), and pads, gloves,
blocks, the net, sticks, the buzzer and more takes of the others:

    blender -b --factory-startup -P match/art/build_sounds.py -- made match/art/sounds match/unity/Assets/Match/Resources/Sounds [only these...]

(match/art/sounds is the crowd as it was cut; the first step puts its Murmur, Cheer, Ooh, Groan, Boo and Roar there.) The tunes are made by match/core/Sound.
A take named "Pad Soft 1" is for light contact and "Pad Hard 1" for heavy (match/core/Sound/Takes.cs).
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
    416980: ("Ice hockey game", "simonlabelle"), 842815: ("Hockey players at Pakuashipi arena", "Clément_Baudet"),
    268932: ("Crowd reaction at ice hockey match", "icmusic"), 268938: ("Ice hockey match announcement and crowd sounds", "icmusic"),
}
NAMED = {
    826195: ("Ice Hockey Sound Library_Chip off Glass", "AudioAlchemyDesigns"), 826196: ("Ice Hockey Sound Library_LR Strides with stop", "AudioAlchemyDesigns"),
    826197: ("Ice Hockey Sound Library_Post2", "AudioAlchemyDesigns"), 826198: ("Ice Hockey Sound Library_Slapshot2", "AudioAlchemyDesigns"),
    826199: ("Ice Hockey Sound Library_Stick Handles", "AudioAlchemyDesigns"), 826200: ("Ice Hockey Sound Library_Wrist Shot", "AudioAlchemyDesigns"),
    826202: ("ce Hockey Sound Library_Sharp Turn", "AudioAlchemyDesigns"), 172616: ("06-IceHockey-effects.mp3", "Eelke"),
}
# sound: how loud its loudest moment is, how much of the building rings after it, and its takes: each a list of
# (recording, from, to, share, Hz below which it's cut, Hz above which it's cut) laid over one another.
CUTS = {
    "SlapShot": (.90, .16, [[(416981, 129.283, 129.74, 1, 90, 0), (450719, 3.915, 4.05, .35, 0, 1500)], [(416981, 209.0, 209.75, 1, 80, 0), (450719, 7.995, 8.12, .35, 0, 1500)], [(542620, 173.535, 174.25, 1, 80, 0), (450719, .335, .47, .4, 0, 1500)],
        [(826198, 1.045, 1.75, 1, 80, 0)], [(416981, 87.075, 87.60, 1, 100, 0)]]),
    "WristShot": (.55, .12, [[(542620, 75.93, 76.30, 1, 120, 0)], [(542620, 166.63, 167.10, 1, 90, 0)], [(416981, 113.375, 113.60, 1, 150, 0)],
        [(826200, .42, .95, 1, 150, 0)], [(416980, 278.265, 278.70, 1, 150, 0)], [(416981, 84.26, 84.53, 1, 150, 0)]]),
    "Pass": (.38, .10, [[(154778, 12.87, 13.05, 1, 150, 0)], [(154778, 7.21, 7.40, 1, 150, 0)], [(154778, 15.60, 15.78, 1, 150, 0)], [(154778, 5.66, 5.84, 1, 150, 0)],
        [(826199, .405, .60, 1, 120, 0)], [(826199, .975, 1.17, 1, 120, 0)], [(826199, 1.535, 1.73, 1, 120, 0)], [(826199, 2.165, 2.26, 1, 120, 0)]]),
    "Receive": (.34, .10, [[(154778, 1.975, 2.12, 1, 150, 4500)], [(154778, 2.14, 2.30, 1, 150, 4500)], [(154778, 14.95, 15.10, 1, 150, 4500)],
        [(826199, .055, .25, 1, 120, 5000)], [(826199, .645, .85, 1, 120, 5000)], [(826199, 1.265, 1.46, 1, 120, 5000)]]),
    "Drop": (.45, .16, [[(154778, 15.60, 15.80, 1, 100, 3500), (450719, 12.775, 12.95, .3, 0, 0)]]),
    "Boards": (.80, .20, [[(450719, .33, .90, 1, 0, 0)], [(450719, 3.905, 4.45, 1, 0, 0)], [(450719, 7.985, 8.50, 1, 0, 0)], [(450719, 12.77, 13.30, 1, 0, 0)],
        [(416980, 278.74, 279.40, 1, 60, 0)], [(416981, 87.68, 88.40, 1, 60, 0)], [(842815, 73.60, 74.05, 1, 60, 0)]]),
    "Glass": (.75, .10, [[(416981, 214.665, 215.60, 1, 60, 0)], [(416981, 117.33, 118.30, 1, 60, 0)],
        [(826195, .555, 1.55, 1, 60, 0)]]),
    "Post": (.85, .18, [[(435223, 0, 1.9, 1, 250, 0), (617148, 0, .12, .7, 100, 0)],
        [(826197, .195, .93, 1, 200, 0)]]),
    "Crossbar": (.85, .18, [[(406490, 0, 1.8, 1, 150, 0), (617148, 0, .12, .5, 100, 0)]]),
    "Hit": (.80, .20, [[(504626, .395, 1.0, 1, 0, 0), (450719, 3.915, 4.10, .22, 0, 900)], [(504626, .50, 1.1, 1, 0, 0), (450719, .335, .50, .30, 0, 900)]]),
    "Bump": (.45, 0, [[(504626, .395, .80, 1, 0, 1400)], [(504626, .50, .90, 1, 0, 1100)], [(504626, .395, .75, 1, 60, 800), (161996, 4.90, 5.2, .10, 0, 1200)]]),
    "Crash": (.95, .06, [[(161996, 4.66, 6.30, 1, 0, 0)], [(161996, 4.90, 6.40, 1, 0, 0), (450719, 7.99, 8.4, .6, 0, 2500)],
        [(172616, 7.95, 9.0, 1, 40, 0)], [(416980, 186.44, 186.85, 1, 50, 0)]]),
    "Stop": (.55, .08, [[(593623, 2.06, 2.62, 1, 200, 0)], [(593623, 4.72, 5.40, 1, 200, 0)], [(593623, 5.96, 6.50, 1, 200, 0)],
        [(826196, 4.15, 4.95, 1, 200, 0)], [(826202, .50, 1.35, 1, 200, 0)]]),
    "Stride": (.28, 0, [[(593623, .40, .78, 1, 300, 0)], [(593623, 1.62, 1.95, 1, 300, 0)], [(593623, 3.45, 3.86, 1, 300, 0)], [(379329, 1.88, 2.20, 1, 300, 0)], [(379329, 2.42, 2.72, 1, 300, 0)],
        [(826196, .42, .74, 1, 300, 0)], [(826196, 2.26, 2.5, 1, 300, 0)], [(826196, 1.80, 2.16, 1, 300, 0)]]),
    "Whistle": (.55, .12, [[(218318, .055, 1.6, 1, 400, 0)],
        [(416980, 144.50, 145.6, 1, 1500, 0)], [(416980, 157.78, 158.7, 1, 1500, 0)]]),
    "Horn": (.92, 0, [[(702099, 3.55, 9.4, 1, 0, 0)]]),
    "Roar": (.90, 0, [[(829453, 33.2, 43.5, 1, 60, 0)], [(829453, 21.8, 28.0, 1, 60, 0)],
        [(268932, 176.2, 179.4, 1, 60, 0)], [(268932, 125.9, 128.8, 1, 60, 0)], [(268938, 270.2, 273.7, 1, 60, 0)]]),
    "Ooh": (.70, .05, [[(577098, 1.72, 4.4, 1, 80, 0), (264499, 6.02, 7.5, .35, 150, 0)], [(577098, 11.0, 13.2, 1, 80, 0), (264499, 11.2, 12.9, .5, 150, 0)],
        [(268932, .12, 2.7, 1, 80, 0)], [(268932, 66.1, 69.0, 1, 80, 0)], [(268938, 69.7, 72.4, 1, 80, 0)], [(268938, 220.9, 223.6, 1, 80, 0)]]),
    "Groan": (.65, .10, [[(619007, .33, 2.2, 1, 80, 0), (706497, 10.0, 11.9, .3, 60, 0)]]),
    "Boo": (.60, 0, [[(577098, 16.9, 21.0, 1, 80, 0)]]),
}
# Sticks at one another in real games: these go on from the takes that are made (STRUCK).
CUTS["Clash Hard"] = (.5, 0, [[(842815, 55.70, 56.0, 1, 200, 0)], [(416980, 132.05, 132.4, 1, 200, 0)], [(842815, 81.64, 81.95, 1, 200, 0)]])
# Quiet stretches of real games, for the crowd's beds to be made from: no music, and hardly an announcement.
TALK = [(268932, 78.0, 98.0), (268938, 201.5, 219.5)]
CROWD = ("Murmur", "Cheer", "Ooh", "Groan", "Boo", "Roar")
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
KNOCKS = ("SlapShot", "WristShot", "Pass", "Receive", "Drop", "Boards", "Glass", "Post", "Crossbar", "Hit", "Bump", "Clash Hard")


def prompt(name, a):
    lead = ATTACK.get(name, .004 if name in KNOCKS else None)
    if lead is None:
        return a
    loud = np.abs(a)
    start = max(0, int(np.argmax(loud > loud.max() * (.6 if name in KNOCKS else .75))) - int(lead * RATE))
    return faded(a[start:], min(.0015, lead), .05)


# ---------------------------------------------------------------- the second step: made from the cuts

def smooth(a, n):
    total = np.cumsum(np.concatenate([np.zeros(n - n // 2), a, np.zeros(n // 2)]))
    return (total[n:] - total[:-n]) / n


def moved(a, rate):
    """Played faster (and so higher) or slower."""
    return np.interp(np.arange(0, len(a) - 1, rate), np.arange(len(a)), a)


def nobody(a, over=1.6):
    """A crowd with nobody standing out: wherever a voice rises above what the whole crowd has at that pitch, it's held down to it."""
    size, hop = 2048, 512
    window = np.hanning(size + 1)[:-1]
    padded = np.concatenate([np.zeros(size), a, np.zeros(size)])
    out, weight = np.zeros(len(padded)), np.zeros(len(padded)) + 1e-9
    starts = range(0, len(padded) - size, hop)
    X = np.array([np.fft.rfft(padded[i:i + size] * window) for i in starts])
    usual = smooth(np.sqrt((np.abs(X) ** 2).mean(0)), 9) + 1e-9
    loud = np.sqrt((np.abs(X) ** 2 / usual ** 2).mean(1, keepdims=True)) + .2
    X *= np.minimum(1, over * usual * np.minimum(loud, 1.3) / (np.abs(X) + 1e-9))
    for i, x in zip(starts, X):
        out[i:i + size] += np.fft.irfft(x, size) * window
        weight[i:i + size] += window ** 2
    return (out / weight)[size:-size]


def level(a, seconds=.8):
    return a / (np.sqrt(np.maximum(0, smooth(a ** 2, int(seconds * RATE)))) + 1e-6)


def bed(sources, seconds, deep, rng):
    """A crowd as long as you like out of a short recording of one: overlapping scraps of it, half of them backwards, each a little higher or lower,
    `deep` at a time. Scraps are too short, and too many at once, for a word of it to be made out. It goes round on itself without a seam."""
    n = int(seconds * RATE)
    out = np.zeros(n)
    for a, share in sources:
        many = int(deep * share * seconds / .55)
        for k in range(many):
            rate = 2 ** (rng.uniform(-2.6, 2.6) / 12)
            size = int(rng.uniform(.3, .8) * RATE)
            at = rng.integers(0, len(a) - int(size * rate) - 2)
            scrap = moved(a[at:at + int(size * rate) + 2], rate)[:size]
            if rng.random() < .5:
                scrap = scrap[::-1]
            scrap = scrap * np.hanning(len(scrap)) * rng.uniform(.5, 1.2) * rng.choice([-1, 1])
            out[(int((k + rng.random()) * n / many) + np.arange(len(scrap))) % n] += scrap  # evenly spread: no gusts, no holes
    round_it = np.concatenate([out[-RATE:], out, out[:RATE]])
    out = out / np.sqrt(smooth(round_it ** 2, int(.7 * RATE)))[RATE:-RATE] ** .7
    # it swells and settles, slowly
    t = np.arange(n) / n * 2 * np.pi
    swell = sum(rng.uniform(.3, 1) * np.sin(k * t + rng.uniform(0, 7)) / k ** .5 for k in range(2, int(seconds / 4)))
    return out * 10 ** (swell / swell.std() * 1.1 / 20)


def throng(sources, seconds, many, rng, late=.11):
    """More people in the same reaction: takes of it laid over one another, each starting a little later and pitched a little differently."""
    out = np.zeros(int(seconds * RATE))
    for k in range(many):
        a = moved(sources[k % len(sources)], 2 ** (rng.uniform(-2, 2) / 12))
        at = int(rng.uniform(0, late) * RATE)
        a = a[:len(out) - at]
        out[at:at + len(a)] += a * rng.uniform(.6, 1)
    return faded(out, .06, min(1.4, seconds * .35))


def strip(seconds):
    return np.zeros(int(seconds * RATE))


def lay(into, a, at=0, share=1):
    i = int(at * RATE)
    a = a[:len(into) - i]
    into[i:i + len(a)] += a * share


def knock(a, seconds, rate=1, low=0, high=0):
    """The first moment of a cut, without the building ringing after it, at full level."""
    p = moved(a, rate)[:int(seconds * RATE)]
    p = band(np.concatenate([p * np.exp(-np.arange(len(p)) / RATE * 3.2 / seconds), np.zeros(2000)]), low, high)
    return faded(p / np.abs(p).max(), .0005, .01)


def rings(modes, rng, loose=.04):
    """What something solid does when it's struck: (Hz, how loud, seconds to die away), never quite the same twice."""
    n = int(max(d for _, _, d in modes) * 1.4 * RATE)
    t = np.arange(n) / RATE
    out = sum(a * rng.uniform(.6, 1.3) * np.sin(2 * np.pi * f * rng.uniform(1 - loose, 1 + loose) * t + rng.uniform(0, 1)) * np.exp(-6.9 * t / d) for f, a, d in modes)
    return faded(out * np.minimum(1, t / .0008), .0003, .01)


def slap(seconds, low, high, rng):
    """Two surfaces meeting: a burst of noise."""
    n = int(seconds * 1.5 * RATE)
    p = band(rng.normal(size=n + 2000) * np.append(np.exp(-6.9 * np.arange(n) / RATE / seconds), np.zeros(2000)), low, high)
    return p / np.abs(p).max()


def rink(a, share, rng):
    """Off the ice, the boards and the glass first, then the whole building."""
    out = np.concatenate([a, np.zeros(int(.06 * RATE))])
    dull = band(np.concatenate([a, np.zeros(2000)]), 150, 2600)
    for gap in (.011, .019, .031, .046):
        lay(out, dull, gap * rng.uniform(.85, 1.15), share * rng.uniform(.25, .6))
    return ringing(out, share, rng)


def again(a, rng, tilt=4, rate=.03):
    """The same thing struck somewhere else: the balance of what rings in it, and its pitch, a little different."""
    a = moved(a, 1 + rng.uniform(-rate, rate))
    s, f = np.fft.rfft(a), np.fft.rfftfreq(len(a), 1 / RATE)
    marks = np.array([60, 200, 450, 900, 1600, 2600, 4200, 7000, 14000])
    return np.fft.irfft(s * 10 ** (np.interp(np.log(np.maximum(f, 20)), np.log(marks), rng.normal(size=len(marks)) * tilt) / 20), len(a))


def pad(c, hard, rng):
    """Rubber into thick foam in a stiff cover: a dull whump with a slap on top of it."""
    s = strip(.32)
    lay(s, knock(c["Hit"][rng.integers(2)][int(.02 * RATE):], .13, rng.uniform(1.15, 1.45), 60, 1900 if hard else 950), 0, .9)
    lay(s, rings([(118, .8, .11), (205, .5, .08), (390, .3, .05)], rng, .1), 0, .8)
    lay(s, slap(.035, 500, 2600 if hard else 1300, rng), 0, .55 if hard else .25)
    lay(s, knock(c["Boards"][rng.integers(4)], .03, 1.1, 200, 2600), 0, .35 if hard else .12)
    return s


def glove(c, hard, rng):
    """The pocket: a sharp smack of leather, hollow just under it."""
    s = strip(.28)
    lay(s, slap(.022, 900, 5200 if hard else 2800, rng), 0, .9 if hard else .6)
    lay(s, slap(.055, 350, 1500, rng), .002, .5)
    lay(s, rings([(190, .5, .06), (430, .55, .05), (760, .35, .035)], rng, .1), 0, .8)
    lay(s, knock(c["SlapShot"][rng.integers(3)], .03, 1.25, 300, 4200), 0, .4 if hard else .15)
    for _ in range(9):  # the leather gives
        lay(s, slap(.006, 700, 2600, rng), rng.uniform(.03, .14), rng.uniform(.01, .05))
    return s


def block(c, hard, rng):
    """A shin pad: a plastic shell over padding, with a leg in it."""
    s = strip(.3)
    lay(s, knock(c["Boards"][rng.integers(4)], .055, rng.uniform(1.25, 1.6), 150, 3400 if hard else 1800), 0, .8)
    lay(s, rings([(340, .5, .05), (610, .45, .04), (1150, .3, .025), (1900, .15, .015)], rng, .12), 0, .7 if hard else .4)
    lay(s, knock(c["Bump"][rng.integers(3)], .09, rng.uniform(1.1, 1.4), 50, 900), 0, .7)
    return s


def net(c, hard, rng):
    """The mesh takes it: a soft thump, a rush of cord against cord, the frame shivering, and the puck dropping to the ice."""
    s = strip(.95)
    lay(s, slap(.09, 140, 750, rng), 0, .55)
    lay(s, rings([(96, .5, .12), (170, .4, .1)], rng, .1), 0, .6)
    for _ in range(420 if hard else 170):
        t = rng.gamma(2, .045 if hard else .03)
        lay(s, slap(rng.uniform(.002, .007), rng.uniform(900, 2200), rng.uniform(3000, 7500), rng), t, rng.uniform(.03, .16) * np.exp(-t * 5))
    lay(s, rings([(286, .3, .3), (523, .25, .25), (871, .2, .2), (1630, .1, .12)], rng), .008, .22 if hard else .1)
    if hard:
        t = rng.uniform(.34, .5)
        for k, share in enumerate((.22, .12, .06)):
            lay(s, knock(c["Receive"][rng.integers(6)], .04, rng.uniform(.8, .95), 150, 3000), t, share)
            t += .09 * .7 ** k
    return s


def clash(c, hard, rng):
    """Two hollow shafts of carbon: a knock, and mostly another straight after it."""
    s = strip(.3)
    t = 0
    for share in (1, .55, .3)[:rng.integers(2, 4) if hard else rng.integers(1, 3)]:
        lay(s, knock(c["Pass"][rng.integers(8)], .05, rng.uniform(1.1, 1.5), 250, 6500 if hard else 3200), t, share)
        lay(s, rings([(690, .5, .035), (1480, .4, .03), (2650, .3, .02), (4100, .15, .012)], rng, .1), t, share * (.55 if hard else .35))
        lay(s, rings([(240, .5, .03)], rng, .1), t, share * .4)
        t += rng.uniform(.012, .045)
    return s


def lift(c, hard, rng):
    """A shaft up under a shaft, then the blade that was on the ice clacking against it."""
    s = strip(.36)
    lay(s, knock(c["Pass"][rng.integers(8)], .05, rng.uniform(.95, 1.1), 200, 4500), 0, .75)
    lay(s, rings([(310, .5, .04), (760, .5, .035), (1550, .3, .025)], rng, .08), 0, .5)
    lay(s, knock(c["Stop"][rng.integers(3)][int(.05 * RATE):], .09, 1.3, 1500, 7000), .012, .16)
    t = rng.uniform(.05, .075)
    lay(s, knock(c["Pass"][rng.integers(8)], .045, rng.uniform(1.35, 1.6), 350, 7000), t, 1)
    lay(s, rings([(940, .5, .035), (2050, .4, .025), (3500, .2, .015)], rng, .08), t, .5)
    return s


def buzzer(rng):
    """The scoreboard's own horn: a steel plate shaken by the mains, too loud for its housing."""
    dur, t = 1.75, np.arange(int(1.95 * RATE)) / RATE
    a = np.zeros(len(t))
    for f, share in ((120, 1), (240.7, .8), (301.5, .55)):
        phase = 2 * np.pi * np.cumsum(f * (1 - .03 * np.exp(-t * 28)) * (1 + .0012 * np.sin(2 * np.pi * 5.1 * t))) / RATE
        a += share * np.tanh(3.5 * np.sin(phase) + 1.1 * np.sin(phase * 2 + .7))
    a *= 1 + .18 * np.sin(2 * np.pi * 60 * t)
    body = band(a, 320, 5200)
    out = body * .12
    for f, w, share in ((520, 160, .8), (1180, 260, 1), (2050, 380, .75), (3100, 500, .4)):  # the housing
        s, q = np.fft.rfft(body), np.fft.rfftfreq(len(a), 1 / RATE)
        out += np.fft.irfft(s * share / np.sqrt(1 + ((q - f) / w) ** 2), len(a))
    out = np.tanh(1.8 * out / np.abs(out).max())
    return out * np.minimum(1, t / .012) * np.where(t < dur, 1, np.exp(-(t - dur) * 45))


STRUCK = {"Pad": (pad, .75, .16, 4), "Glove": (glove, .68, .15, 4), "Block": (block, .68, .13, 3), "Net": (net, .5, .08, 3), "Clash": (clash, .5, .10, 4)}
MURMURS, CHEERS = (41.3, 47.9, 53.7, 59.1), (29.3, 34.7, 39.1)


def made(crowd, out, only):
    """Everything that's made from the cuts. Each sound has its own dice, so one can be made again without changing the others."""
    def read(folder):
        cuts = {}
        for f in sorted(glob.glob(os.path.join(folder, "*.ogg"))):
            parts = os.path.basename(f)[:-4].split(" ")
            if len(parts) == 2:
                cuts[tuple(parts)] = aud.Sound.file(f).resample(RATE, 3).data().mean(1).astype(np.float64)
        return lambda name, most: [cuts[name, str(k + 1)] for k in range(most)]
    said, c = read(crowd), read(out)
    dice = lambda name: np.random.default_rng([ord(x) for x in name])
    want = lambda name: not only or name in only

    def loud(a, rms, top):
        """At this loudness on the whole, its few highest peaks rounded off."""
        a = a / np.sqrt((a ** 2).mean()) * rms
        return np.where(np.abs(a) < top * .7, a, np.sign(a) * top * (.7 + .3 * np.tanh((np.abs(a) / top - .7) / .3)))

    def save(name, a, rate=96000):
        a = a - a.mean()
        aud.Sound.buffer(a.astype(np.float32)[:, None], RATE).write(os.path.join(out, name + ".ogg"), RATE, 1, aud.FORMAT_FLOAT32, aud.CONTAINER_OGG, aud.CODEC_VORBIS, rate)
        print("MADE", name, round(len(a) / RATE, 2), "s, rms", round(float(np.sqrt((a ** 2).mean())), 3), "peak", round(float(np.abs(a).max()), 2))

    def peak(a, top):
        return faded(a / np.abs(a).max() * top, .0004, .06)

    roars = [nobody(a) for a in said("Roar", 5)]
    murmur, cheer = said("Murmur", 1)[0], said("Cheer", 1)[0]
    games = said("Murmur", 3)[1:]
    if want("Murmur"):
        rng = dice("Murmur")
        talk, up = [(level(nobody(murmur)), .24)] + [(level(nobody(a)), .34) for a in games], level(nobody(cheer))
        for i, seconds in enumerate(MURMURS):
            save(f"Murmur {i + 1}", loud(bed(talk + [(band(up, 0, 1500), .08)], seconds, 12, rng), np.sqrt((murmur ** 2).mean()), .47), 64000)
    if want("Cheer"):
        rng = dice("Cheer")
        up = [(level(nobody(cheer)), .4), (level(roars[0][RATE:8 * RATE]), .15), (level(roars[1][RATE:4 * RATE]), .1)]
        up += [(level(a[int(.3 * RATE):int(2.4 * RATE)]), share) for a, share in zip(roars[2:], (.13, .09, .13))]  # from hockey games
        for i, seconds in enumerate(CHEERS):
            save(f"Cheer {i + 1}", loud(bed(up, seconds, 16, rng), np.sqrt((cheer ** 2).mean()), .74), 64000)
    for name, cuts, takes, many, top, seconds in (("Ooh", 6, 6, 4, .7, 3.0), ("Groan", 1, 3, 6, .65, 2.9), ("Boo", 1, 3, 7, .6, 4.1), ("Roar", 5, 4, 7, .9, 9.0)):
        if want(name):
            rng, heard = dice(name), [nobody(a, 2) for a in said(name, cuts)]
            rms = np.mean([np.sqrt((a ** 2).mean()) for a in said(name, cuts)])
            for i in range(takes):
                order = [heard[(i + k) % cuts] for k in range(cuts)]
                save(f"{name} {i + 1}", loud(throng(order, seconds + rng.uniform(-.2, .2), many, rng), rms, top))

    cuts = {"Hit": c("Hit", 2), "Boards": c("Boards", 4), "Bump": c("Bump", 3), "Pass": c("Pass", 8), "Receive": c("Receive", 6), "SlapShot": c("SlapShot", 4),
            "Stop": c("Stop", 3), "Glass": c("Glass", 3), "Crash": c("Crash", 4), "Post": c("Post", 2), "Crossbar": c("Crossbar", 1), "Drop": c("Drop", 1)}
    for name, (how, top, ring, takes) in STRUCK.items():
        if want(name):
            rng = dice(name)
            for hard in (False, True):
                for i in range(takes):
                    save(f"{name} {'Hard' if hard else 'Soft'} {i + 1}", peak(rink(how(cuts, hard, rng), ring * (1.2 if hard else .8), rng), top))
    if want("Lift"):
        rng = dice("Lift")
        for i in range(4):
            save(f"Lift {i + 1}", peak(rink(lift(cuts, True, rng), .10, rng), .6))
    if want("Buzzer"):
        rng = dice("Buzzer")
        save("Buzzer 1", peak(ringing(ringing(buzzer(rng), .22, rng), .12, rng), .7))
    # More takes of what there was one or two of, and duller ones for a light touch.
    for name, first, more in (("Post", 3, 1), ("Glass", 4, 1), ("Crossbar", 2, 1), ("Drop", 2, 2), ("Hit", 3, 2)):
        if want(name):
            rng = dice(name)
            for i in range(more):
                a = cuts[name][-1 if name in ("Post", "Glass") else i % len(cuts[name])]
                save(f"{name} {first + i}", peak(again(a, rng, *((2, .03) if name in ("Post", "Glass") else (4, .03))), np.abs(a).max()))
    if want("Crossbar"):  # the same pipe as the post, but longer
        save("Crossbar 3", peak(again(moved(cuts["Post"][1], .86), dice("Crossbar 3"), 2, .01), .85))
    for name, takes, high in (("Boards", 3, 900), ("Glass", 2, 900), ("Hit", 2, 500), ("Crash", 2, 700)):
        if want(name):
            rng = dice(name + " Soft")
            for i in range(takes):
                a = cuts[name][i % len(cuts[name])]
                a = again(a, rng, 3)
                a *= np.exp(-np.arange(len(a)) / RATE * 3)  # and it rings for less long
                save(f"{name} Soft {i + 1}", peak(band(a, 0, high), np.abs(cuts[name][0]).max() * .85))


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    if args[0] == "made":
        return made(args[1], args[2], args[3:])
    source, out = args[0], args[1]
    crowds = os.path.join(os.path.dirname(os.path.abspath(__file__)), "sounds")
    os.makedirs(out, exist_ok=True)
    tapes = {}
    for k in {**CREDITS, **NAMED}:
        for file in glob.glob(os.path.join(source, f"{k}_*.mp3"))[:1]:
            tapes[k] = aud.Sound.file(file).resample(RATE, 3).data().mean(1).astype(np.float64)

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
        aud.Sound.buffer(a.astype(np.float32)[:, None], RATE).write(os.path.join(crowds if name.split(" ")[0] in CROWD else out, name + ".ogg"), RATE, 1, aud.FORMAT_FLOAT32, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 128000)
        print("CUT", name, round(len(a) / RATE, 2), "s, rms", round(float(np.sqrt((a ** 2).mean())), 3))

    for name, (loud, ring, takes) in CUTS.items():
        crowd, made_too = name in CROWD, STRUCK[name.split(" ")[0]][3] if " " in name else 0
        for i, parts in enumerate(takes):
            if any(k not in tapes for k, *_ in parts):
                continue
            rng = np.random.default_rng([ord(x) for x in name] + [i])
            save(f"{name} {made_too + i + 1}", prompt(name, ringing(laid(parts, first=.12 if crowd else .0015), ring, rng)), loud)
    for i, (k, a, b) in enumerate(TALK):
        if k in tapes:
            save(f"Murmur {i + 2}", cut(k, a, b, 50, 0, first=.3, last=.3), .5)
    for name, (loud, parts) in LOOPS.items():
        if any(k not in tapes for k, *_ in parts):
            continue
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
        for terms, those in (("given to the public domain (Creative Commons 0 1.0, https://creativecommons.org/publicdomain/zero/1.0/)", CREDITS),
                             ("used under Creative Commons Attribution 4.0 (https://creativecommons.org/licenses/by/4.0/), cut short, filtered and mixed with others", NAMED)):
            f.write(f"Recordings from freesound.org, {terms}:\n\n")
            f.writelines(f"{title}, by {who}: https://freesound.org/s/{k}/\n" for k, (title, who) in those.items())
            f.write("\n" if those is CREDITS else "")


main()

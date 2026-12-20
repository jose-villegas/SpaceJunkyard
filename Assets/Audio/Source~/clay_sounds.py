"""Makes every sound of the game from scratch. Needs numpy and scipy.

    python clay_sounds.py <folder>

The same script always writes the same files. Loops are periodic by construction: noise is filtered around the
circle and every oscillator turns a whole number of times, so the last sample leads into the first.
"""
import pathlib
import sys
import wave

import numpy as np
from scipy import signal

SHOT = 32000
LOOP = 24000
C3, G3, C4, E4, G4, A4, C5, E5 = 130.81, 196.0, 261.63, 329.63, 392.0, 440.0, 523.25, 659.26


def clock(seconds, rate=SHOT):
    return np.arange(int(round(seconds * rate))) / rate


def fall(t, seconds, attack=0.003):
    """A rounded start, then an even decay. `seconds` is the time to drop by 60 dB."""
    rise = np.sin(np.clip(t / attack, 0, 1) * np.pi / 2) ** 2
    return rise * 10 ** (-3 * np.maximum(t, 0) / seconds) * (t >= 0)


def glide(t, start, end, seconds):
    """A sine that slides from one pitch to another and stays there."""
    pitch = end + (start - end) * np.exp(-4 * np.maximum(t, 0) / seconds)
    return np.sin(2 * np.pi * np.cumsum(pitch) / SHOT)


def band(noise, low, high, rate=SHOT):
    """Keeps a band with soft shoulders. It wraps around, which is what a loop needs."""
    pitch = np.fft.rfftfreq(len(noise), 1 / rate)
    safe = np.maximum(pitch, 1e-3)
    shape = 1 / np.sqrt(1 + (low / safe) ** 4) / np.sqrt(1 + (safe / high) ** 6)
    result = np.fft.irfft(np.fft.rfft(noise) * shape, len(noise))
    return result / np.sqrt(np.mean(result ** 2))


def hiss(t, seed, low, high):
    return band(np.random.default_rng(seed).standard_normal(len(t)), low, high) * 0.3


def pat(t, high, low, seconds, seed, touch=0.35):
    """A fingertip on clay: a dull thump that sinks, and a little skin."""
    return (glide(t, high, low, 0.05) * fall(t, seconds)
            + touch * hiss(t, seed, 350, 1500) * fall(t, seconds * 0.35, 0.002))


def bead(t, pitch, seconds):
    """A fired clay bead struck with a soft mallet. The upper tones die first."""
    return sum(level * np.sin(2 * np.pi * pitch * ratio * t) * fall(t, seconds * length, 0.004)
               for ratio, level, length in ((1, 1, 1), (2.0, 0.22, 0.5), (3.93, 0.08, 0.2)))


def bubble(t, low, high, seconds):
    return glide(t, low, high, seconds * 0.6) * fall(t, seconds, 0.008)


def after(t, delay, sound, *args):
    """The sound again, later."""
    count = int(round(delay * SHOT))
    late = np.zeros(len(t))
    late[count:] = sound(t[:len(t) - count], *args)
    return late


def room(dry, amount=0.12, seconds=0.25):
    """A small, dark room, the same for every sound so that they belong together."""
    t = clock(seconds)
    walls = hiss(t, 77, 250, 1800) * fall(t, seconds * 0.9, 0.004)
    walls /= np.sqrt(np.sum(walls ** 2))
    return dry + amount * signal.fftconvolve(dry, walls)[:len(dry)]


def finish(sound, peak=0.5, soft=5000):
    """Takes off the highs, rounds the loudest parts and ends in silence."""
    sound = signal.sosfilt(signal.butter(2, soft, fs=SHOT, output="sos"), sound)
    sound = signal.sosfilt(signal.butter(2, 70, "highpass", fs=SHOT, output="sos"), sound)
    sound = np.tanh(1.2 * sound / np.max(np.abs(sound)))
    end = int(0.03 * SHOT)
    sound[-end:] *= np.cos(np.linspace(0, np.pi / 2, end)) ** 2
    return sound * peak / np.max(np.abs(sound))


# Buttons -----------------------------------------------------------------------------------------------------------

def tap():
    t = clock(0.16)
    return finish(room(pat(t, 520, 300, 0.11, 1)), 0.45)


# Yard -----------------------------------------------------------------------------------------------------------

def pick():
    """Pulled off the bench: a short stretch upwards."""
    t = clock(0.24)
    stretch = hiss(t, 3, 300, 1100) * fall(t, 0.14, 0.03)
    return finish(room(0.8 * bubble(t, 230, 420, 0.2) + 0.6 * stretch), 0.45)


def place():
    """Pressed into the hull: a firm thump with a squeeze under it."""
    t = clock(0.34)
    squeeze = hiss(t, 4, 250, 800) * fall(t - 0.015, 0.2, 0.04)
    return finish(room(pat(t, 360, 175, 0.26, 5, 0.5) + 0.35 * np.sin(2 * np.pi * 350 * t) * fall(t, 0.12)
                       + 0.6 * squeeze), 0.55)


def remove():
    """Let go: a plop that falls."""
    t = clock(0.3)
    return finish(room(glide(t, 560, 215, 0.14) * fall(t, 0.24, 0.006) + 0.3 * hiss(t, 6, 300, 1000) * fall(t, 0.1)),
                  0.45)


def refuse():
    """Two dull knocks on a lump that will not give."""
    t = clock(0.42)

    def knock(t, pitch):
        return pat(t, pitch * 1.15, pitch, 0.16, 7, 0.4) + 0.45 * np.sin(2 * np.pi * pitch * 2 * t) * fall(t, 0.09)

    return finish(room(knock(t, 233) + after(t, 0.13, knock, 196)), 0.45)


# Flight ---------------------------------------------------------------------------------------------------------

def cell():
    """One spent cell into the hold. The game raises its pitch as the hold fills."""
    t = clock(0.24)
    return finish(room(bubble(t, 380, 600, 0.13) + after(t, 0.045, pat, 420, 270, 0.12, 8)), 0.42)


def sale():
    """Three warm beads, up, over a clink of clay coins."""
    t = clock(1.1)
    chord = sum(after(t, 0.085 * i, bead, note, 0.8) * level
                for i, (note, level) in enumerate(((G4, 0.8), (C5, 0.9), (E5, 0.8))))
    coins = sum(after(t, delay, bead, note, 0.12) for delay, note in ((0.02, 1180), (0.11, 1320), (0.19, 1250)))
    return finish(room(chord + 0.16 * coins, 0.16, 0.4), 0.5)


def refuel():
    """A jug poured into the tank: each glug is higher, because less room is left."""
    t = clock(1.35)
    glugs = sum(after(t, 0.05 + 0.2 * i, bubble, 215 + 42 * i, 330 + 62 * i, 0.22) for i in range(5))
    pour = hiss(t, 9, 350, 1300) * np.sin(np.clip(t / 1.2, 0, 1) * np.pi) ** 2
    return finish(room(glugs + 0.28 * pour), 0.42)


def launch():
    """The bench lets go, then a soft breath carries the ship up and away."""
    t = clock(2.6)
    swell = np.sin(np.clip(t / 2.5, 0, 1) ** 0.7 * np.pi) ** 2
    rise = np.clip(t / 1.8, 0, 1)
    low, high = hiss(t, 10, 180, 450), hiss(t, 11, 450, 1300)
    breath = (low * (1 - 0.6 * rise) + high * 0.9 * rise) * swell
    pitch = C3 * 2 ** (np.sin(rise * np.pi / 2) ** 2)
    turn = 2 * np.pi * np.cumsum(pitch) / SHOT
    hum = (np.sin(turn) + 0.6 * np.sin(2 * turn) + 0.15 * np.sin(3 * turn)) * swell
    return finish(room(0.8 * pat(t, 330, 160, 0.3, 12, 0.5) + 1.5 * breath + 0.38 * hum, 0.2, 0.5), 0.55, 3500)


def refit():
    """Pressed on twice, then a fifth: it fits."""
    t = clock(1.1)
    return finish(room(0.8 * pat(t, 340, 180, 0.2, 13, 0.5) + after(t, 0.15, pat, 400, 215, 0.2, 14, 0.5)
                       + 0.75 * after(t, 0.3, bead, C4 * 2, 0.6) + 0.7 * after(t, 0.39, bead, G4 * 2, 0.7), 0.16, 0.4),
                  0.5)


def battery_low():
    """Two quiet beads, down. A reminder rather than an alarm."""
    t = clock(0.75)
    return finish(room(bead(t, A4, 0.4) + 0.9 * after(t, 0.17, bead, E4, 0.5)), 0.4)


def battery_empty():
    """The same, winding down until it stops."""
    t = clock(1.3)
    turn = 2 * np.pi * np.cumsum(E4 * 2 ** (-0.9 * np.clip((t - 0.3) / 0.8, 0, 1))) / SHOT
    yawn = (np.sin(turn) + 0.35 * np.sin(2 * turn)) * np.clip((t - 0.28) / 0.08, 0, 1) * fall(t - 0.28, 1.1, 0.05)
    return finish(room(bead(t, A4, 0.35) + 0.8 * yawn), 0.42)


# Loops ----------------------------------------------------------------------------------------------------------

def whole(pitch, seconds):
    """The nearest pitch that turns a whole number of times in the loop."""
    return round(pitch * seconds) / seconds


def swell(t, seconds, turns, depth, start):
    return 1 - depth * (0.5 + 0.5 * np.cos(2 * np.pi * (turns * t / seconds + start)))


def ring(sound, peak):
    """Level only: anything that filters in a line would open the circle."""
    sound = sound - np.mean(sound)
    return sound * peak / np.max(np.abs(sound))


def burn():
    """A clay stove: a low, steady rumble with a lazy flutter."""
    seconds = 4
    t = clock(seconds, LOOP)
    noise = np.random.default_rng(20)
    body = band(noise.standard_normal(len(t)), 140, 420, LOOP)
    breath = band(noise.standard_normal(len(t)), 350, 950, LOOP)
    flutter = 1 + 0.12 * band(noise.standard_normal(len(t)), 2, 9, LOOP)
    tone = sum(level * np.sin(2 * np.pi * whole(pitch, seconds) * t)
               for pitch, level in ((98, 0.5), (196.5, 0.5), (294, 0.2)))
    return ring(np.tanh(0.5 * (body + 0.45 * breath + 0.7 * tone) * flutter), 0.6)


def pad(t, seconds, notes, seed):
    """Held tones that never strike. Each is three close sines that drift in and out of step."""
    random = np.random.default_rng(seed)
    result = np.zeros(len(t))
    for pitch, level in notes:
        for drift in (-0.35, 0, 0.3):
            tone = np.sin(2 * np.pi * (whole(pitch + drift, seconds) * t + random.random()))
            result += level * tone * swell(t, seconds, random.integers(1, 4), 0.75, random.random())
    return result


def dust(t, seconds, low, high, seed):
    """Wind with nothing to blow against."""
    noise = np.random.default_rng(seed).standard_normal(len(t))
    return band(noise, low, high, LOOP) * swell(t, seconds, 2, 0.45, 0.2) * swell(t, seconds, 5, 0.25, 0.7)


AMBIENCE = 32


def ambience():
    """A hum that drifts, and a faint light every few seconds."""
    t = clock(AMBIENCE, LOOP)
    result = 0.42 * pad(t, AMBIENCE, ((C3, 0.35), (G3, 0.7), (C4, 0.7), (G4, 0.2)), 35) + 0.22 * dust(t, AMBIENCE, 220, 550, 36)
    # Far away lights. Their tails run over the end of the loop into its start.
    for moment, pitch, level in ((2.5, E5, 0.5), (8, C5, 0.6), (13.2, G4 * 2, 0.3), (19, A4, 0.6), (24.4, E5, 0.4),
                                 (29.8, C5, 0.45)):
        since = (t - moment) % AMBIENCE
        pitch = whole(pitch, AMBIENCE)
        light = np.sin(2 * np.pi * pitch * since) + 0.12 * np.sin(4 * np.pi * pitch * since)
        result += level * light * np.clip(since / 0.6, 0, 1) ** 2 * np.exp(-since / 1.3)
    return ring(result, 0.5)


CLIPS = {
    "Tap": (tap, SHOT), "Pick": (pick, SHOT), "Place": (place, SHOT), "Remove": (remove, SHOT),
    "Refuse": (refuse, SHOT), "Cell": (cell, SHOT), "Sale": (sale, SHOT), "Refuel": (refuel, SHOT),
    "Launch": (launch, SHOT), "Refit": (refit, SHOT), "BatteryLow": (battery_low, SHOT),
    "BatteryEmpty": (battery_empty, SHOT), "Burn": (burn, LOOP), "Ambience": (ambience, LOOP)
}


def save(path, sound, rate):
    with wave.open(str(path), "wb") as file:
        file.setnchannels(1)
        file.setsampwidth(2)
        file.setframerate(rate)
        file.writeframes(np.round(sound * 32767).astype("<i2").tobytes())


def main():
    folder = pathlib.Path(sys.argv[1])
    folder.mkdir(parents=True, exist_ok=True)
    for name, (make, rate) in CLIPS.items():
        save(folder / f"{name}.wav", make(), rate)


if __name__ == "__main__":
    main()

"""Render the original Ancient Warfare 1.1 score as seamless stereo PCM loops."""
from pathlib import Path
import wave

import numpy as np

RATE = 32000
OUTPUT = Path(__file__).resolve().parents[2] / "Assets" / "Resources" / "Menu"
# D Dorian, moving from the opening river theme to a higher answering phrase.
CHORDS = [
    (38, 50, 53, 57), (46, 50, 53, 58), (41, 48, 53, 57), (43, 50, 55, 59),
    (38, 50, 53, 57), (48, 52, 55, 60), (46, 50, 53, 58), (45, 49, 52, 57),
    (46, 50, 53, 58), (41, 48, 53, 57), (48, 52, 55, 60), (43, 50, 55, 59),
    (38, 50, 53, 57), (46, 50, 53, 58), (43, 50, 55, 59), (45, 49, 52, 57),
]
THEME = [
    ((0.5, 69, 1.0), (2, 72, 0.5), (2.5, 74, 1.4)),
    ((0, 72, 1.5), (2, 69, 0.75), (3, 65, 0.85)),
    ((0, 67, 1.0), (1.5, 69, 0.45), (2, 72, 1.8)),
    ((0, 71, 1.55), (2, 67, 1.65)),
    ((0.5, 69, 1.0), (2, 72, 0.5), (2.5, 74, 1.4)),
    ((0, 76, 1.0), (1.5, 74, 0.45), (2, 72, 1.65)),
    ((0, 70, 1.0), (1, 69, 0.75), (2, 65, 1.75)),
    ((0, 64, 1.45), (2, 69, 1.55)),
    ((0, 74, 1.4), (1.5, 77, 0.45), (2, 70, 1.7)),
    ((0, 72, 1), (1, 69, 0.85), (2, 65, 1.8)),
    ((0, 67, 0.75), (1, 72, 0.75), (2, 76, 1.7)),
    ((0, 74, 0.8), (1, 71, 0.8), (2, 67, 1.8)),
    ((0.5, 69, 0.7), (1.5, 72, 0.7), (2.5, 77, 1.35)),
    ((0, 77, 0.75), (1, 74, 0.75), (2, 70, 1.75)),
    ((0, 74, 1.1), (1.5, 71, 0.45), (2.5, 67, 1.3)),
    ((0, 69, 1), (1, 73, 0.75), (2, 69, 1.6)),
]


def render(name, bpm, battle):
    beat = 60 / bpm
    bars = 32
    frames = round(bars * 4 * beat * RATE)
    stereo = np.zeros((frames, 2))
    rng = np.random.default_rng(1208 if battle else 1703)

    def place(audio, beat_at, gain, pan):
        start = round(beat_at * beat * RATE) % frames
        gain_lr = gain * np.sqrt(np.array([1 - pan, 1 + pan]) * 0.5)
        end = min(len(audio), frames - start)
        stereo[start:start + end] += audio[:end, None] * gain_lr
        if end < len(audio):
            stereo[:len(audio) - end] += audio[end:, None] * gain_lr

    def voice(midi, beats, beat_at, gain, pan, tone):
        attack, release = {
            "reed": (0.085, 0.30), "string": (0.18, 0.56),
            "pluck": (0.007, 0.29), "horn": (0.045, 0.22)
        }[tone]
        duration = beats * beat
        t = np.arange(round((duration + release) * RATE)) / RATE
        env = np.minimum(t / attack, 1) * np.clip((duration + release - t) / release, 0, 1) ** 1.6
        f = 440 * 2 ** ((midi - 69) / 12)
        phase = 2 * np.pi * f * t
        if tone == "pluck":
            signal = (np.sin(phase) + 0.33 * np.sin(2 * phase) + 0.15 * np.sin(3.01 * phase))
            env *= np.exp(-3.2 * t)
        elif tone == "string":
            signal = 0.50 * np.sin(phase) + 0.23 * np.sin(phase * 1.003) + 0.18 * np.sin(phase * 0.997)
            signal += 0.12 * np.sin(phase * 2) + 0.075 * np.sin(phase * 3.002)
            env *= 0.88 + 0.12 * np.sin(2 * np.pi * 2.1 * t + midi)
        elif tone == "horn":
            q = phase + 0.15 * np.sin(2 * np.pi * 4.3 * t)
            signal = 0.75 * np.sin(q) + 0.30 * np.sin(2 * q) + 0.12 * np.sin(3 * q)
        else:
            q = phase + 0.28 * np.sin(2 * np.pi * 4.8 * t) * np.minimum(t * 3.0, 1)
            air = rng.normal(0, 1, len(t))
            air = np.convolve(air, np.ones(8) / 8, mode="same")
            signal = 0.85 * np.sin(q) + 0.11 * np.sin(2 * q) + 0.047 * np.sin(3 * q) + 0.075 * air
        place(signal * env, beat_at, gain, pan)

    def drum(beat_at, gain, low, pan):
        t = np.arange(int(RATE * (0.56 if low else 0.30))) / RATE
        noise = rng.normal(0, 1, len(t))
        noise = np.convolve(noise, np.ones(11 if low else 5) / (11 if low else 5), mode="same")
        ph = (49 if low else 110) * t + 2.6 * (1 - np.exp(-t * 33))
        body = np.sin(2 * np.pi * ph) * np.exp(-t * (11 if low else 23))
        skin = noise * np.exp(-t * (24 if low else 14))
        place((body * 0.76 + skin * 0.68) * np.minimum(t * 240, 1), beat_at, gain, pan)

    for bar in range(bars):
        chord = CHORDS[bar % len(CHORDS)]
        at = bar * 4
        second = bar >= 16
        tension = (0.80 + 0.19 * np.sin(bar * np.pi / 8 - 0.45)) if battle else (0.83 + 0.12 * np.sin(bar * np.pi / 8))
        for i, pitch in enumerate(chord):
            voice(pitch, 3.85, at, (0.064 if i == 0 else 0.046) * tension, -0.40 + i * 0.26, "string")
        for j, note in enumerate((0, 2, 1, 3, 2, 1, 3, 2)):
            if not battle and j in (3, 6) and not second:
                continue
            voice(chord[note] + (12 if note == 0 or j % 3 == 0 else 0), 0.44,
                  at + j * 0.5, (0.055 if battle else 0.071) * tension, -0.36 + (j % 3) * 0.28, "pluck")

        if battle:
            for hit, gain in ((0, 0.23), (1.5, 0.11), (2.5, 0.16), (3.5, 0.08)):
                drum(at + hit, gain * tension, hit != 3.5, 0.16 if hit == 3.5 else -0.12)
            voice(chord[0], 0.85, at + 2, 0.085 * tension, -0.22, "horn")
            if second:
                voice(chord[2] + 12, 0.72, at + 3, 0.057 * tension, 0.48, "horn")
        elif bar % 2 == 0:
            drum(at, 0.068, True, -0.10)

        if not battle or bar % 8 < 6:
            for step, pitch, duration in THEME[bar % len(THEME)]:
                voice(pitch if second or not battle else pitch - 12, duration, at + step,
                      (0.118 if not battle else 0.102) * tension, 0.20,
                      "horn" if battle else "reed")

    # Circular early reflections leave no hard tail cut where the player loops.
    dry = stereo.copy()
    for delay, gain in ((0.037, 0.105), (0.071, 0.078), (0.121, 0.075), (0.193, 0.058), (0.319, 0.038), (0.473, 0.025)):
        stereo += np.roll(dry[:, ::-1], round(RATE * delay), axis=0) * gain
    stereo = np.tanh(stereo * 1.06)
    stereo *= 0.75 / np.max(np.abs(stereo))
    clipped = np.int16(stereo * 32767)
    with wave.open(str(OUTPUT / name), "wb") as stream:
        stream.setnchannels(2)
        stream.setsampwidth(2)
        stream.setframerate(RATE)
        stream.writeframes(clipped.tobytes())
    print(f"{name}: {frames / RATE:.1f}s, RMS {np.sqrt(np.mean(stereo ** 2)):.3f}, seam {np.max(np.abs(stereo[-1] - stereo[0])):.5f}")


if __name__ == "__main__":
    render("music_menu.wav", 88, False)
    render("music_battle.wav", 120, True)

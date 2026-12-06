"""Render original ProjectC music (CC0-1.0). Python 3 and FFmpeg with Vorbis."""
from array import array
from math import exp, pi, sin, tanh
from pathlib import Path
import random
import subprocess
import sys
import tempfile
import wave

RATE = 44100
OUTPUT = Path(__file__).resolve().parents[1] / 'ProjectC.Client/Assets/Audios/ProjectC_Synth'
PHRASES = (
    (62, 65, 69, 67, 65, 62),
    (58, 62, 65, 67, 65, 62),
    (60, 62, 67, 70, 67, 65),
    (57, 62, 65, 69, 65, 62),
)
SYNTHS = {
    'string': (1.3, 0.006, .29, ((1, 1), (2.003, .36), (3.01, .20), (4.02, .085))),
    'reed': (1.16, 0.065, .51, ((1, 1), (2, .17), (3, .12))),
    'bass': (.68, .011, .27, ((1, 1), (2, .18))),
}
NOTE_CACHE = {}


def note(midi, instrument):
    key = (midi, instrument)
    if key in NOTE_CACHE:
        return NOTE_CACHE[key]
    length, attack, decay, partials = SYNTHS[instrument]
    hz = 440 * 2 ** ((midi - 69) / 12)
    tones = [2 * pi * hz * multiple for multiple, _ in partials]
    frames = array('f')
    for i in range(round(length * RATE)):
        t = i / RATE
        envelope = min(1, t / attack, (length - t) / .105) * exp(-t / decay)
        bend = 0.018 * sin(2 * pi * 4.65 * t) if instrument == 'reed' else .016 * exp(-t * 25)
        value = sum(sin(omega * t + bend * (k + 1)) * partials[k][1] * exp(-k * t * 1.2)
                    for k, omega in enumerate(tones))
        frames.append(envelope * value)
    NOTE_CACHE[key] = frames
    return frames


def percussion():
    rng = random.Random(5109)
    drum = array('f')
    tick = array('f')
    smooth = 0
    for i in range(round(.38 * RATE)):
        t = i / RATE
        noise = rng.uniform(-1, 1)
        smooth = smooth * .78 + noise * .22
        attack = min(1, t / .002, (.38 - t) / .035)
        drum.append(attack * (.8 * sin(2 * pi * (52 * t + 3.6 * (1 - exp(-t * 32))))
                              * exp(-t * 12) + .2 * smooth * exp(-t * 62)))
        tick.append(.25 * attack * (noise - smooth) * exp(-t * 65))
    return drum, tick


def arrangement(name, tempo, bars, intensity):
    beat = 60 / tempo
    frames = round(RATE * beat * 4 * bars)
    left = array('f', [0]) * frames
    right = array('f', [0]) * frames
    drum, tick = percussion()
    loop = name not in ('VictoryTheme', 'DefeatTheme')

    def mix(data, time, volume, pan, echo=0):
        start = round(time * RATE)
        if not loop and start >= frames:
            return
        for ear, gain in ((left, volume * (1 - pan)), (right, volume * (1 + pan))):
            for i, sample in enumerate(data):
                at = start + i
                if at >= frames:
                    if not loop:
                        break
                    at -= frames
                ear[at] += sample * gain
        if echo:
            mix(data, time + .284, volume * .23, -pan)
            mix(data, time + .431, volume * .11, pan)

    for bar in range(bars):
        phrase = PHRASES[bar % 4]
        if name == 'DefeatTheme':
            phrase = (65, 62, 60, 57, 55, 50)
        if name == 'VictoryTheme':
            phrase = (62, 65, 69, 74, 77, 81)
        for offset, index in ((0, 0), (1, 1), (1.5, 2), (2.25, 3), (3, 4), (3.5, 5)):
            if intensity < .8 and offset in (1.5, 3.5):
                continue
            variant = 12 if bar % 8 in (4, 5) and index >= 2 else 0
            mix(note(phrase[index] + variant, 'string'), (bar * 4 + offset) * beat,
                (.132 if index % 2 == 0 else .092) * (.70 + .30 * intensity), -.18, 1)
        if bar % 2 == 0:
            mix(note(phrase[2] + 12, 'reed'), (bar * 4 + 2.54) * beat, .047, .36, 1)
        for offset in (0, 2.5):
            mix(note(phrase[0] - 24, 'bass'), (bar * 4 + offset) * beat, .145 * intensity, 0)
        for offset in (0, 1.75, 2.5):
            mix(drum, (bar * 4 + offset) * beat, .13 * intensity, -.04)
        for offset in (.5, 1.5, 2.75, 3.5):
            mix(tick, (bar * 4 + offset) * beat, .11 * intensity, .34)

    result = array('h')
    for i in range(frames):
        fade = 1 if loop else min(1, i / (.12 * RATE), (frames - 1 - i) / (.9 * RATE))
        result.extend(round(tanh(channel[i] * 1.22) * fade * 32767) for channel in (left, right))
    if sys.byteorder != 'little':
        result.byteswap()
    return result


def main():
    OUTPUT.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as scratch:
        wav = Path(scratch) / 'source.wav'
        for profile in (('BattleTheme', 108, 16, 1), ('LobbyTheme', 87, 8, .53),
                        ('DeckTheme', 96, 8, .64), ('VictoryTheme', 108, 2, .79),
                        ('DefeatTheme', 85, 2, .37)):
            with wave.open(str(wav), 'wb') as output:
                output.setparams((2, 2, RATE, 0, 'NONE', 'not compressed'))
                output.writeframes(arrangement(*profile).tobytes())
            subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-i', str(wav),
                            '-strict', 'experimental', '-c:a', 'vorbis', '-q:a', '5', str(OUTPUT / (profile[0] + '.ogg'))], check=True)


if __name__ == '__main__':
    main()

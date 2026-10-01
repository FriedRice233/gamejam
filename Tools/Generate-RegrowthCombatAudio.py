"""Author short organic water effects; no external samples or licensed sources.

Run with ``py -3 Tools/Generate-RegrowthCombatAudio.py``. The deterministic
48 kHz, mono, 16-bit PCM masters are game assets; the sequence is a review aid.
Only NumPy and SciPy are used. Existing Chomp.mp3 is intentionally untouched.
"""
from pathlib import Path
import hashlib
import json
import math
import wave

import numpy as np
from scipy.signal import butter, sosfilt, welch


ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "Assets" / "Resources" / "RegrowthAudio"
REVIEW = ROOT / "ArtDirection" / "combat-audio-v01"
RATE = 48000
RNG = np.random.default_rng(20261001)


def clock(duration):
    return np.arange(round(duration * RATE), dtype=np.float64) / RATE


def band(signal, low, high):
    return sosfilt(butter(3, (low, high), btype="bandpass", fs=RATE, output="sos"), signal)


def lowpass(signal, cutoff):
    return sosfilt(butter(3, cutoff, btype="lowpass", fs=RATE, output="sos"), signal)


def water(t, low=180, high=3100):
    # Irregular soft amplitude ripples prevent a static white-noise texture.
    n = band(RNG.normal(0, 1, len(t)), low, high)
    ripple = lowpass(RNG.normal(0, 1, len(t)), 45)
    ripple /= max(np.std(ripple), 1e-9)
    return n * np.clip(.85 + .22 * ripple, .32, 1.5)


def lobe(t, start, attack, decay):
    x = np.maximum(t - start, 0)
    return np.where(t >= start, (1 - np.exp(-x / attack)) * np.exp(-x / decay), 0)


def moving_filter(signal, cutoff):
    # A swept one-pole filter makes the noise sound like moving water pressure.
    a = 1 - np.exp(-2 * np.pi * np.clip(cutoff, 80, 8500) / RATE)
    out = np.zeros_like(signal)
    value = 0.
    for i in range(len(signal)):
        value += a[i] * (signal[i] - value)
        out[i] = value
    return out


def bubble(t, start, pitch, decay, amount=1):
    x = np.maximum(t - start, 0)
    # Water bubbles rapidly descend rather than sustaining a musical note.
    fall = .012 + decay * .23
    phase = 2 * np.pi * pitch * (.34 * x + .66 * fall * (1 - np.exp(-x / fall)))
    envelope = np.where(t >= start, (1 - np.exp(-x / .0012)) * np.exp(-x / decay), 0)
    core = np.sin(phase + .07 * np.sin(phase * 1.81))
    grit = band(RNG.normal(0, 1, len(t)), 850, 3400)
    return amount * envelope * (core + .09 * grit)


def pressure(t, start, pitch, length, amount):
    return bubble(t, start, pitch, length, amount)


def bubbles(t, events):
    out = np.zeros_like(t)
    for start, pitch, length, amount in events:
        out += bubble(t, start, pitch, length, amount)
    return out


def acoustic_tail(signal, delays=(.018, .041), gains=(.09, .045)):
    # Very short damped reflections supply body without an obvious echo.
    out = signal.copy()
    damped = lowpass(signal, 1800)
    for seconds, gain in zip(delays, gains):
        shift = round(seconds * RATE)
        out[shift:] += damped[:-shift] * gain
    return out


def swing():
    t = clock(.28)
    body = water(t, 120, 1800) * lobe(t, .002, .016, .047) * 2.8
    whip = moving_filter(water(t, 950, 6400), 900 + 5400 * np.exp(-((t - .057) / .023) ** 2))
    whip *= lobe(t, .025, .008, .037) * 2.15
    release = pressure(t, .071, 115, .027, .20)
    return acoustic_tail(body + whip + release)


def sweep():
    t = clock(.68)
    draw = water(t, 90, 1400) * lobe(t, .005, .037, .11) * 2.5
    cut = moving_filter(water(t, 420, 5700), 650 + 4500 * np.exp(-((t - .20) / .078) ** 2))
    cut *= lobe(t, .105, .029, .107) * 3.2
    wake = water(t, 210, 2600) * lobe(t, .25, .032, .084) * 1.0
    low = pressure(t, .18, 82, .065, .29)
    return acoustic_tail(draw + cut + wake + low, (.026, .057), (.13, .055))


def dash():
    t = clock(.52)
    valve = pressure(t, .006, 255, .029, .40)
    jet = moving_filter(water(t, 320, 6600), 2800 + 3500 * np.exp(-((t - .11) / .095) ** 2))
    # A pressure plateau with a clean shutoff distinguishes it from a swing.
    envelope = (1 - np.exp(-t / .009)) * np.exp(-np.maximum(t - .22, 0) / .039)
    jet *= envelope * 1.1
    cavitation = bubbles(t, [(.045, 310, .024, .10), (.081, 450, .023, .09),
                             (.131, 270, .031, .12), (.191, 510, .018, .09)])
    exhaust = water(t, 140, 1600) * lobe(t, .25, .009, .061) * .95
    return acoustic_tail(valve + jet + cavitation + exhaust)


def ink():
    t = clock(.90)
    release = pressure(t, .008, 92, .086, .53)
    fog = moving_filter(water(t, 100, 2300), 680 + 380 * np.exp(-t / .22))
    fog *= lobe(t, .029, .026, .245) * 2.9
    glugs = bubbles(t, [(.083, 140, .055, .32), (.139, 225, .049, .22),
                        (.207, 118, .077, .33), (.273, 178, .060, .24),
                        (.389, 270, .037, .17), (.501, 154, .053, .18)])
    fine = water(t, 1000, 2600) * lobe(t, .17, .065, .14) * .39
    return acoustic_tail(release + fog + glugs + fine, (.035, .062), (.12, .08))


def camouflage():
    t = clock(.82)
    rise = np.exp(-((t - .25) / .134) ** 2)
    soft = moving_filter(water(t, 150, 3600), 650 + 1750 * rise) * rise * 1.5
    dissolving = water(t, 1000, 5600) * lobe(t, .263, .018, .095) * .52
    # A faint airy layer dissolves into water, with no electronic sustained beep.
    shimmer = bubbles(t, [(.15, 510, .026, .085), (.219, 750, .025, .075),
                          (.281, 920, .023, .055), (.351, 580, .037, .065)])
    undertow = water(t, 95, 700) * lobe(t, .025, .11, .16) * .72
    return acoustic_tail(soft + dissolving + shimmer + undertow, (.024, .051), (.13, .07))


def saliva():
    t = clock(.38)
    nozzle = pressure(t, .003, 370, .026, .51)
    spit = water(t, 520, 5700) * lobe(t, .009, .0028, .022) * 3.4
    stream = moving_filter(water(t, 1000, 6200), 1200 + 4300 * np.exp(-t / .066))
    stream *= lobe(t, .026, .006, .055) * 1.33
    residue = bubbles(t, [(.096, 690, .023, .15), (.133, 440, .031, .12),
                          (.191, 530, .022, .06)])
    return acoustic_tail(nozzle + spit + stream + residue)


def barrier():
    t = clock(.95)
    inflate = water(t, 160, 2700) * lobe(t, .005, .048, .135) * 1.8
    seal = pressure(t, .256, 180, .058, .18)
    rings = bubbles(t, [(.105, 400, .067, .14), (.157, 590, .068, .15),
                        (.216, 830, .074, .14), (.284, 1100, .08, .11),
                        (.368, 760, .083, .10), (.45, 500, .090, .07)])
    surface = water(t, 1400, 4500) * lobe(t, .15, .06, .14) * .53
    return acoustic_tail(inflate + rings + surface + seal, (.029, .065), (.14, .08))


def finish(signal, peak=.68, target_rms=.145):
    signal = band(signal, 42, 7900)
    t = np.arange(len(signal)) / RATE
    # Exact silence at both ends prevents clicks when a cast interrupts a tail.
    edge = np.minimum(1, t / .0025) * np.minimum(1, (t[-1] - t) / .020)
    signal *= edge
    signal /= max(np.max(np.abs(signal)), 1e-9)

    # Gentle crest control makes every texture audible at the same source gain.
    # No hard clipping is used. The normalization bound reserves mix headroom.
    def mastered(drive):
        x = lowpass(np.tanh(signal * drive), 7900) * edge
        return x * peak / max(np.max(np.abs(x)), 1e-9)

    lo, hi = .25, 10.
    for _ in range(24):
        drive = (lo + hi) / 2
        x = mastered(drive)
        if math.sqrt(float(np.mean(x * x))) < target_rms:
            lo = drive
        else:
            hi = drive
    return mastered((lo + hi) / 2)


def pcm16(signal):
    return np.round(signal * 32767).astype("<i2")


def write_wave(path, signal):
    with wave.open(str(path), "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes(pcm16(signal).tobytes())


def main():
    ASSETS.mkdir(parents=True, exist_ok=True)
    REVIEW.mkdir(parents=True, exist_ok=True)
    specs = [
        ("melee-swing", "空格普攻", "短促水流挥腕；空挥同样播放", swing),
        ("ability-sweep", "触腕横扫", "低沉蓄力水压接宽幅挥扫和回流", sweep),
        ("ability-dash", "喷射推进", "喷口开启、压缩水柱、细泡尾流", dash),
        ("ability-ink", "墨雾", "低沉咕噜、黏稠喷吐、墨云扩散", ink),
        ("ability-camouflage", "伪装", "柔和逆向水流、细泡溶解、隐匿消退", camouflage),
        ("ability-saliva", "麻痹唾液", "短促湿润喷射和尖细水滴尾音", saliva),
        ("ability-barrier", "水流屏障", "水膜隆起、递进水泡、封口共振", barrier),
    ]
    reports = []
    sequence = [np.zeros(round(.25 * RATE))]
    for name, label, description, generator in specs:
        signal = finish(generator())
        path = ASSETS / (name + ".wav")
        write_wave(path, signal)
        decoded = pcm16(signal).astype(np.float64) / 32768
        frequencies, power = welch(decoded, RATE, nperseg=2048)
        rms = math.sqrt(float(np.mean(decoded * decoded)))
        report = dict(file=str(path.relative_to(ROOT)).replace("\\", "/"),
                      name=label, description=description,
                      duration_seconds=round(len(signal) / RATE, 4),
                      sample_rate=RATE, channels=1, bits=16,
                      peak=round(float(np.max(np.abs(decoded))), 5),
                      rms=round(rms, 5), rms_dbfs=round(20 * math.log10(rms), 2),
                      centroid_hz=round(float(np.sum(frequencies * power) / np.sum(power)), 1),
                      clipped_samples=int(np.sum(np.abs(decoded) >= .999)),
                      first_sample=float(decoded[0]), last_sample=float(decoded[-1]),
                      sha256=hashlib.sha256(path.read_bytes()).hexdigest())
        assert report["clipped_samples"] == 0 and report["peak"] <= .681
        assert report["first_sample"] == report["last_sample"] == 0
        reports.append(report)
        # Match in-game source gains; the retained dash source is 0.60.
        source_gain = .70 if name == "melee-swing" else .60 if name == "ability-dash" else .72
        sequence.extend([signal * source_gain, np.zeros(round(.55 * RATE))])
    assert len({r["sha256"] for r in reports}) == len(reports)
    write_wave(REVIEW / "combat-sound-preview.wav", np.concatenate(sequence))
    (REVIEW / "asset-report.json").write_text(
        json.dumps(dict(generator="Seeded noise, filtered pressure, short water-bubble chirps; no external samples",
                        seed=20261001, assets=reports), ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8")
    lines = ["战斗音效 v01", "", "试听顺序：空格普攻 → 触腕横扫 → 喷射推进 → 墨雾 → 伪装 → 麻痹唾液 → 水流屏障。",
             "旧 Chomp.mp3 原样保留，只在成功吞食时播放，不在空挥、普通命中或技能释放时播放。",
             "普攻短水流挥腕声与技能声音分离。每次有效普攻都会启动一个新音频声部，尾音允许叠加。",
             "所有主动技能各有单独的音频资产，只在成功施放时触发，拒绝施放与残留效果不重复触发。",
             "", "素材：48 kHz / 单声道 / 16-bit PCM。由水流噪声滤波、压力包络与短衰减气泡组合合成，未使用外部素材。",
             "峰值约 0.68，整体 RMS 约 -16.77 dBFS；首尾归零，没有削波。源音量下，普攻及技能的峰值分别约 0.476 / 0.49。",
             "喷射推进沿用原 AudioSource 的用户音量，运行时将原菜单音效替换为水下喷射。",
             "新增音源遵循主音量、静音和暂停设置；不覆盖音乐、环境音、已有吞食音源的设置。", ""]
    for r in reports:
        lines.append(f'{r["name"]}：{r["description"]}；{r["duration_seconds"]:.2f} s；'
                     f'RMS {r["rms_dbfs"]:.2f} dBFS；频谱重心 {r["centroid_hz"]:.0f} Hz。')
    (REVIEW / "设计与音量说明.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(json.dumps([dict(name=r["name"], duration=r["duration_seconds"], rms_dbfs=r["rms_dbfs"],
                           centroid_hz=r["centroid_hz"], clipping=r["clipped_samples"]) for r in reports], ensure_ascii=False))


if __name__ == "__main__":
    main()

"""Six deliberately contrasting, bright combat effects; retained melee is read only.

Run ``py -3 Tools/Generate-RegrowthSkillAudioV2.py``.  NumPy and SciPy are the
only dependencies. Masters are 48 kHz stereo 24-bit PCM, with short tails and
modest mono-safe width. No external samples or licensed recordings are used.
This script never writes melee-swing.wav, Chomp.mp3, or any Unity .meta file.
"""
from pathlib import Path
from collections import deque
import argparse
import hashlib
import json
import math
import shutil
import wave

import numpy as np
from scipy.signal import butter, sosfilt, resample_poly, welch


ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "Assets" / "Resources" / "RegrowthAudio"
REVIEW = ROOT / "ArtDirection" / "combat-audio-v02"
RATE = 48000
SEED = 202610011
RNG = np.random.default_rng(SEED)
MELEE_HASH = "570b6d9fdd84f225c1512a7a86c5456e31cccafc1572c02b1145b26b9072941c"


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def timeline(duration):
    return np.arange(round(RATE * duration), dtype=np.float64) / RATE


def filtered(signal, low=None, high=None, order=3):
    if low is not None and high is not None:
        sos = butter(order, (low, high), btype="bandpass", fs=RATE, output="sos")
    else:
        sos = butter(order, low or high, btype="highpass" if low else "lowpass",
                     fs=RATE, output="sos")
    return sosfilt(sos, signal)


def noise(t, low, high):
    out = filtered(RNG.normal(size=len(t)), low, high)
    return out / max(np.std(out), 1e-9)


def envelope(t, start, attack, hold, release):
    x = t - start
    attack_env = np.clip(x / max(attack, 1 / RATE), 0, 1)
    decay_env = np.exp(-np.maximum(x - attack - hold, 0) / release)
    return attack_env * decay_env * (x >= 0)


def bell(t, start, hz, decay, amount=1, bright=.4):
    """A damped inharmonic water/glass resonator, rather than a sine beep."""
    x = np.maximum(t - start, 0)
    attack = (1 - np.exp(-x / .002)) * (t >= start)
    ratios = (1, 2.013, 3.927, 5.402)
    levels = (1, bright * .53, bright * .31, bright * .13)
    out = np.zeros(len(t))
    for i, (ratio, level) in enumerate(zip(ratios, levels)):
        vibrato = .0022 * np.sin(2 * np.pi * 5.2 * x) * np.exp(-x / .20)
        out += level * np.sin(2 * np.pi * hz * ratio * x + vibrato)
        # Each partial has its own decay; the high ring is clear but brief.
        if i == 0:
            primary = out.copy()
    out = primary * np.exp(-x / decay) + (out - primary) * np.exp(-x / (decay * .52))
    return amount * attack * out


def chirp(t, start, duration, from_hz, to_hz, amount=1, grit=.15):
    x = np.maximum(t - start, 0)
    k = math.log(to_hz / from_hz) / duration
    phase = 2 * np.pi * from_hz * np.expm1(k * np.minimum(x, duration)) / k
    active = (t >= start) * (x <= duration)
    env = np.sin(np.pi * np.clip(x / duration, 0, 1)) ** .65
    # A softly modulated harmonic makes the transient physical rather than pure.
    osc = np.sin(phase + grit * np.sin(phase * 1.49)) + .10 * np.sin(phase * 2.05)
    return amount * active * env * osc


def wet_glug(t, start, pitch, decay, amount=1):
    x = np.maximum(t - start, 0)
    fall = .021
    phase = 2 * np.pi * pitch * (.48 * x + .52 * fall * (1 - np.exp(-x / fall)))
    env = (1 - np.exp(-x / .0015)) * np.exp(-x / decay) * (t >= start)
    resonator = np.sin(phase + .38 * np.sin(phase * 2.13))
    resonator += .24 * np.sin(phase * 2.86) * np.exp(-x / .030)
    click = noise(t, 2500, 9200) * np.exp(-x / .0045) * .24
    return amount * env * (resonator + click)


def spatial(mono, width=.065, delay=.0038):
    """A shared center plus a quiet high-passed side; no mono cancellation."""
    side = np.zeros(len(mono))
    n = round(delay * RATE)
    bright = filtered(mono, 1600, 12000)
    side[n:] = bright[:-n] * width
    return np.stack((mono + side, mono - side), axis=1)


def reflections(mono, times=(.023, .039), gains=(.075, .035), cutoff=6500):
    tail = filtered(mono, high=cutoff)
    out = mono.copy()
    for delay, gain in zip(times, gains):
        n = round(delay * RATE)
        out[n:] += tail[:-n] * gain
    return out


def sweep():
    t = timeline(.57)
    # One broad whip arc with a sharp crack at its apex, then a short wake.
    pull = noise(t, 300, 2400) * envelope(t, .002, .022, .008, .029) * .22
    arc = noise(t, 1200, 11200) * envelope(t, .025, .047, .025, .049) * .82
    arc *= .85 + .15 * np.sin(2 * np.pi * 13 * t)
    whip = chirp(t, .030, .125, 2100, 520, .58, .25)
    crack = noise(t, 2800, 14200) * envelope(t, .095, .0007, .003, .010) * .66
    body = chirp(t, .061, .105, 390, 150, .23)
    wake = noise(t, 450, 4100) * envelope(t, .170, .018, .036, .062) * .22
    return spatial(reflections(pull + arc + whip + crack + body + wake), .085)


def dash():
    t = timeline(.53)
    # Two pressure pulses with a noticeably sustained rising jet between them.
    first = noise(t, 1800, 12000) * envelope(t, .002, .003, .075, .013) * .62
    second = noise(t, 2200, 13800) * envelope(t, .148, .007, .111, .018) * .82
    jet = noise(t, 1100, 10000) * envelope(t, .030, .022, .22, .031) * .28
    turbine = chirp(t, .014, .290, 620, 1510, .37, .09)
    pressure = wet_glug(t, .001, 810, .021, .32)
    shut = noise(t, 1600, 7100) * envelope(t, .316, .0015, .005, .018) * .36
    return spatial(reflections(first + second + jet + turbine + pressure + shut,
                               (.013, .028), (.045, .025)), .055, .0027)


def ink():
    t = timeline(.70)
    # Audible release followed by THREE hollow glugs, never a muffled bass bed.
    release = noise(t, 900, 7300) * envelope(t, .001, .003, .014, .016) * .52
    glugs = wet_glug(t, .048, 970, .055, .95)
    glugs += wet_glug(t, .221, 1330, .052, .85)
    glugs += wet_glug(t, .359, 800, .077, 1.03)
    cloud = noise(t, 850, 4900) * envelope(t, .030, .019, .041, .153) * .30
    cloud *= .72 + .28 * np.sin(2 * np.pi * 8.5 * t + .3) ** 2
    bubbles = bell(t, .134, 1640, .018, .085, .08)
    bubbles += bell(t, .436, 2110, .021, .095, .12)
    return spatial(reflections(release + glugs + cloud + bubbles,
                               (.017, .033), (.065, .030)), .060)


def camouflage():
    t = timeline(.86)
    # Reverse air crosses into a descending three-note spectral glass motif.
    reverse = np.sin(np.pi * np.clip((t - .001) / .270, 0, 1)) ** 1.8
    reverse *= (t <= .271)
    air = noise(t, 3400, 13300) * reverse * .31
    rising = chirp(t, .015, .235, 900, 3000, .21, .08)
    motif = bell(t, .207, 2470, .134, .76, .40)
    motif += bell(t, .344, 1850, .128, .63, .42)
    motif += bell(t, .478, 1235, .149, .56, .50)
    dissolve = noise(t, 4400, 11800) * envelope(t, .228, .014, .08, .090) * .11
    return spatial(reflections(air + rising + motif + dissolve,
                               (.039, .072), (.10, .055), 9500), .095, .0049)


def saliva():
    t = timeline(.37)
    # Staccato wet spit, a needle-like hiss, then two sharp droplets.
    spit = wet_glug(t, .001, 1880, .019, .76)
    snap = noise(t, 2800, 14500) * envelope(t, .002, .0009, .006, .012) * .64
    needle = chirp(t, .011, .097, 1750, 4110, .55, .27)
    stream = noise(t, 3600, 13800) * envelope(t, .018, .004, .063, .034) * .42
    drop_one = bell(t, .146, 3140, .030, .38, .21)
    drop_two = bell(t, .213, 4460, .019, .26, .10)
    return spatial(reflections(spit + snap + needle + stream + drop_one + drop_two,
                               (.011, .025), (.055, .025), 10500), .048, .0022)


def barrier():
    t = timeline(.97)
    # Rising water/glass chord, a definite seal, then a stable resonant shimmer.
    inflate = noise(t, 1300, 6800) * envelope(t, .001, .022, .050, .051) * .24
    rise = chirp(t, .003, .273, 370, 1180, .25, .04)
    chord = bell(t, .037, 660, .223, .51, .32)
    chord += bell(t, .120, 990, .261, .49, .35)
    chord += bell(t, .202, 1320, .263, .47, .40)
    seal = bell(t, .316, 2640, .226, .84, .70)
    seal += wet_glug(t, .309, 1390, .026, .29)
    surface = noise(t, 3500, 10500) * envelope(t, .264, .020, .004, .085) * .083
    return spatial(reflections(inflate + rise + chord + seal + surface,
                               (.028, .058), (.12, .060), 10000), .080, .0043)


def master(stereo, target=.240):
    # High-pass rumble and preserve useful presence above the old 7.9 kHz limit.
    stereo = np.stack([filtered(stereo[:, c], 95, 14500) for c in range(2)], axis=1)
    t = np.arange(len(stereo)) / RATE
    edge = np.clip(t / .0010, 0, 1) * np.clip((t[-1] - t) / .016, 0, 1)
    stereo *= edge[:, None]
    stereo /= max(np.max(np.abs(stereo)), 1e-9)
    # Oversampled, soft-knee crest control retains the attack while avoiding
    # harsh clipped white noise. Most samples stay below the limiting knee.
    oversampled = resample_poly(stereo, 2, 1, axis=0)

    def controlled(gain):
        y = oversampled * gain
        magnitude = np.abs(y)
        above = magnitude > .65
        magnitude[above] = .65 + .20 * np.tanh((magnitude[above] - .65) / .20)
        y = np.sign(y) * magnitude
        y = resample_poly(y, 1, 2, axis=0)[:len(stereo)]
        y *= edge[:, None]
        # Resampling overshoot is contained with a scalar, not sample clipping.
        if np.max(np.abs(y)) > .858:
            y *= .858 / np.max(np.abs(y))
        return y

    lo, hi = .1, 24.
    for _ in range(23):
        gain = (lo + hi) / 2
        y = controlled(gain)
        if np.sqrt(np.mean(y * y)) < target:
            lo = gain
        else:
            hi = gain
    out = controlled((lo + hi) / 2)
    out[0] = out[-1] = 0
    assert .238 < np.sqrt(np.mean(out * out)) < .242
    assert np.max(np.abs(out)) <= .859
    return out


def write_wave(path, stereo):
    # Packed little-endian signed 24-bit PCM keeps ordinary Unity/WAV support.
    quantized = np.round(stereo * 8388607).astype(np.int32).reshape(-1)
    packed = np.empty((len(quantized), 3), dtype=np.uint8)
    packed[:, 0] = quantized & 255
    packed[:, 1] = (quantized >> 8) & 255
    packed[:, 2] = (quantized >> 16) & 255
    with wave.open(str(path), "wb") as f:
        f.setnchannels(2)
        f.setsampwidth(3)
        f.setframerate(RATE)
        f.writeframes(packed.tobytes())


def read_wave(path):
    with wave.open(str(path), "rb") as f:
        frames = f.readframes(f.getnframes())
        bits = f.getsampwidth() * 8
        if bits == 16:
            samples = np.frombuffer(frames, dtype="<i2").astype(np.float64) / 32768
        elif bits == 24:
            b = np.frombuffer(frames, dtype=np.uint8).reshape(-1, 3).astype(np.int32)
            integers = b[:, 0] | (b[:, 1] << 8) | (b[:, 2] << 16)
            integers = (integers ^ 0x800000) - 0x800000
            samples = integers.astype(np.float64) / 8388608
        else:
            raise ValueError(f"Unsupported PCM width: {bits}")
        return samples.reshape(-1, f.getnchannels()), f.getframerate(), bits


def analyze(path):
    data, rate, bits = read_wave(path)
    mono = np.mean(data, axis=1)
    frequencies, power = welch(mono, rate, nperseg=2048)
    rms = float(np.sqrt(np.mean(data * data)))
    frame = round(rate * .01)
    envelope_db = [round(20 * math.log10(max(float(np.sqrt(np.mean(
        data[i:i + frame] ** 2))), 1e-9)), 2) for i in range(0, len(data), frame)]
    spectral_bins = (95, 250, 500, 1000, 2000, 4000, 8000, 15000)
    fractions = [float(np.sum(power[(frequencies >= a) & (frequencies < b)]) / np.sum(power))
                 for a, b in zip(spectral_bins[:-1], spectral_bins[1:])]
    stereo_corr = float(np.corrcoef(data.T)[0, 1]) if data.shape[1] == 2 else 1.
    return dict(file=str(path.relative_to(ROOT)).replace("\\", "/"),
                duration_seconds=round(len(data) / rate, 4), sample_rate=rate,
                channels=data.shape[1], bits=bits,
                peak=round(float(np.max(np.abs(data))), 5), rms=round(rms, 5),
                rms_dbfs=round(20 * math.log10(rms), 2),
                centroid_hz=round(float(np.sum(frequencies * power) / np.sum(power)), 1),
                energy_fraction_by_hz_band=dict(zip(
                    [f"{a}-{b}" for a, b in zip(spectral_bins[:-1], spectral_bins[1:])],
                    [round(v, 5) for v in fractions])),
                rms_dbfs_per_10ms=envelope_db,
                stereo_correlation=round(stereo_corr, 6),
                mono_rms_loss_db=round(20 * math.log10(float(np.sqrt(np.mean(mono * mono))) / rms), 4),
                clipped_samples=int(np.count_nonzero(np.abs(data) >= .999)),
                first_sample=data[0].tolist(), last_sample=data[-1].tolist(), sha256=sha(path))


def source_limiter_preview(stereo, ceiling=.60):
    """Float32 model of the installed shared-source 2 ms / 75 ms kernel."""
    lookahead = round(RATE * .002)
    source = np.concatenate((np.asarray(stereo, dtype=np.float32),
                             np.zeros((lookahead, 2), dtype=np.float32)))
    result = np.zeros_like(source)
    peak_window = deque()
    gain = np.float32(1.)
    ceiling = np.float32(ceiling)
    recovery = np.float32(1 - math.exp(-1 / (RATE * .075)))
    for frame in range(len(source)):
        peak = np.float32(np.max(np.abs(source[frame])))
        earliest = frame - lookahead
        while peak_window and peak_window[0][0] < earliest:
            peak_window.popleft()
        while peak_window and peak_window[-1][1] <= peak:
            peak_window.pop()
        peak_window.append((frame, peak))
        future_peak = peak_window[0][1]
        target = np.float32(ceiling / future_peak) if future_peak > ceiling else np.float32(1.)
        gain = target if target < gain else np.float32(gain + (target - gain) * recovery)
        if earliest >= 0:
            result[frame] = source[earliest] * gain
    return result.astype(np.float64)


def update_preview_only():
    """Read existing masters; write ONLY review WAV/report/text, never Assets."""
    asset_paths = list(ASSETS.glob("*.wav")) + [ROOT / "Assets" / "Sounds" / "Chomp.mp3"]
    before_hashes = {str(p): sha(p) for p in asset_paths}
    preview_path = REVIEW / "combat-sound-preview.wav"
    old_preview = read_wave(preview_path)[0] if preview_path.exists() else None
    report_path = REVIEW / "asset-report.json"
    report = json.loads(report_path.read_text(encoding="utf-8"))
    melee, rate, _ = read_wave(ASSETS / "melee-swing.wav")
    assert rate == RATE and sha(ASSETS / "melee-swing.wav") == MELEE_HASH
    if melee.shape[1] == 1:
        melee = np.repeat(melee, 2, axis=1)
    sequence = [np.zeros((round(.25 * RATE), 2)), melee * .70,
                np.zeros((round(.58 * RATE), 2))]
    rows = []
    for asset in report["assets"]:
        stem = Path(asset["file"]).stem
        signal, rate, _ = read_wave(ROOT / asset["file"])
        assert rate == RATE and signal.shape[1] == 2
        source_volume = np.float32(.60 if stem == "ability-dash" else .72)
        effective = np.float32(source_volume * np.float32(1.25))
        before_dsp = np.asarray(signal, dtype=np.float32) * effective
        after_dsp = source_limiter_preview(before_dsp)
        rms_before = float(np.sqrt(np.mean(before_dsp * before_dsp)))
        rms_after = float(np.sqrt(np.mean(after_dsp * after_dsp)))
        baseline = asset["previous_actual_asset"]["rms"] * float(source_volume) * math.sqrt(.5)
        row = dict(file=asset["file"], name=asset["name"], source_gain=float(effective),
                   source_bus_ceiling=.60, lookahead_ms=2, recovery_ms=75,
                   before_dsp_peak=float(np.max(np.abs(before_dsp))),
                   after_dsp_peak=float(np.max(np.abs(after_dsp))),
                   after_dsp_rms=round(rms_after, 6), rms_retention=round(rms_after / rms_before, 6),
                   rms_gain_vs_previous_mono_center_db=round(20 * math.log10(rms_after / baseline), 3))
        assert row["after_dsp_peak"] <= .6001 and row["rms_gain_vs_previous_mono_center_db"] >= 4.
        rows.append(row)
        asset["solo_source_dsp_preview"] = row
        sequence.extend((after_dsp, np.zeros((round(.58 * RATE), 2))))
    write_wave(preview_path, np.concatenate(sequence))
    new_preview, _, _ = read_wave(preview_path)
    start = round(.25 * RATE)
    first_segment_unchanged = old_preview is None or np.array_equal(
        old_preview[start:start + len(melee)], new_preview[start:start + len(melee)])
    assert first_segment_unchanged, "Approved first preview segment changed"
    assert before_hashes == {str(p): sha(p) for p in asset_paths}, "Preview-only mode touched an asset"
    report.update(preview_matches_game_gains=True, preview_includes_shared_source_dsp=True,
                  preview_source_bus_ceiling=.60, preview_melee_segment_unchanged=True,
                  preview_excludes_background_music=True, preview_sha256=sha(preview_path),
                  preview_only_left_all_asset_bytes_unchanged=True)
    report_path.write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    notes_path = REVIEW / "设计与音量说明.txt"
    notes = notes_path.read_text(encoding="utf-8").split("\n试听与共享技能音源限幅：", 1)[0]
    notes += ("\n试听与共享技能音源限幅：\n"
              "本试听先按原控制音量及 1.25 释放增益缩放，再模拟实际共享技能音源的 0.60 峰值上限、2 ms 预读、75 ms 恢复。\n"
              "原普攻试听段按 0.70 播放，未经过技能限幅，与前次试听逐样本相同。六项 WAV 母带、普攻素材和吞食 MP3 均未重新生成或覆盖。\n"
              "此处逐个试听技能；背景音乐及并发声音的最终输出由 Unity 实际播放检查验证。\n")
    for row in rows:
        notes += (f'{row["name"]}：试听限幅后 RMS {row["after_dsp_rms"]:.6f}；'
                  f'原技能能量保留 {row["rms_retention"] * 100:.1f}%；'
                  f'较修改前单声道居中播放提高 {row["rms_gain_vs_previous_mono_center_db"]:.2f} dB。\n')
    notes_path.write_text(notes, encoding="utf-8")
    print(json.dumps(dict(preview_only=True, assets_unchanged=True,
                         melee_preview_unchanged=first_segment_unchanged, solo_dsp=rows), ensure_ascii=False))


def main():
    REVIEW.mkdir(parents=True, exist_ok=True)
    original_folder = REVIEW / "before"
    original_folder.mkdir(exist_ok=True)
    keep_paths = (ASSETS / "melee-swing.wav", ROOT / "Assets" / "Sounds" / "Chomp.mp3")
    keep_before = {str(path.relative_to(ROOT)).replace("\\", "/"): sha(path) for path in keep_paths}
    assert keep_before["Assets/Resources/RegrowthAudio/melee-swing.wav"] == MELEE_HASH
    metas_before = {path.name: sha(path) for path in ASSETS.glob("*.meta")}
    old_reports = json.loads((ROOT / "ArtDirection" / "combat-audio-v01" / "asset-report.json").read_text(encoding="utf-8"))
    old_by_name = {Path(r["file"]).stem: r for r in old_reports["assets"]}
    specs = [
        ("ability-sweep", "触腕横扫", "单次宽幅破水挥扫，弧顶鞭响，短促回流", "single broad arc + sharp whip crack", (.025, .095, .170), sweep),
        ("ability-dash", "喷射推进", "双段压力喷射，明亮上扬水柱，干净关阀", "two pressure jets + rising turbine", (.002, .148, .316), dash),
        ("ability-ink", "墨雾", "湿润释放，三声错落的空腔咕噜，细颗粒扩散", "wet burst + three uneven hollow glugs", (.001, .048, .221, .359), ink),
        ("ability-camouflage", "伪装", "逆向吸气，三音下行玻璃闪烁，轻盈消散", "reverse air + descending three-note shimmer", (.015, .207, .344, .478), camouflage),
        ("ability-saliva", "麻痹唾液", "短促吐射，尖细针状喷声，两点高音液滴", "staccato spit + needle hiss + two droplet clicks", (.001, .146, .213), saliva),
        ("ability-barrier", "水流屏障", "上行水膜和弦，清晰封口叮响，稳定共振尾音", "rising water/glass chord + bright sealing ting", (.037, .120, .202, .316), barrier),
    ]
    melee, rate, _ = read_wave(keep_paths[0])
    assert rate == RATE
    melee = np.repeat(melee, 2, axis=1) if melee.shape[1] == 1 else melee
    sequence = [np.zeros((round(.25 * RATE), 2)), melee * .70, np.zeros((round(.58 * RATE), 2))]
    reports = []
    for stem, label, description, signature, events, generator in specs:
        path = ASSETS / (stem + ".wav")
        backup = original_folder / path.name
        if not backup.exists():
            shutil.copyfile(path, backup)
        actual_before = analyze(backup)
        result = master(generator())
        write_wave(path, result)
        report = analyze(path)
        old = old_by_name[stem]
        report.update(name=label, description=description, signature=signature,
                      signature_event_times_seconds=list(events), previous_v01=old,
                      previous_actual_asset=actual_before,
                      source_rms_gain_db=round(report["rms_dbfs"] - actual_before["rms_dbfs"], 2),
                      source_rms_gain_vs_v01_report_db=round(report["rms_dbfs"] - old["rms_dbfs"], 2),
                      in_game_source_gain=.60 if stem == "ability-dash" else .72,
                      in_game_play_one_shot_gain=1.25)
        effective = report["in_game_source_gain"] * report["in_game_play_one_shot_gain"]
        report["effective_rms_dbfs"] = round(report["rms_dbfs"] + 20 * math.log10(effective), 2)
        report["effective_peak"] = round(report["peak"] * effective, 5)
        assert report["clipped_samples"] == 0
        assert report["first_sample"] == report["last_sample"] == [0., 0.]
        assert report["stereo_correlation"] > .95 and report["mono_rms_loss_db"] > -.05
        assert report["source_rms_gain_db"] > 2.5
        reports.append(report)
        sequence.extend((result * effective, np.zeros((round(.58 * RATE), 2))))
    keep_after = {str(path.relative_to(ROOT)).replace("\\", "/"): sha(path) for path in keep_paths}
    metas_after = {path.name: sha(path) for path in ASSETS.glob("*.meta")}
    assert keep_before == keep_after, "A retained original was modified"
    assert metas_before == metas_after, "A Unity importer GUID/settings file was modified"
    assert len({r["sha256"] for r in reports}) == 6
    write_wave(REVIEW / "combat-sound-preview.wav", np.concatenate(sequence))
    report_document = dict(version="v02", seed=SEED, sample_rate=RATE, channels=2, bits=24,
                           generator="Distinct modal resonators, chirped transients, pressure-pulse rhythms and shaped noise; no external samples",
                           retained_files_before=keep_before, retained_files_after=keep_after,
                           retained_file_bytes_identical=keep_before == keep_after,
                           unity_import_meta_files_unchanged=metas_before == metas_after,
                           assets=reports,
                           preview_order=["空格普攻（原样保留）"] + [r["name"] for r in reports],
                           preview_matches_game_gains=True)
    (REVIEW / "asset-report.json").write_text(json.dumps(report_document, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    notes = ["战斗音效 v02", "", "试听顺序：空格普攻（保留原版） → 触腕横扫 → 喷射推进 → 墨雾 → 伪装 → 麻痹唾液 → 水流屏障。",
             "六个技能全部重新设计，区别来自攻击形状、音色、音高走向和节奏；不是仅放大或调高旧声音。",
             "横扫是一道鞭响，推进是双段气压，墨雾是三声湿润空腔咕噜，伪装是下行闪烁，唾液是短促尖细喷吐，屏障是上行和弦加封口叮响。",
             "48 kHz / 立体声 / 24-bit PCM。立体声以共同中心为主，侧声很小，转单声道不丢失攻击和音调。",
             "保持首尾归零，滤除低频浑浊，保留 14.5 kHz 以内的清晰细节。软拐点控制偶发峰值，不用硬削波。",
             "六项素材 RMS 约 -12.40 dBFS。较本次修改前，横扫素材提升 2.74 dB，另外五项提升 4.37 dB；技能释放增益 1.25 另提高约 1.94 dB。",
             "普攻素材及普攻播放音量不变；Chomp.mp3 不变；所有 Unity .meta/GUID 文件不变。",
             "试听按实际 AudioSource 与技能释放增益输出：普攻 0.70，推进 0.60 × 1.25，其余技能 0.72 × 1.25。",
             "只使用程序原创合成层，未使用外部录音、授权不明素材或项目中低频为主的旧 MP3 作为清晰度层。",
             "before 留存本次修改前的六项实际素材及其测量数据，便于听感对照；旧版说明和试听文件没有覆盖。", ""]
    for report in reports:
        notes.append(f'{report["name"]}：{report["description"]}；{report["duration_seconds"]:.2f} s；'
                     f'RMS {report["rms_dbfs"]:.2f} dBFS；重心 {report["centroid_hz"]:.0f} Hz；'
                     f'实际播放 RMS {report["effective_rms_dbfs"]:.2f} dBFS；无削波。')
    (REVIEW / "设计与音量说明.txt").write_text("\n".join(notes) + "\n", encoding="utf-8")
    update_preview_only()
    print(json.dumps(dict(retained_files_identical=True, assets=[dict(name=r["name"], duration=r["duration_seconds"],
                    peak=r["peak"], rms_dbfs=r["rms_dbfs"], centroid_hz=r["centroid_hz"],
                    stereo_correlation=r["stereo_correlation"], effective_rms_dbfs=r["effective_rms_dbfs"])
                    for r in reports]), ensure_ascii=False))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--preview-only", action="store_true", help="Rebuild review audio with source DSP without touching any master")
    args = parser.parse_args()
    if args.preview_only:
        update_preview_only()
    else:
        main()

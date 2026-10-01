"""Measure installed skill masters without changing any audio or user settings.

Run with ``py -3 Tools/Validate-RegrowthSkillAudioV2.py``. Reports contain
independent PCM loudness, stereo, edge, and pairwise timbre/rhythm measurements.
The known approved melee and original feeding recordings must remain exact.
"""
from pathlib import Path
import hashlib
import json
import math
import wave

import numpy as np
from scipy.signal import welch


ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "Assets" / "Resources" / "RegrowthAudio"
OUTPUT = ROOT / "ArtDirection" / "combat-audio-v02"
SKILLS = ("sweep", "dash", "ink", "camouflage", "saliva", "barrier")
PRESERVED = {
    ROOT / "Assets" / "Resources" / "RegrowthAudio" / "melee-swing.wav":
        "570b6d9fdd84f225c1512a7a86c5456e31cccafc1572c02b1145b26b9072941c",
    ROOT / "Assets" / "Sounds" / "Chomp.mp3":
        "eec3025470e03cdabfeff4bf4b2eb88884c2f5e615255a29440ce6f32cccc591",
}


def read_pcm(path):
    with wave.open(str(path), "rb") as source:
        channels, width, rate, frames = (source.getnchannels(), source.getsampwidth(),
                                       source.getframerate(), source.getnframes())
        raw = source.readframes(frames)
    if width == 3:
        packed = np.frombuffer(raw, dtype=np.uint8).reshape(-1, 3).astype(np.int32)
        integers = packed[:, 0] | (packed[:, 1] << 8) | (packed[:, 2] << 16)
        integers = np.where(integers >= 0x800000, integers - 0x1000000, integers)
        samples = integers.astype(np.float64) / 8388608
    elif width == 2:
        samples = np.frombuffer(raw, dtype="<i2").astype(np.float64) / 32768
    elif width == 4:
        samples = np.frombuffer(raw, dtype="<i4").astype(np.float64) / 2147483648
    else:
        raise ValueError(f"Unsupported {width}-byte PCM: {path}")
    return samples.reshape(-1, channels), rate, width


def cosine(a, b):
    return float(np.dot(a, b) / max(np.linalg.norm(a) * np.linalg.norm(b), 1e-12))


def main():
    checks, measurements, descriptors, pairs = [], {}, {}, []

    def check(condition, label):
        checks.append({"pass": bool(condition), "label": label})

    for path, expected in PRESERVED.items():
        actual = hashlib.sha256(path.read_bytes()).hexdigest()
        check(actual == expected, "Approved recording unchanged: " + path.name)

    hashes = set()
    for skill in SKILLS:
        path = ASSETS / ("ability-" + skill + ".wav")
        pcm, rate, width = read_pcm(path)
        channels = pcm.shape[1]
        duration = len(pcm) / rate
        peak = float(np.max(np.abs(pcm)))
        rms = float(np.sqrt(np.mean(pcm ** 2)))
        crest_db = 20 * math.log10(peak / max(rms, 1e-12))
        endpoint = float(max(np.max(np.abs(pcm[0])), np.max(np.abs(pcm[-1]))))
        stereo_difference = float(np.sqrt(np.mean((pcm[:, 0] - pcm[:, -1]) ** 2)))
        digest = hashlib.sha256(path.read_bytes()).hexdigest()
        hashes.add(digest)
        check(rate == 48000 and width == 3 and channels == 2,
              "48 kHz / 24-bit / stereo master: " + skill)
        check(.05 < duration < 3, "Useful one-shot duration: " + skill)
        check(.75 <= peak < .995 and .18 <= rms <= .34,
              "Audible unclipped master level: " + skill)
        check(not np.any(np.abs(pcm) >= .995), "No near-full-scale clipping: " + skill)
        check(endpoint < .005, "Quiet file endpoints avoid cut-edge clicks: " + skill)
        check(stereo_difference > .0001, "Stereo master contains useful channel difference: " + skill)

        # Preserve stereo energy: anti-phase material should not be hidden by
        # an unconditional mono downmix in the spectral diagnostic.
        frequencies, channel_psd = welch(pcm, fs=rate, nperseg=4096, axis=0)
        psd = np.mean(channel_psd, axis=1)
        centroid = float(np.sum(frequencies * psd) / max(np.sum(psd), 1e-12))
        band_edges = np.geomspace(80, 16000, 25)
        bands = np.array([np.sum(psd[(frequencies >= low) & (frequencies < high)])
                          for low, high in zip(band_edges[:-1], band_edges[1:])])
        # Relative-time energy measures the attack/rhythm independently of
        # duration, peak normalization, or stereo placement.
        bins = np.array([np.mean(block ** 2) for block in np.array_split(pcm, 32)])
        descriptors[skill] = (bands, bins)
        measurements[skill] = {
            "path": str(path), "sha256": digest, "seconds": duration,
            "rate": rate, "bits": width * 8, "channels": channels,
            "peak": peak, "rms": rms, "rms_dbfs": 20 * math.log10(rms),
            "crest_db": crest_db, "spectral_centroid_hz": centroid,
            "stereo_difference_rms": stereo_difference,
            "endpoint_peak": endpoint,
            "bright_energy_fraction_above_2khz": float(np.sum(psd[frequencies >= 2000]) / max(np.sum(psd), 1e-12)),
        }
    check(len(hashes) == len(SKILLS), "All six skill masters are independently authored waveforms")
    for i, first in enumerate(SKILLS):
        for second in SKILLS[i + 1:]:
            spectral = cosine(descriptors[first][0], descriptors[second][0])
            temporal = cosine(descriptors[first][1], descriptors[second][1])
            pairs.append({"first": first, "second": second,
                          "spectral_similarity": spectral, "rhythmic_similarity": temporal})
            check(not (spectral >= .985 and temporal >= .985),
                  "Different spectral or attack/rhythm signature: " + first + " / " + second)

    failures = sum(not item["pass"] for item in checks)
    output = {"checks": len(checks), "failures": failures,
              "measurements": measurements, "pairs": pairs, "results": checks}
    OUTPUT.mkdir(parents=True, exist_ok=True)
    (OUTPUT / "independent-master-measurements.json").write_text(
        json.dumps(output, indent=2, ensure_ascii=False), encoding="utf-8")
    lines = ["Independent installed skill master audit", ""]
    lines += [("PASS " if item["pass"] else "FAIL ") + item["label"] for item in checks]
    lines += ["", "Measured master levels:"]
    for skill, item in measurements.items():
        lines.append(f"{skill}: peak={item['peak']:.5f}; RMS={item['rms']:.5f}; "
                     f"centroid={item['spectral_centroid_hz']:.0f} Hz; "
                     f"bright fraction={item['bright_energy_fraction_above_2khz']:.3f}; "
                     f"duration={item['seconds']:.3f} seconds")
    lines += ["", f"{len(checks)} checks; {failures} failures",
              "RESULT: PASS" if failures == 0 else "RESULT: FAIL"]
    (OUTPUT / "independent-master-validation.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    print("\n".join(lines))
    raise SystemExit(1 if failures else 0)


if __name__ == "__main__":
    main()

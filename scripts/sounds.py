"""Cuts real recordings (freesound, CC0 / CC BY, see CREDITS.md) into the game's sounds. Needs ffmpeg."""
import glob, os, subprocess, tempfile, zipfile

# name: [(freesound id, start, seconds)], each cut becomes name_0.wav, name_1.wav, ...
CUTS = {
    "grass": [(521587, t, d) for t, d in [(0.09, 0.3), (0.79, 0.3), (1.48, 0.3), (2.26, 0.3), (3.04, 0.32), (3.79, 0.3)]],
    "stone": [(521590, t, d) for t, d in [(0.08, 0.3), (0.68, 0.3), (1.24, 0.3), (1.79, 0.3), (2.38, 0.3), (3.0, 0.3)]],
    "wood": [(38876, 0, 0.3)] + [(198962, t, d) for t, d in [(1.46, 0.3), (4.33, 0.3), (8.83, 0.3), (10.05, 0.3)]],
    "wade": [(221764, t, d) for t, d in [(0.45, 0.9), (1.47, 0.72), (2.37, 0.75), (4.0, 0.76), (5.7, 0.63)]],
    "leaves": [(342475, t, d) for t, d in [(0.53, 0.36), (1.23, 0.4), (2.01, 0.38), (2.85, 0.34), (3.83, 0.36)]]
              + [(411148, 0.79, 0.34), (411148, 1.33, 0.34)],
    "shot": [(693855, 0, 0.21)],
    "dry": [(467183, 0, 0.3)],
    "reload": [(370251, 0.3, 1.5)],
    "ricochet": [(148840, t, 0.36) for t in (0.0, 0.41, 0.83, 1.34)],
    "flesh": [(719198, t, 0.3) for t in (0.49, 1.99, 3.49, 5.0)],
    "body": [(346695, 0.55, 1.0)],
    "splash": [(249911, 1.39, 0.4), (249930, 2.41, 0.85)],
    "night": [(253664, 20, 30)],
}


def cut(source, start, seconds, out, slow=1.0, peak=-3.0):
    loud = subprocess.run(["ffmpeg", "-hide_banner", "-ss", str(start), "-t", str(seconds), "-i", source, "-ac", "1", "-af", "volumedetect",
                           "-f", "null", "-"], check=True, capture_output=True, text=True).stderr
    top = float(loud.split("max_volume:")[1].split("dB")[0])
    fade = f"afade=t=in:d=0.004,afade=t=out:st={max(seconds - 0.05, 0)}:d=0.05"
    deeper = f"aresample=22050,asetrate={int(22050 * slow)},aresample=22050," if slow != 1 else ""
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-ss", str(start), "-t", str(seconds), "-i", source, "-ac", "1", "-ar", "22050",
                    "-af", f"volume={peak - top:.1f}dB,{fade},{deeper}anull", out], check=True)


def main(packs, out):
    """packs: the downloaded zip files; out: folder for the .wav files."""
    os.makedirs(out, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        have = {}
        need = {i for cuts in CUTS.values() for i, _, _ in cuts}
        for p in packs:
            z = zipfile.ZipFile(p)
            for m in z.namelist():
                head = os.path.basename(m).split("_")[0]
                if head.isdigit() and int(head) in need and int(head) not in have:
                    have[int(head)] = os.path.join(tmp, head + ".ogg")
                    with open(have[int(head)], "wb") as f:
                        f.write(z.read(m))
        if need - set(have):
            raise SystemExit("sounds not in the library: " + str(need - set(have)))
        for name, cuts in CUTS.items():
            for n, (i, start, seconds) in enumerate(cuts):
                slow = 0.6 if name == "splash" else 1.0   # pitched down, a puddle sounds like a body of water
                cut(have[i], start, seconds, os.path.join(out, f"{name}_{n}.wav"), slow, -12.0 if name == "night" else -3.0)
    print("sounds ready:", len(glob.glob(os.path.join(out, "*.wav"))))


if __name__ == "__main__":
    import sys
    main(sys.argv[2:], sys.argv[1])

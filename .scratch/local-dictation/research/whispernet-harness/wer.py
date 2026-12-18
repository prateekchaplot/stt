"""Score a whispernet-harness results JSON against the ticket-10 references.

WER normalization is copied verbatim from stt-measure/bench.py so numbers are
directly comparable with ticket 10's rows.

Usage: python wer.py <results.json> [--clips <clips.json>]
"""
import argparse
import json
import re
from pathlib import Path

DEFAULT_CLIPS = Path(r"C:\Users\prate\AppData\Local\Temp\opencode\stt-measure\clips.json")


def norm_words(text):
    text = text.lower()
    text = re.sub(r"[^\w\s']", " ", text)
    return text.split()


def wer(ref, hyp):
    """Word error rate via Levenshtein DP over normalized word lists."""
    r, h = norm_words(ref), norm_words(hyp)
    if not r:
        return 0.0 if not h else 1.0
    prev = list(range(len(h) + 1))
    for i, rw in enumerate(r, 1):
        cur = [i]
        for j, hw in enumerate(h, 1):
            cur.append(min(prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + (rw != hw)))
        prev = cur
    return round(prev[-1] / len(r), 4)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("results")
    ap.add_argument("--clips", default=str(DEFAULT_CLIPS))
    args = ap.parse_args()

    run = json.loads(Path(args.results).read_text(encoding="utf-8"))
    manifest = json.loads(Path(args.clips).read_text(encoding="utf-8"))
    clips = run["Clips"]

    total_dur = sum(c["DurationS"] for c in clips.values())
    total_warm = sum(c["WallWarmS"] for c in clips.values())
    total_cold = sum(c["WallColdS"] for c in clips.values())

    print(f"model: {run['Model']}")
    print(f"runtime: forced={run['RuntimeForced']} loaded={run['RuntimeLoaded']}  beam={run['Beam']}")
    print(f"load: FromPath {run['ModelLoad']['FromPathS']}s + Build {run['ModelLoad']['BuildS']}s "
          f"= {run['ModelLoad']['TotalS']}s")
    print(f"sha256: {run['ModelSha256']}")
    print()
    hdr = f"{'clip':<20}{'dur':>7}{'cold':>8}{'warm':>8}{'rtf_w':>8}{'vram_pk':>9}{'wer':>8}"
    print(hdr)
    print("-" * len(hdr))
    rows = {}
    for name, c in clips.items():
        ref = manifest[name].get("reference")
        if ref is None:  # silence variants reuse the parent's reference
            ref = manifest[name.replace("_silence", "")].get("reference")
        text = c.get("Text")
        w = wer(ref, text) if (ref and text) else None
        rows[name] = {"wer": w, "rtf_warm": c["RtfWarm"], "wall_warm_s": c["WallWarmS"],
                      "wall_cold_s": c["WallColdS"], "duration_s": c["DurationS"],
                      "peak_vram_mb_warm": c["PeakVramMbWarm"], "text": text}
        print(f"{name:<20}{c['DurationS']:>7.1f}{c['WallColdS']:>8.2f}{c['WallWarmS']:>8.2f}"
              f"{c['RtfWarm']:>8.3f}{c['PeakVramMbWarm']:>9.0f}"
              f"{('%.3f' % w) if w is not None else '   n/a':>8}")
    print("-" * len(hdr))
    print(f"{'TOTAL':<20}{total_dur:>7.1f}{total_cold:>8.2f}{total_warm:>8.2f}"
          f"{total_warm / total_dur:>8.4f}")
    print()
    print(f"overall warm RTF: {total_warm / total_dur:.4f}  ({total_warm:.1f}s for {total_dur:.0f}s audio)")
    if run.get("PromptTest"):
        pt = run["PromptTest"]
        print(f"\nprompt smoke test (built in {pt['buildS']}s):")
        for name, p in pt["clips"].items():
            print(f"  {name}: {p['WallS']}s")
            print(f"    {p['Text'][:200]}")
    out = Path(args.results).with_suffix(".wer.json")
    out.write_text(json.dumps(rows, indent=2, ensure_ascii=False), encoding="utf-8")
    print(f"\n-> {out}")


if __name__ == "__main__":
    main()
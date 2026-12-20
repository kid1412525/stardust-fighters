#!/usr/bin/env python3
"""Regenerate every sound of Stardust Fighters (deterministic: fixed seeds). Never plays anything.

    Tools/audio/.venv/bin/python Tools/audio/build_audio.py            # everything + verification
    Tools/audio/.venv/bin/python Tools/audio/build_audio.py --sfx      # only sound effects (+ loops)
    Tools/audio/.venv/bin/python Tools/audio/build_audio.py --music    # only music
    Tools/audio/.venv/bin/python Tools/audio/build_audio.py --only main_fire battle
    Tools/audio/.venv/bin/python Tools/audio/build_audio.py --verify   # checks only

Setup (once):  python3 -m venv Tools/audio/.venv && Tools/audio/.venv/bin/pip install numpy scipy numba
(numba is optional but makes the build much faster). If run with a Python that lacks numpy,
the script re-launches itself with Tools/audio/.venv when it exists.
"""
from __future__ import annotations

import os
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
SFX_DIR = ROOT / "Assets/Resources/Audio/Sfx"
MUS_DIR = ROOT / "Assets/Resources/Audio/Music"

try:
    import numpy  # noqa: F401
    import scipy  # noqa: F401
except ImportError:
    venv_py = HERE / ".venv/bin/python"
    if venv_py.exists() and Path(sys.executable).resolve() != venv_py.resolve():
        os.execv(str(venv_py), [str(venv_py), str(Path(__file__).resolve())] + sys.argv[1:])
    sys.exit("numpy/scipy missing: python3 -m venv Tools/audio/.venv && Tools/audio/.venv/bin/pip install numpy scipy numba")

sys.path.insert(0, str(HERE))


def _check(name, x):
    import numpy as np
    if not np.all(np.isfinite(x)):
        raise RuntimeError(f"{name}: NaN/Inf in render")


def _job_sfx(name: str):
    import sfx
    from dsp import write_wav
    t0 = time.time()
    x = sfx.render(name)
    _check(name, x)
    write_wav(SFX_DIR / f"{name}.wav", x, seed=len(name))
    return name, time.time() - t0


def _job_music(key: str):
    import music
    from dsp import write_wav
    t0 = time.time()
    outs = music.render_track(key, verbose=True)
    for name, x in outs.items():
        _check(name, x)
        write_wav(MUS_DIR / f"{name}.wav", x, seed=len(name) + 100)
    return key, time.time() - t0


def main(argv):
    import multiprocessing as mp
    import sfx
    import music
    import verify

    flags = {"--sfx", "--music", "--verify"}
    want_sfx = "--sfx" in argv or not (flags & set(argv))
    want_mus = "--music" in argv or not (flags & set(argv))
    only = []
    if "--only" in argv:
        only = [a for a in argv[argv.index("--only") + 1:] if not a.startswith("--")]
    SFX_DIR.mkdir(parents=True, exist_ok=True)
    MUS_DIR.mkdir(parents=True, exist_ok=True)

    names = sfx.files()
    sfx_jobs = [n for n in names if (not only or n in only or names[n][0] in only)] if (want_sfx or only) else []
    mus_jobs = [k for k in music.TRACKS if (not only or k in only)] if (want_mus or only) else []
    if "--verify" in argv and not only:
        sfx_jobs, mus_jobs = [], []

    # warm the numba cache in this process so workers load compiled kernels instead of racing to compile
    import numpy as np
    from dsp import saw, svf, ks_string, _release
    saw(220.0, 64)
    svf(np.zeros(64), 1000.0, 0.7, "lp")
    ks_string(220.0, 256, 1.0, 0.5, np.ones(32))
    _release(np.ones(8), 0.9)

    t0 = time.time()
    if sfx_jobs or mus_jobs:
        ctx = mp.get_context("spawn")
        with ctx.Pool(max(1, min(os.cpu_count() or 4, 10))) as pool:
            res_m = [pool.apply_async(_job_music, (k,)) for k in mus_jobs]   # longest jobs first
            res_s = [pool.apply_async(_job_sfx, (n,)) for n in sfx_jobs]
            for r in res_m + res_s:
                name, dt = r.get()
                print(f"  built {name:20s} {dt:6.1f}s", flush=True)
        print(f"build finished in {time.time() - t0:.1f}s")
    ok = verify.run(ROOT)
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))

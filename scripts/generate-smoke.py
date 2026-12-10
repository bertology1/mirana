"""Makes src/GameAtlas.App/Assets/Smoke.png: the drifting smoke above Home's prompts (#278).

A soft, horizontally tileable smoke band in the page colour #0B0F14, 1536 x 160 RGBA. Fractal noise made in the
frequency domain is periodic, so the left and right edges meet without a seam; it's stretched a little wider than tall
to read as drifting wisps. The top fades out (smootherstep), so the band has no edge. Run: python3 scripts/generate-smoke.py
"""
import numpy as np
from PIL import Image

W, H = 1536, 160
rng = np.random.default_rng(278)

def fractal(w, h, beta, stretch):
    fx = np.fft.fftfreq(w)[None, :] * stretch
    fy = np.fft.fftfreq(h)[:, None]
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1
    spectrum = (rng.normal(size=(h, w)) + 1j * rng.normal(size=(h, w))) / f ** beta
    spectrum[0, 0] = 0
    spectrum[f > 0.03] = 0                  # no fine speckle: smoke is soft
    n = np.real(np.fft.ifft2(spectrum))
    lo, hi = np.percentile(n, 2), np.percentile(n, 98)
    return np.clip((n - lo) / (hi - lo), 0, 1)

# Wide, low wisps at two scales; many per tile so the drift never shows one big blob going by.
n = 0.6 * fractal(W, H, 1.1, 2.5) + 0.4 * fractal(W, H, 0.8, 1.8)
n = np.clip((n - 0.3) / 0.55, 0, 1)
n = n * n * (3 - 2 * n)                     # soft wisps, clear gaps

y = np.linspace(0, 1, H)[:, None]           # 0 at the top, 1 at the bottom
t = np.clip(y / 0.75, 0, 1)
fade = t * t * t * (t * (6 * t - 15) + 10)  # smootherstep: no top edge
alpha = np.clip((0.12 + 0.5 * n) * fade, 0, 1)

rgba = np.zeros((H, W, 4), np.uint8)
rgba[..., 0], rgba[..., 1], rgba[..., 2] = 0x0B, 0x0F, 0x14
rgba[..., 3] = np.round(alpha * 255).astype(np.uint8)
Image.fromarray(rgba, "RGBA").save("src/GameAtlas.App/Assets/Smoke.png", optimize=True)
print("Smoke.png", W, "x", H)

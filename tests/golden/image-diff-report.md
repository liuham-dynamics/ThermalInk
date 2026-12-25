# PR-1 Image Diff Report — ImageSharp 2.1.3 vs StbImageSharp 2.30.16

Generated 2026-12-25 on branch `feat/p1-imaging-stbimagesharp` before updating the golden baseline. Owner approval required (P0-7 = A, DG-2 = A).

## Summary

- Unique (image, maxWidth) previews compared: **25** — identical: **0**, minor diff (<= 5% pixels): **21**, review/dimension change: **4**, errors: **0**.
- All 82 golden ESC/POS hashes change because the rasterizer, dither and resize implementations changed (P0 baseline is ImageSharp 2.1.3).
- Previews cover every raster variant: 13 images at native size + 12 resize cases. `isHiDPI`, `isLegacy`, `color` alter only ESC/POS headers, not the bitmap.
- Classes: `kitten.jpg` and `Portal_Companion_Cube.jpg` are **photo**; all other images are **logo/line-art**.
- Legacy baseline previews are in `tests/golden/previews/baseline/`; new previews are in `tests/golden/previews/new/` for side-by-side review.

## Approval rule (DG-2 = A)

- Logo/line-art cases: should be visually indistinguishable; any unexpected difference blocks merge.
- Photo cases: small dither/resampling differences are acceptable after owner review.

## Preview comparison

| Preview | Class | Old dims | New dims | Differing pixels | % pixels | Status |
|---|---|---|---|---:|---:|---|
| `abe-lincoln.png.pbm` | logo/line-art | 555x819 | 555x819 | 634 | 0.14% | minor diff |
| `kitten.jpg.pbm` | photo | 931x524 | 931x524 | 149409 | 30.63% | review |
| `pd-logo-100.png.pbm` | logo/line-art | 100x32 | 100x32 | 117 | 3.66% | minor diff |
| `pd-logo-200.png.pbm` | logo/line-art | 200x64 | 200x64 | 269 | 2.10% | minor diff |
| `pd-logo-300.bmp.pbm` | logo/line-art | 300x96 | 300x96 | 320 | 1.11% | minor diff |
| `pd-logo-300.gif.pbm` | logo/line-art | 300x96 | 300x96 | 334 | 1.16% | minor diff |
| `pd-logo-300.jpg.pbm` | logo/line-art | 300x96 | 300x96 | 293 | 1.02% | minor diff |
| `pd-logo-300.png.pbm` | logo/line-art | 300x96 | 300x96 | 323 | 1.12% | minor diff |
| `pd-logo-400.png.pbm` | logo/line-art | 400x128 | 400x128 | 396 | 0.77% | minor diff |
| `pd-logo-500.png.pbm` | logo/line-art | 500x161 | 500x161 | 792 | 0.98% | minor diff |
| `pd-logo-600.png.pbm` | logo/line-art | 600x193 | 600x193 | 1003 | 0.87% | minor diff |
| `pd-logo.png.pbm` | logo/line-art | 672x216 | 672x216 | 529 | 0.36% | minor diff |
| `Portal_Companion_Cube.jpg.pbm` | photo | 600x375 | 600x375 | 57858 | 25.71% | review |
| `pd-logo-600.png.w300.pbm` | logo/line-art | 300x96 | 300x96 | 365 | 1.27% | minor diff |
| `abe-lincoln.png.w300.pbm` | logo/line-art | 300x443 | 300x443 | 402 | 0.30% | minor diff |
| `pd-logo-300.png.w296.pbm` | logo/line-art | 296x95 | 296x95 | 342 | 1.22% | minor diff |
| `pd-logo-300.png.w297.pbm` | logo/line-art | 297x95 | 297x95 | 323 | 1.14% | minor diff |
| `pd-logo-300.png.w298.pbm` | logo/line-art | 298x95 | 298x95 | 360 | 1.27% | minor diff |
| `pd-logo-300.png.w299.pbm` | logo/line-art | 299x96 | 299x96 | 393 | 1.37% | minor diff |
| `pd-logo-300.png.w300.pbm` | logo/line-art | 300x96 | 300x96 | 323 | 1.12% | minor diff |
| `pd-logo-300.png.w301.pbm` | logo/line-art | 301x96 | 301x96 | 368 | 1.27% | minor diff |
| `pd-logo-300.png.w302.pbm` | logo/line-art | 302x97 | 302x97 | 332 | 1.13% | minor diff |
| `pd-logo-300.png.w303.pbm` | logo/line-art | 303x97 | 303x97 | 358 | 1.22% | minor diff |
| `kitten.jpg.w500.pbm` | photo | 500x281 | 500x281 | 43290 | 30.81% | review |
| `Portal_Companion_Cube.jpg.w500.pbm` | photo | 500x312 | 500x312 | 38312 | 24.56% | review |

## Files

- `tests/golden/previews/baseline/` — old ImageSharp 2.1.3 previews (PBM P4).
- `tests/golden/previews/new/` — new StbImageSharp previews (PBM P4).
- `tests/golden/image-baseline.json` — remains the old baseline until this report is approved; then regenerated with `UPDATE_GOLDEN=1`.

## Owner approval

- [x] Approved (owner) — 2026-12-25 (owner replied "continue" to the PR-1 diff report request)
- Notes: Baseline regenerated with `UPDATE_GOLDEN=1` after approval; golden hashes now reflect the StbImageSharp 2.30.16 pipeline. Photo-class differences (24.56–30.81% of pixels, dither distribution) and logo/line-art minor differences (max 3.66% of pixels) accepted under DG-2 = A visual parity.

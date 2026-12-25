# Golden image baseline

`image-baseline.json` records the SHA-256 and emitted byte length for every
image case produced by the current **StbImageSharp 2.30.16** pipeline (regenerated
with `UPDATE_GOLDEN=1` on 2026-12-25 after owner approval of the PR-1 diff report).
It was originally captured from ImageSharp 2.1.3 before the replacement; the old
ImageSharp previews remain in `previews/baseline/`, and the StbImageSharp previews in
`previews/new/` are the ones reviewed in `image-diff-report.md`.

## Captured cases

- Every image in `samples/EscPos.NET.ConsoleTest/images` except `pd-logo.svg`
  (PNG, JPEG, BMP, GIF) with `isHiDPI` in `{true, false}` and
  `isLegacy` in `{true, false}`.
- Resize cases exercised by ConsoleTest: 600→300, `abe-lincoln`→300,
  `pd-logo-300`→296..303, `kitten`→500, `Portal_Companion_Cube`→500, each in
  legacy and non-legacy mode.
- Colour values 2 and 3 for `pd-logo-300.png`.
- `BufferImage` output for `pd-logo-300.png` (legacy and non-legacy).

## Running

```powershell
dotnet test tests/EscPos.NET.GoldenTests/EscPos.NET.GoldenTests.csproj -c Release
```

Regenerate after an approved intentional output change (for example a resizer or
dither adjustment; include previews and a short approval note in the change/PR):

```powershell
$env:UPDATE_GOLDEN = "1"
dotnet test tests/EscPos.NET.GoldenTests/EscPos.NET.GoldenTests.csproj -c Release
Remove-Item Env:UPDATE_GOLDEN
```

For future changes, attach a summary of every changed case and a human-approved reason
(for example, resampler/dither differences) to the updated `image-baseline.json`.

- `previews/baseline/` — 1-bpp PBM previews of the unique `(image, maxWidth)` rasters
  produced by ImageSharp 2.1.3 before removal (25 files; captured 2026-12-25).
- `previews/new/` — the same previews produced by the StbImageSharp rasterizer in PR-1.
- `image-diff-report.md` — old-vs-new pixel comparison; approved by owner
  on 2026-12-25 (DG-2 = A, P0-7 = A) and `image-baseline.json` regenerated with `UPDATE_GOLDEN=1`.

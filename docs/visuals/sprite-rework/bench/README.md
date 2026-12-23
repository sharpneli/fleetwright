# The sprite mockups' bench

Python that drew the pictures in `../img/` (docs/visuals/sprite-rework.md). A reference for the rules and their numbers, not code to port.

1. `Dump.cs` with `dump.csproj.txt` (rename it; paths assume it sits beside a checkout named `fw`): builds designs with our generator and writes each ship's `view.json` (TopView, clutter, palette, dazzle) and today's SVGs: `dump ships shipgen/designs/*.json`.
2. `gcc -O3 -march=native -ffast-math -fopenmp -shared -fPIC shade.c -o shade.so -lm`; needs numpy, opencv, Pillow and `rsvg-convert`.
3. `SHIPS=ships OUT=out python3 job.py bismarck` draws and lights a ship, and checks its outline against today's for the four with a "before"; `python3 sheets.py "fleet()"` makes a sheet.

`canvas.py` the solids (chamfer, well, dome, cylinder, floating slab); `ship.py` every part, the finishes and the wear table; `light.py` LightTable's sun and sky with shiplight.glsl's shading; `old.py` today's SVGs under the same light.
`turrets.py` the turret shapes, their leeway and which look has which; `tiles.py` draws `turrets.jpg` (needs a `sheets/` folder); `wear.py` draws `wear.jpg` and measures the slider's steps.
`hulls.py` the bows and sterns, their limits and which look has which; `ends.py SHIP` draws a ship's tiles, `ends.py` alone makes `bows.jpg` and `sterns.jpg` from them; `silhouettes.py` the outlines; `check.py` measures every design against the limits.

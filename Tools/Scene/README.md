# How the scene of the game test is made

`Assets/Scene/kotor.pak` holds everything the scene draws. It is made by these scripts, in this order:

1. `dem.py` — the relief: coast line from the ASTER Water Body Dataset (NASA / METI), heights from known summits, ridges and passes.
2. `dem2.py` + `ero.c` — fine forms and erosion.
3. `tree.mjs` — trees and bushes, grown with [ez-tree](https://github.com/dgreenheck/ez-tree) (MIT).
4. `tex.py` — noise and cloud volumes.
5. `mats.py` — stone, plaster, tiles, wood, rock, grass, soil: photographed materials from [Poly Haven](https://polyhaven.com) (CC0), brought to one size.
6. `imp.py` + `bake.c`, `imppack.py` — pictures of 16 trees, bushes and groups of them from eight sides (models from Poly Haven, CC0; the cypress from ez-tree).
7. `house.py`, `place.py` — 30 houses, churches, boats, quays, terrace walls and their places along the slopes.
8. `pack.py` — puts them together.

The shaders are in `Services/Scene/Kotor.hlsl`.

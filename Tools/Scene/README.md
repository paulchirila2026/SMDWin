# How the scene of the game test is made

`Assets/Scene/kotor.pak` holds everything the scene draws. It is made by these scripts, in this order:

1. `dem.py` — the relief: coast line from the ASTER Water Body Dataset (NASA / METI), heights from known summits, ridges and passes.
2. `dem2.py` + `ero.c` — fine forms and erosion.
3. `tree.mjs` — trees and bushes, grown with [ez-tree](https://github.com/dgreenheck/ez-tree) (MIT).
4. `tex.py` — stone, plaster, tiles, wood, rock, soil (calculated) and the bark / leaf pictures of ez-tree.
5. `house.py`, `place.py` — houses, churches, boats and their places.
6. `pack.py` — puts them together.

The shaders are in `Services/Scene/Kotor.hlsl`.

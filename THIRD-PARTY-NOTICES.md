# Third-party notices

SMD Win uses the following open-source components and data. Each remains under its own license.

## Libraries (NuGet)

| Component | License | Used for |
|---|---|---|
| [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | MPL-2.0 | Sensors: temperatures, voltages, fans, clocks, power |
| [WPF-UI](https://github.com/lepoco/wpfui) | MIT | Windows 11 style controls |
| [PDFsharp](https://github.com/empira/PDFsharp) | MIT | PDF reports |
| [SharpDX](https://github.com/sharpdx/SharpDX) | MIT | DirectX access for the graphics stress test |
| [Serilog](https://github.com/serilog/serilog) (+ Sinks.File, Sinks.Debug, Enrichers.Thread) | Apache-2.0 | Logging |
| System.Management, System.ServiceProcess.ServiceController, System.Security.Cryptography.Pkcs | MIT | WMI, services, helpers (.NET) |

## Bundled programs

### smartmontools — `Tools/smartctl.exe`, `Tools/drivedb.h`
- Version 7.5, unmodified. License: GPL-2.0-or-later (full text in `Tools/smartmontools-COPYING.txt`).
- Run as a separate process; it is not linked into SMD Win.
- Source code: https://github.com/smartmontools/smartmontools/releases/tag/RELEASE_7_5

### PawnIO — `Assets/PawnIO_setup.exe`
- Official signed installer, redistributed unmodified and run as a separate process.
- SMD Win talks to the driver through its standard interface.
- Project and license: https://github.com/namazso/PawnIO

## Icons

### Fluent UI System Icons — `Services/FluentIcons.cs`, `views/Icons*.xaml`, page icons

- Copyright (c) 2020 Microsoft Corporation — MIT License
- https://github.com/microsoft/fluentui-system-icons
- The "regular" 24 px icons are converted to WPF path data. The graphics card, fan and Windows logo icons are SMD Win's own drawings in the same style.

## Data

| Data | Source | License |
|---|---|---|
| Hardware database (`Data/HardwareDB`) | [buildcores-open-db](https://github.com/buildcores/buildcores-open-db), completed from manufacturer specifications | ODC-By 1.0 |
| CPU profiles (`Data/HardwareDB/cpu_profiles.json.gz`) | [CPU Specification Dataset](https://github.com/felixsteinke/cpu-spec-dataset) by Felix Steinke, revision c1eb2bf; source and scripts in `Tools/HardwareDB` | AGPL-3.0 |
| Component profiles (`Data/HardwareDB/component_profiles.json.gz`) | [buildcores-open-db](https://github.com/buildcores/buildcores-open-db/tree/ef7e601b78875a931a4ad9fa1ccce7000f3e5ecf), revision ef7e601 | ODC-By 1.0 |
| Reference values (`Data/HardwareDB/manufacturer_profiles.json.gz`) | NVIDIA, Kingston, Samsung and Seagate data sheets (links in `Tools/HardwareDB/Surse/manufacturer.json`) | facts, source kept |
| IP to country (`Assets/geo-country-v4.bin`) | [DB-IP Lite](https://db-ip.com) "IP to Country", via [ip-location-db](https://github.com/sapics/ip-location-db); converted to a compact table | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) — "IP Geolocation by DB-IP" |
| Malware control server addresses (optional network alert, downloaded at run time to `Data\net-blocklist-feodo.txt`, not shipped) | [abuse.ch Feodo Tracker](https://feodotracker.abuse.ch/) IP blocklist | [CC0](https://creativecommons.org/publicdomain/zero/1.0/) |
| World map outline (`Services/WorldLand.cs`, Network › Traceroute and DNS maps) | [Natural Earth](https://www.naturalearthdata.com) 1:110m land, via [world-atlas](https://github.com/topojson/world-atlas) (Copyright 2013-2019 Michael Bostock); simplified | Natural Earth: public domain · world-atlas: ISC |
| Country centres for the maps (`Services/NetRouteInfo.cs`) | Computed from the same Natural Earth outlines | Public domain |
| Owner and city of public addresses (optional, only after the user agrees, not shipped) | [ipinfo.io](https://ipinfo.io) free lookup, at run time | ipinfo.io terms of service |
| MAC vendor list (`Assets/oui_database.csv`) | IEEE OUI registry, via the Wireshark `manuf` file | Public IEEE data / Wireshark |
| Coast line of the game test scene (in `Assets/Scene/kotor.pak`) | [ASTER Water Body Dataset V001](https://doi.org/10.5067/ASTER/ASTWBD.001), NASA / METI / AIST, Japan Space Systems, and U.S./Japan ASTER Science Team | free to use and redistribute |
| Stone, rock, roof tiles, plaster, ground, trees and bushes of the game test scene | [Poly Haven](https://polyhaven.com): marble_cliff_03, marble_cliff_05, aerial_rocks_02, medieval_blocks_05, stone_wall, white_plaster_02, damaged_plaster, clay_roof_tiles_02, ceramic_roof_01, rocky_trail, forrest_ground_01, forest_ground_04, stone_pavers; island_tree_01, island_tree_02, pine_tree_01, tree_small_02, jacaranda_tree, searsia_lucida, searsia_burchellii, othonna_cerarioides | CC0 1.0 |
| Cypress trees of the game test scene | [ez-tree](https://github.com/dgreenheck/ez-tree) 1.1.0, Copyright (c) 2024 Daniel Greenheck; bark pictures from Poly Haven and texturecan.com | MIT (bark pictures: CC0) |
| Windows event explanations (`Data/EventDB`) | Written for SMD Win; sources listed in `Data/EventDB/SOURCES.md` | Same as SMD Win |

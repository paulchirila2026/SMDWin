# Hardware profiles — sources and rebuild

The three profile files embedded in SMD Win (`Data/HardwareDB/*_profiles.json.gz`) are built from these sources.
They are kept here because the CPU profiles are derived from an AGPL-3.0 dataset: this folder is their corresponding
source (scripts + input data). SMD Win itself is GPL-3.0; GPL-3.0 §13 allows combining it with AGPL-3.0 material, which
keeps its own terms.

| File | Source | Licence |
|---|---|---|
| `cpu_profiles.json.gz` | Felix Steinke, CPU Specification Dataset, revision c1eb2bf35d30b6bd8ca6940623bf9756a4764776 (`Surse/felixsteinke-*.csv`), data from Intel ARK and AMD | AGPL-3.0 (`Licenses/HardwareDB/CPU-AGPL-3.0.txt`) |
| `component_profiles.json.gz` | BuildCores OpenDB, revision ef7e601b78875a931a4ad9fa1ccce7000f3e5ecf (the later revisions have other terms and are not used) | ODC-By 1.0 (`Licenses/HardwareDB/BuildCores-ODC-By.txt`) |
| `manufacturer_profiles.json.gz` | Technical values from NVIDIA, Kingston, Samsung and Seagate data sheets (URL per profile in `Surse/manufacturer.json`) | facts, with the source kept |

Changes made (20.12.2026): selection of fields, unit conversion, grouping by model, normalised names, conflicting values
left out (`Surse/cpu_conflicts.json`).

Rebuild: `python build.py` (Python 3.10+). `import_opendb.py <archive.zip>` re-imports the BuildCores revision named above
(its JSON is not kept in the repository). Then gzip the three `*_profiles.json` into `Data/HardwareDB/`.
The values are reference data from the makers, not a verdict about a given PC.

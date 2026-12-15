# Blackout City: layout validation

Generated in Play Mode. A layout passes when the player, all seven entry points per lane, the boss route and every open flank have a complete NavMesh path to the generator.

| Difficulty | Seeds | Passed | Fallback | Barricades (avg) | Open flanks | Caches | Attempts (avg / max) | Different layouts |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0.0 | 100 | 100 | 0 | 9.0 | 0 | 4 | 1.5 / 4 | 100 |
| 0.5 | 100 | 100 | 0 | 7.0 | 1 | 3 | 1.3 / 4 | 100 |
| 1.0 | 100 | 100 | 0 | 5.0 | 3 | 2 | 1.2 / 3 | 100 |

Reproducibility: seed 500 twice gives hash 2129285871 and 2129285871 (identical).

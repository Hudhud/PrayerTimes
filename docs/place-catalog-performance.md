# Place lookup measurements

## Browser location

Chromium on Debian x64, with both releases served locally from .NET Release builds. Three fresh browser contexts per release used a fixed location in Aarhus and DevTools throttling at 1.6 Mbps download with 150 ms latency. Cold and warm timings are median milliseconds from selecting “Use my location” to the approximate-place confirmation. Each warm sample repeated the lookup in the same context.

| Measure | Full catalogs | Compact catalog |
| --- | ---: | ---: |
| Catalog fetches | 2 | 1 |
| Cold compressed body bytes | 2,781,490 | 1,493,525 |
| Decoded body bytes | 14,013,580 | 3,656,830 |
| Cold confirmation, median | 14,968 ms | 8,420 ms |
| Warm confirmation, median | 1,370 ms | 598 ms |

The compact response reduced the compressed body by 46%. Warm requests revalidated and reused the cached body. The browser matches its coordinates against all 77,044 named places in source order, using the existing 30 km local and 50 km worldwide limits. Automated checks compare all projection rows to the shipped snapshots and exercise Aarhus, both sides of the Danish–German border, Tokyo, London (Ontario), request failure, search during a pending fetch, and a two-release cache refresh. Browser timing is a loopback lab measurement with throttling.

## Shared code used by native apps

A .NET 10.0.15 Release probe on Debian x64 loaded both shipped snapshots from local files in five fresh processes, restored the saved London ID, ran its first `Search("London")`, then alternated London and Tokyo ten times. The heap delta is from `GC.GetTotalMemory` after forced collections with the directory still alive.

| Measure | Median |
| --- | ---: |
| Directory construction | 1,064 ms (858–1,163 ms) |
| Allocated on the calling thread during construction | 95.2 MiB |
| Live managed heap delta after search | 42.4 MiB |
| Restore a saved worldwide ID after construction | 3.05 ms |
| First search | 42.3 ms |
| Repeated search | 12.6 ms |

The figures cover shared catalog work. Android and iOS release builds on representative hardware still need cold first-frame and usable Today timing, first search and typing latency, retained memory after repeated picker navigation, and offline saved-place restoration. This environment had no native device, Android workload, or iOS toolchain. The native index still builds eagerly pending evidence that deferring it would improve first frame without making first search harder to use.

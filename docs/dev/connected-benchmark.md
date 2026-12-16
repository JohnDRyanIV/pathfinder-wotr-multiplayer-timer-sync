# Connected simulation benchmark

Each cell covers 24 ticks. Rates are simulated polling intervals in Acture. Uncapped uses a one-millisecond poll. The slower local elapsed interval includes the final receipt. Mono process clocks cannot establish simultaneous world time.

Paired measurements are host/client. Wait counts blocked transport time. CPU is process time as a percentage of one logical core. Command delay is measured past its scheduled tick. Traffic counts framed grant and acknowledgment bytes only.

| Poll FPS | Mode | Latency/jitter/stall ms | Step ms | Speed % | Clock gap at equal ticks ms | Wait ms | CPU % | Hit late ms | Heal late ms | Bytes | Run |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 60/60 | off | 0/0/0 | 50 | 97.8 | 0.0 | 1/57 | 5.05/1.24 | 37/12 | 14/23 | 567 | 20261215-193932-743368 |
| 60/60 | on | 0/0/0 | 50 | 98.361 | 0.0 | 0/12 | 2.56/1.23 | 35/13 | 29/6 | 570 | 20261215-194006-564822 |
| 60/60 | pipeline | 0/0/0 | 50 | 98.847 | 0.0 | 0/50 | 3.79/2.55 | 24/23 | 15/15 | 579 | 20261215-194039-923878 |
| 60/30 | off | 0/0/0 | 50 | 97.64 | 0.0 | 16/46 | 1.22/1.24 | 34/15 | 14/26 | 567 | 20261215-194113-333980 |
| 60/30 | on | 0/0/0 | 50 | 97.561 | 0.0 | 48/7 | 2.53/1.22 | 36/56 | 28/32 | 585 | 20261215-194146-621897 |
| 60/30 | pipeline | 0/0/0 | 50 | 97.561 | 0.0 | 32/7 | 3.75/2.52 | 20/53 | 15/32 | 585 | 20261215-194220-006638 |
| 60/15 | off | 0/0/0 | 50 | 99.01 | 0.0 | 1/31 | 2.56/1.24 | 34/77 | 29/73 | 573 | 20261215-194253-833788 |
| 60/15 | on | 0/0/0 | 50 | 99.01 | 0.0 | 0/32 | 1.24/1.24 | 36/80 | 29/72 | 582 | 20261215-194327-391049 |
| 60/15 | pipeline | 0/0/0 | 50 | 98.522 | 0.0 | 1/39 | 2.55/6.4 | 19/54 | 14/50 | 585 | 20261215-194400-585853 |
| 15/60 | off | 0/0/0 | 50 | 95.087 | 0.0 | 0/94 | 2.46/2.52 | 72/21 | 63/13 | 564 | 20261215-194434-341521 |
| 15/60 | on | 0/0/0 | 50 | 95.39 | 0.0 | 0/77 | 4.93/3.76 | 67/16 | 60/10 | 585 | 20261215-194508-130859 |
| 15/60 | pipeline | 0/0/0 | 50 | 98.361 | 0.0 | 16/12 | 2.56/1.23 | 50/27 | 45/22 | 576 | 20261215-194541-756311 |
| 15/15 | off | 0/0/0 | 50 | 95.012 | 0.0 | 0/8 | 3.66/3.64 | 68/73 | 60/65 | 567 | 20261215-194618-397330 |
| 15/15 | on | 0/0/0 | 50 | 94.637 | 0.0 | 0/92 | 2.46/2.44 | 68/78 | 60/70 | 576 | 20261215-194652-772320 |
| 15/15 | pipeline | 0/0/0 | 50 | 98.361 | 0.0 | 0/28 | 1.24/1.23 | 55/65 | 45/54 | 582 | 20261215-194728-294955 |
| uncapped | off | 0/0/0 | 50 | 99.174 | 0.0 | 0/47 | 2.56/1.24 | 23/19 | 13/12 | 564 | 20261215-194803-661986 |
| uncapped | on | 0/0/0 | 50 | 98.928 | 0.0 | 0/6 | 2.56/2.58 | 22/26 | 14/2 | 585 | 20261215-194842-106409 |
| uncapped | pipeline | 0/0/0 | 50 | 98.847 | 0.0 | 0/30 | 1.24/1.24 | 17/14 | 13/9 | 579 | 20261215-194916-529990 |
| 60/60 | off | 70/35/250 | 50 | 92.308 | 0.0 | 341/289 | 3.56/2.38 | 22/33 | 263/273 | 573 | 20261215-194942-833501 |
| 60/60 | on | 70/35/250 | 50 | 93.023 | 0.0 | 327/293 | 1.18/1.16 | 22/37 | 249/263 | 582 | 20261215-195013-651181 |
| 60/60 | pipeline | 70/35/250 | 50 | 92.879 | 0.0 | 357/281 | 3.57/2.4 | 21/25 | 155/266 | 579 | 20261215-195047-678630 |
| 60/30 | off | 70/35/250 | 50 | 93.823 | 0.0 | 374/282 | 2.43/1.17 | 18/41 | 279/284 | 570 | 20261215-195121-842865 |
| 60/30 | on | 70/35/250 | 50 | 93.604 | 0.0 | 372/287 | 2.43/0.0 | 19/44 | 279/287 | 576 | 20261215-195150-226512 |
| 60/30 | pipeline | 70/35/250 | 50 | 92.166 | 0.0 | 372/292 | 2.4/2.38 | 20/50 | 170/291 | 585 | 20261215-195218-495982 |
| 60/15 | off | 70/35/250 | 50 | 91.324 | 0.0 | 451/286 | 2.37/1.14 | 21/77 | 279/288 | 567 | 20261215-195247-177741 |
| 60/15 | on | 70/35/250 | 50 | 91.047 | 0.0 | 434/289 | 2.37/2.35 | 21/79 | 280/291 | 585 | 20261215-195322-284149 |
| 60/15 | pipeline | 70/35/250 | 50 | 93.385 | 0.0 | 405/288 | 1.18/1.17 | 21/65 | 170/289 | 576 | 20261215-195357-085321 |
| 15/60 | off | 70/35/250 | 50 | 93.458 | 0.0 | 226/286 | 4.86/1.17 | 69/28 | 250/257 | 567 | 20261215-195431-273143 |
| 15/60 | on | 70/35/250 | 50 | 93.897 | 0.0 | 280/283 | 1.18/1.17 | 70/24 | 280/283 | 579 | 20261215-195505-235195 |
| 15/60 | pipeline | 70/35/250 | 50 | 92.951 | 0.0 | 342/293 | 2.43/1.16 | 52/22 | 141/264 | 585 | 20261215-195540-063399 |
| 15/15 | off | 70/35/250 | 50 | 91.533 | 0.0 | 390/283 | 1.15/1.14 | 69/73 | 280/285 | 567 | 20261215-195610-065731 |
| 15/15 | on | 70/35/250 | 50 | 90.772 | 0.0 | 388/293 | 1.15/1.13 | 68/83 | 280/295 | 579 | 20261215-195644-952709 |
| 15/15 | pipeline | 70/35/250 | 50 | 93.385 | 0.0 | 436/291 | 2.43/1.17 | 55/50 | 171/291 | 585 | 20261215-195719-220537 |
| uncapped | off | 70/35/250 | 50 | 93.168 | 0.0 | 325/290 | 1.18/1.16 | 22/20 | 249/261 | 552 | 20261215-195753-139715 |
| uncapped | on | 70/35/250 | 50 | 93.458 | 0.0 | 326/287 | 1.18/2.41 | 23/18 | 248/258 | 579 | 20261215-195828-511252 |
| uncapped | pipeline | 70/35/250 | 50 | 93.24 | 0.0 | 327/290 | 6.12/3.57 | 22/19 | 139/260 | 582 | 20261215-195903-297332 |

## Interpretation

December 15, 2026. Matrix 193932-510604, rechecked 195944-320905 from both workers' saved traces. All 36 trials on Release b56b2bac3791 passed all 24 tick comparisons, including ordered buff application and damage at tick two, heal at ten, expiry at six and area service. Equal tick numbers are aligned boundaries. These data cannot measure the peak simultaneous difference between live PCs.

Off uses the original worker grant and receipt. On also requires completion of local actions, dependent timers and peer commit. Pipeline publishes the host's sealed grant while executing it locally. Only transmission runs on a background thread. Both peers still need the previous digest. Local catch-up uses at most three due steps per simulated poll, anchored to elapsed time. Each window contains eight predeclared steps. Input arriving during a sealed window would have to wait or force an earlier boundary. The measurements omit player think time and do not justify buffering a human action for 400 ms.

With no injected faults, pipeline ran at 97.6 to 98.8% across polling rates. With 70 ms one-way delay, 35 ms jitter and a 250 ms client stall all three modes fell below 95% over this 1200 ms interval. The final receipt alone can consume more than the 63 ms margin. A client heal could be over a quarter second late despite a clean digest. The optimization helps some slow-polling cases and does not consistently win. One run per cell on a shared PC, with concurrent Unity work in some intervals. Treat small differences as noise.

See [native frame measurements](exploration-benchmark.md) before drawing conclusions about rendering.

## Acknowledgment frequency

Same 60/15 simulated polling, pipeline, 50 ms steps, 70/35/250 profile. The harness validates contiguous grants and identical digests at each selected width. The client heal was scheduled at 500 ms.

| Steps per acknowledgment | Committed duration ms | Speed % | Bytes | Client heal ms | Run |
|---|---|---|---|---|---|
| 1 | 50 | 28.60 | 4505 | 1863 | 200816-675355 |
| 4 | 200 | 78.02 | 1133 | 808 | 200857-440709 |
| 8 | 400 | 93.39 | 576 | 789 | 195357-085321 |
| 12 | 600 | 95.54 | 402 | 619 | 200934-342338 |

This sweep motivates adapting the grant to observed receipt time and the next known mechanical boundary. It does not establish an automatically tuned policy. Bigger windows also change the number and timing of jitter draws. Predeclared commands can hide the wait for a new input. Allow overlap during stable idle service only, close before interactions and keep the digest release mandatory. If required latency exceeds safe lookahead, slow both peers. Do not discard overdue work.

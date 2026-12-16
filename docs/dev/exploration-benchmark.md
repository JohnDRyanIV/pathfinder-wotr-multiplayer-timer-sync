# Exploration throughput and event coverage

December 15, 2026. Disposable headless players on one PC, frozen mod b56b2bac3791. This is an instrumented experiment. Keep live exploration on its current clock.

## Why the old trial was slow

In Blackwater, 60 frames at 15 FPS consumed four seconds but advanced 2400 ms. Unity reported roughly 66.7 ms unscaled and 40 ms scaled per frame. The second cap in TimeController.Tick is scale/12 at ordinary speed. Millisecond conversion also matters. The 60 FPS peer took 238 steps of 17 ms in about 3967 ms. Even the 60/30 pair separated by 118 ms.

The bounded prototype can admit one 33 ms step per update. At 15 FPS the theoretical ceiling is 49.5% even with instantaneous grants. It also closes every eight steps and waits for both peers. At 60/15 its 120 steps took 9366 ms. The slow peer received 137 updates for 120 positive steps. More bandwidth alone cannot remove this ceiling.

The paced trial grants pairs of steps, up to four beyond the last shared prefix. It advances one 76 or 77 ms step per eligible frame on a cumulative 13 Hz schedule, truncating the last step of the short test to hit 3960 ms. This leaves recovery capacity above 13 FPS. There is no free advancement on a missing grant. No repeated Game.Tick, Unity timestep change, direct GameTime write or manual firing of game effects. One frame can still run controllers at zero delta. At 60/15 the same area received 254 and 62 calls, respectively, of which 52 each consumed time. More active areas require separate testing.

## Short native trials

Run unity-261215195226. Each row reports host/client. Rates are Unity targets. Speed uses the smaller game interval divided by the longer local wall interval including final acknowledgment. Grant wait counts time past due with no credit, which can be recovered within the window. The sentinel reads pair state at the first step at or past one second. Negative lateness is possible on the original clock. CPU is process time as a percentage of one logical core. IPC is only marker payload on local disk. See the [connected measurements](connected-benchmark.md) for TCP and actual commands. Other workers shared the PC for portions of these runs.

Each series used successive windows in the same load. Differences from raw windows carry into subsequent ones. Buff calls count observed TickBuff, OnAttach and OnRemove entries. Missing/extra counts compare event multisets by identity across each local interval. They can reflect different initial phases and sampling edges. They cannot establish permanent losses. Only the first paced window matched buff order among the six paced samples. Both of the two continuously active areas received equal positive service in every paced and bounded sample. Equal elapsed **increments** cannot repair a pre-existing clock or deadline difference.

| FPS | Mode | Speed % | Game ms | Wall ms | Grant wait ms | Sentinel delay ms | CPU % | IPC bytes | Buff calls | Missing/extra | Areas with unequal positive counts | Max area gap ms |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 60/15 | paced | 93.62 | 3960/3960 | 4230/4129 | 787/0 | 46/129 | 68.32/25.72 | 150 | 1/1 | 0/0 | 0 | 0.0 |
| 60/15 | raw | 60.0 | 4046/2400 | 3967/4000 | -/- | -17/666 | 74.04/17.95 | 0 | 66/65 | 1/0 | 2 | 1567.088 |
| 60/15 | bounded | 42.28 | 3960/3960 | 9366/9254 | 6845/990 | 1164/1396 | 53.04/24.81 | 99 | 65/8 | 58/1 | 0 | 0.0 |
| 15/60 | paced | 93.64 | 3960/3960 | 4065/4229 | 0/802 | 130/46 | 18.82/59.85 | 150 | 1/59 | 0/58 | 0 | 0.0 |
| 15/60 | raw | 60.0 | 2400/4046 | 4000/3967 | -/- | 666/-17 | 19.12/49.61 | 0 | 59/65 | 1/7 | 2 | 1567.238 |
| 15/60 | bounded | 47.92 | 3960/3960 | 8065/8264 | 0/5805 | 1130/980 | 28.08/57.48 | 99 | 57/7 | 50/0 | 0 | 0.0 |
| 15/15 | paced | 95.86 | 3960/3960 | 4131/4130 | 0/0 | 130/130 | 21.18/29.88 | 150 | 1/9 | 0/8 | 0 | 0.0 |
| 15/15 | raw | 59.99 | 2400/2400 | 4001/4000 | -/- | 667/666 | 16.0/19.9 | 0 | 65/65 | 0/0 | 0 | 0.0 |
| 15/15 | bounded | 43.37 | 3960/3960 | 9130/9130 | 995/990 | 1397/1397 | 25.66/29.77 | 99 | 1/1 | 0/0 | 0 | 0.0 |
| 60/30 | paced | 97.42 | 3960/3960 | 4065/4031 | 17/0 | 31/64 | 47.26/39.15 | 150 | 66/66 | 0/0 | 0 | 0.0 |
| 60/30 | raw | 99.0 | 4046/3928 | 3967/3968 | -/- | -17/33 | 73.64/32.66 | 0 | 65/65 | 0/0 | 2 | 0.645 |
| 60/30 | bounded | 86.12 | 3960/3960 | 4598/4564 | 2274/454 | 114/197 | 56.39/42.09 | 99 | 1/1 | 0/0 | 0 | 0.0 |
| 60/60 | paced | 99.05 | 3960/3960 | 3997/3998 | 0/0 | 30/31 | 75.83/55.1 | 150 | 66/66 | 0/0 | 0 | 0.0 |
| 60/60 | raw | 101.99 | 4046/4046 | 3967/3967 | -/- | -17/-17 | 64.18/61.83 | 0 | 65/65 | 0/0 | 0 | 0.082 |
| 60/60 | bounded | 99.07 | 3960/3960 | 3983/3997 | 0/32 | 48/47 | 66.68/70.35 | 99 | 8/1 | 7/0 | 0 | 0.0 |
| uncapped | paced | 99.72 | 3960/3960 | 3971/3970 | 0/0 | 4/4 | 182.17/179.07 | 150 | 59/66 | 0/7 | 0 | 0.0 |
| uncapped | raw | 95.41 | 3781/3959 | 3962/3963 | -/- | 4/8 | 174.68/211.34 | 0 | 65/65 | 0/0 | 2 | 178.816 |
| uncapped | bounded | 99.75 | 3960/3960 | 3969/3970 | 0/0 | 28/26 | 209.83/244.79 | 99 | 1/1 | 0/0 | 0 | 0.0 |

## Sustained service

Run unity-261215195521 repeated the experiment with 156 positive steps over twelve seconds, on a fresh Blackwater load without intervening raw trials. The 95% throughput target held at every rate, including the final receipt. Both areas received the same positive counts and duration. The first local clock origins differed by 23 ms. One removal appeared only in the host sample. The other five windows matched attach/remove order and event multisets, but TickBuff ordering differed in every window. In the first window, 50 host calls at 5230 ms split into 19 at 5153 ms and 31 at 5230 ms on the client. A 23 ms offset could straddle a deadline. The experiment cannot attribute all differences to that offset.

| FPS | Mode | Speed % | Game ms | Wall ms | Grant wait ms | Sentinel delay ms | CPU % | IPC bytes | Buff calls | Missing/extra | Areas with unequal positive counts | Max area gap ms |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 60/15 | sustained | 97.98 | 12000/12000 | 12247/12174 | 1640/0 | 29/128 | 58.3/21.3 | 549 | 133/132 | 1/0 | 0 | 0.0 |
| 15/60 | sustained | 97.58 | 12000/12000 | 12130/12297 | 0/2272 | 129/47 | 29.37/66.58 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| 15/15 | sustained | 98.38 | 12000/12000 | 12197/12196 | 0/0 | 130/130 | 27.29/28.95 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| 60/30 | sustained | 99.05 | 12000/12000 | 12115/12097 | 0/0 | 30/64 | 53.78/42.49 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| 60/60 | sustained | 99.61 | 12000/12000 | 12031/12047 | 0/0 | 29/30 | 70.26/60.44 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| uncapped | sustained | 99.86 | 12000/12000 | 12013/12017 | 0/0 | 6/5 | 209.53/205.43 | 549 | 132/132 | 0/0 | 0 | 0.0 |

## Hold exploration through load

Unity-261215200505 repeated the same six sustained windows with a single change to the clock experiment. Before the host starts the session, both disposable clients arm a zero exploration delta while loading and between samples. The test never jumps the game clock. This removed the start gap in every window. Per peer there were 792 observed buff callbacks across six windows, matching by kind, instance, order and relative game time, including attachments and removals. Both areas had equal aggregate service in all six windows. This is the strongest result for stable idle exploration with two active effects. It does not validate combat movement, general load scripts or WAN throughput. The local tests have no interactive rendering or human input.

| FPS | Mode | Speed % | Game ms | Wall ms | Grant wait ms | Sentinel delay ms | CPU % | IPC bytes | Buff calls | Missing/extra | Areas with unequal positive counts | Max area gap ms |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 60/15 | sustained | 98.18 | 12000/12000 | 12222/12133 | 1431/0 | 37/66 | 52.67/30.39 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| 15/60 | sustained | 98.09 | 12000/12000 | 12067/12234 | 0/2229 | 66/50 | 26.28/68.46 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| 15/15 | sustained | 98.9 | 12000/12000 | 12134/12133 | 0/0 | 67/66 | 27.3/24.46 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| 60/30 | sustained | 99.3 | 12000/12000 | 12084/12067 | 0/0 | 16/33 | 65.17/51.66 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| 60/60 | sustained | 99.72 | 12000/12000 | 12034/12034 | 0/0 | 16/16 | 72.97/61.8 | 549 | 132/132 | 0/0 | 0 | 0.0 |
| uncapped | sustained | 99.93 | 12000/12000 | 12006/12009 | 0/0 | 6/3 | 223.97/194.9 | 549 | 132/132 | 0/0 | 0 | 0.0 |

Use the load gate only in the disposable sustained test. It stays installed across the six windows, releases on cleanup and has a five-minute timeout. A load that requires positive game delta could block. The experiment does not prevent presentation, visibility or area rotation on frames with zero delta. The 300 second limit is a fail-safe, not part of a proposed network protocol.

## Engine callback probe

Acture effects-195943-671834 passed 24 cases. An isolated Sirocco instance exercised the installed HandleTimeChanged with 78 different starting indices of the 13 Hz schedule, checking each step over two six-second rounds. The test intercepted the blueprint dispatch to count calls. A fixed 75 or 80 ms interval is not interchangeable with that schedule. Neither total game time nor this isolated test establishes equal service when Unity rotates multiple areas.

## Four active effects, three pre-existing ring spiders

Midnight Fane. Same copied save and load gate, 250 ms client stall at midpoint in each window. On unity-261215201111, matching game time and equal buff counts masked 306 and 615 ms per-area gaps. First positive service order differed by the fourth step of the first window. The second window also differed in relative buff service timing. The gated verifier rejected the trial.

| FPS | Mode | Speed % | Game ms | Wall ms | Grant wait ms | Sentinel delay ms | CPU % | IPC bytes | Buff calls | Missing/extra | Areas with unequal positive counts | Max area gap ms |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 60/15 | sustained | 97.79 | 12000/12000 | 12271/12190 | 1611/0 | 33/66 | 85.18/35.24 | 549 | 266/266 | 0/0 | 3 | 306.0 |
| 15/60 | sustained | 98.18 | 12000/12000 | 12067/12222 | 0/1802 | 66/50 | 27.58/63.41 | 549 | 301/301 | 0/0 | 4 | 615.0 |

Unity-261215201741 added an opt-in prefix on AreaEffectsController.Tick to suspend pool rotation while exploration was held. Both players now agreed on every observed positive service tuple (time, ID, delta), each buff event and its relative timing, including across the injected stall. The area pool still consumed only a fraction of wall time on each effect. For example 29FEFA consumed 3461 ms in the first twelve game seconds. Do not multiply its elapsed time to compensate. The unmodified pool deliberately spreads work over frames.

| FPS | Mode | Speed % | Game ms | Wall ms | Grant wait ms | Sentinel delay ms | CPU % | IPC bytes | Buff calls | Missing/extra | Areas with unequal positive counts | Max area gap ms |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 60/15 | sustained | 97.66 | 12000/12000 | 12288/12191 | 2208/0 | 37/66 | 72.86/28.96 | 549 | 363/363 | 0/0 | 0 | 0.0 |
| 15/60 | sustained | 98.18 | 12000/12000 | 12068/12222 | 0/1787 | 66/49 | 29.77/55.23 | 549 | 301/301 | 0/0 | 0 | 0.0 |

**Initialization caveat.** The first measured window now included 52 attachments and 50 removals instead of 2 and 3. Both players agreed, but some first-time membership work was delayed until the first positive step. This is a reason to test a distinct initialization phase and to keep this change out of live play.

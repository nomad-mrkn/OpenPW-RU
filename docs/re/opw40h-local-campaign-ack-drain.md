# P01 local campaign ACK drain

OpenPW-RU base `291483e0467b255728a18250046d5d881aed862d`, OpenRA base
`c544bb8307000ad8d9c5e4ae5647cba2297ab933`. The tick 1512 trace on the
tick 1506 Russian content resolved the timing fault to the server connection.
`OnConnectionPacket` posts the incoming packet to the server event queue.
`ReceiveOrders` handles that event on the server thread and enqueues the ACK
on the connection. The writer can already be in its next 100 ms read poll.
Five ACKs were queued within 0.154 ms of the preceding client send and
waited 99.458–100.947 ms for a socket write. Four were released by a client
send and one by the poll timeout.

The scope assumes that a campaign uses the existing
`MapVisibility.MissionSelector` flag, which the engine also uses to identify
mission maps in `Player`. The send-queue wait requires that flag, a local
server and `GameStarted`. A nonblocking read check precedes a send-queue wait
with a 1 ms timeout. A queue insertion wakes the existing writer, which
drains the FIFO with zero timeout after taking the first packet. This keeps
one socket writer and the existing read, ping, send and disconnect sequence.
The server still creates the same ACK and projects it to the same frame.
Local skirmish, other local maps and multiplayer retain their read poll.

## Focused verification

`tools/tests/LocalCampaignAckDrain` references the production
`OpenRA.Game.dll`. It uses loopback TCP and the actual server order handler
and connection writer. After a client packet reaches the server event queue,
the client stays silent while the server queues two ACKs between two immediate
orders. The test checks framing, FIFO order, ACK count, projected frames and
the forwarded multiplayer packets. The 50 ms bound distinguishes prompt
queue wakeup from the baseline read poll. The same executable failed with the
tick 1509 baseline engine at 93.878 ms and passed with the built and packaged
engines at 0.287 and 0.236 ms respectively.

Build the fixture from the fork root with the pinned .NET 10 SDK and run it
with the engine assembly in its output directory. Set `EngineBin` to the
directory containing the engine under test.

```powershell
dotnet build tools/tests/LocalCampaignAckDrain/LocalCampaignAckDrain.csproj -c Release --artifacts-path .runtime/opw40h-local-ack-drain-1513/fixture
dotnet .runtime/opw40h-local-ack-drain-1513/fixture/bin/LocalCampaignAckDrain/release/LocalCampaignAckDrain.dll
```

Git Bash engine setup, Windows engine setup and Windows portable packaging
each applied or detected the same source patch. The patch is applied on
engine setup even when the existing engine version matches the archive pin.

The existing marker probe passed its geometry and retirement assertions.
OpenRA's six `OrderTest` cases passed, including queued and unqueued order
serialization. The building-unlock pytest fixture passed all seven legs.
The local P01 save restored its construction site and palette. The hosted
save preserved the ineligible recorded build, and both recorded replays
finished in sync. The skirmish and hosted cases exercised order authority
and eligibility. Ruff passed for the focused pytest file.

## P01 timing

The no-grab run used a lane-local copy of the tick 1506 content, the
diagnostic mod retained by tick 1512 and the changed engine with its timing probe.
The engine trace correlated 54 consecutive order frames 52–105 with ACKs
53–106, with zero failed readiness checks. Queue-to-completed-write delays
were 0.029–0.143 ms (median 0.055 ms). The marker trace recorded every age
0–161, with the final draw at age 160 and the first absent draw at age 161.
The application exited normally with zero exceptions and zero desktop grabs.

| First draw to retirement draw | Milliseconds |
| --- | ---: |
| Stock pin | 5,683.000 |
| Tick 1512 baseline | 5,937.470 |
| Changed engine | 5,756.828 |

The changed engine improved the observed retirement by 180.642 ms.
The remaining 73.828 ms exceeds the stock pin. The run used a 36 ms
scheduled logic timestep. The paired Windows release timing check remains
open. The lane receipt and trace are under
`.runtime/opw40h-local-ack-drain-1513/`.

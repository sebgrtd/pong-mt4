# MMPong

MMPong is a custom UDP multiplayer Pong implementation for the Glassworks MMP(O)(R)G project.
It is a four-sided Pong: one team controls each side of the screen.

## How to run

1. Open `Assets/Scenes/MMPong.unity`.
2. Press Play.
3. In one instance, click `Host`.
4. In other instances or builds, enter the host IP and click `Join`.
5. Pick `Left`, `Right`, `Top`, or `Bottom`.
6. In the lobby, press `Start` when players are ready.
7. Left/Right move with `Z`, `W`, `Up Arrow`, `S`, or `Down Arrow`.
8. Top/Bottom move with `A`, `Q`, `Left Arrow`, `D`, or `Right Arrow`.
9. Press `Space` to claim a spawned bonus.
10. At game over, the end screen shows winner, scores, duration, paddle hits, and bonus claims; press `Restart` to return to the lobby.

Several players can choose the same side. The server aggregates their directions, so two same-side players pressing the same direction move that paddle faster than one player.

## Network shape

- The transport is native UDP through `System.Net.Sockets.UdpClient`.
- Unity Netcode, WebSockets, Photon, Mirror, and Asset Store networking packages are not used.
- The server is authoritative: clients only send input, and the server broadcasts snapshots.
- Bonus objects spawn on the server and are sent in snapshots.
- Bonus claims are first-writer-wins on the server. Once a claim succeeds, the bonus is removed and later duplicate claims fail.
- Clients destroy local bonus GameObjects when a bonus disappears from the server snapshot, so visual objects do not accumulate.
- Game phase is authoritative on the server: `Lobby`, `Playing`, then `GameOver`.
- Messages are UTF-8 text packets beginning with `MMPONG1`.

Main packet types:

- `MMPONG1|JOIN|name|side`
- `MMPONG1|WELCOME|playerId|tick|state`
- `MMPONG1|INPUT|playerId|seq|direction`
- `MMPONG1|CLAIM|playerId|seq|bonusId`
- `MMPONG1|START|playerId`
- `MMPONG1|RESTART|playerId`
- `MMPONG1|SNAPSHOT|tick|ball|paddles|scores|players`
- `MMPONG1|PING`, `PONG`, `LEAVE`, `ERROR`

## Code map

- `MMPongProtocol.cs`: message serialization and parsing.
- `MMPongSimulation.cs`: authoritative game state, scoring, paddle aggregation, and stale input handling.
- `MMPongNetwork.cs`: UDP peer, server, and client.
- `MMPongApp.cs`: Unity UI, input capture, and visual rendering.
- `MMPongRuntimeBootstrap.cs`: creates the game object when the scene starts.

# Running a TeamBonk server

Room codes only work while **Steam only** in the game's Settings is off, for the host and for the guests.

You only need a server for **room codes**, when invite codes do not work on your connections. Players on the same network find each other without one, and a host whose
UDP port 27015 is forwarded can be joined by IP address.

The server hands out room codes, helps two players behind routers open a direct link, and passes their traffic along when
no direct link is possible. It never runs the game and stores nothing. It uses one UDP port, 27100 by default.

## Start it

From the server download, with the [.NET 8 runtime](https://dotnet.microsoft.com/download/dotnet/8.0) installed:

```
dotnet TeamBonk.Server.dll            # port 27100
dotnet TeamBonk.Server.dll 30000      # another port
```

With the .NET 8 SDK or later, from the source code:

```
dotnet run --project src/server -c Release
```

Or with Docker, from the source code:

```
docker build -t teambonk-server .
docker run -d --restart unless-stopped -p 27100:27100/udp teambonk-server
```

The `PORT` environment variable also sets the port. Open that **UDP** port in the machine's firewall and at your hosting
provider. A provider or proxy that only carries HTTP will not work.

## Use it

The host sets this in `BepInEx/config/TeamBonk.cfg`:

```
[Network]
ServerAddress = your.server.address
ServerPort = 27100
```

The lobby then shows a room code. The invite copied from the lobby also contains the server's address, so guests who paste
it have nothing to set up. Guests who type only the code need the same `ServerAddress`.

## What it costs

A direct link uses almost none of the server's bandwidth. A relayed session carries the host's whole stream, so plan for
the bandwidth of every guest twice: once in, once out. The server logs its open rooms and relayed megabytes every ten minutes.

## Security

- Traffic is **not encrypted**. Anyone on the network path can read or change it.
- A room code is the only thing needed to join, so share it only with people you want in the game.
- When a direct link is attempted, host and guest learn each other's IP address. A guest who sets `RelayOnly = true` hides
  theirs from the host.

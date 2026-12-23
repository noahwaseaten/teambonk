# Contributing

Bug reports and pull requests are welcome.

## Reporting a bug

Open an [issue](https://github.com/noahwaseaten/teambonk/issues) with:

- your TeamBonk version (bottom right in the main menu)
- how many of you were playing, and whether you were the host
- what you expected and what happened
- `BepInEx\LogOutput.log` from the host and from whoever saw the bug

Logs can contain IP addresses, invite codes and player names. Take them out before you post one.

## Building

You need the .NET 8 SDK and a Megabonk folder with BepInEx in it that you've started once.

```powershell
dotnet build src/plugin -p:MegabonkPath="C:\path\to\Megabonk" -p:CI=true
dotnet test tests/TeamBonk.Tests
```

Without `-p:CI=true` a debug build copies itself into that game folder. The tests don't need the game.
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) is the place to start reading.

## Pull requests

1. Fork the repo and branch off `main`.
2. Keep each PR to one change and explain what it fixes or adds.
3. Say how you checked it: in the game, with how many players, as host or guest.
4. Open the PR against `main`.

A few things to know first:

- The host decides. A guest's game asks, and shows what the host answers.
- Any change to a message in `src/common/Messages` needs a higher `Protocol.Version`, or two versions will misread each other.
- Every patch has to leave single player alone.
- Never write to someone's save or upload to the leaderboards from a co-op run.
- Don't commit anything from the game: no DLLs, no assets, no decompiled code.

Don't bump the version, I do that when I make a release.

By opening a pull request you agree that your change is released under [GPL-2.0](LICENSE).

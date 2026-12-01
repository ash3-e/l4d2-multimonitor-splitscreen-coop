# Contributing

Participation in this project is covered by the [Code of Conduct](CODE_OF_CONDUCT.md).

## Setup

You need Windows 10/11, Left 4 Dead 2 on Steam and nothing else: the launcher is plain C# 5 built with the `csc.exe` that ships with Windows.

```powershell
git clone https://github.com/ash3-e/l4d2-multimonitor-splitscreen-coop.git
cd l4d2-multimonitor-splitscreen-coop
.\build.ps1 -NoDesktopCopy      # builds "L4D2 Co-Op Mod.exe" next to the script
```

The first build creates `splitscreen.ini` from `splitscreen.example.ini`. Your `splitscreen.ini`, `launcher.log`, `backup\` and the built exe are git-ignored.

## Before you open a pull request

- `.\build.ps1 -NoDesktopCopy` builds without warnings you introduced.
- You played a session when the change touches the session, picker, controller, display or audio code, and say in the PR which campaign you used and whether both players joined. There is no automated test for the game itself; CI only builds and checks scripts and for private-looking data.
- You walked the relevant part of [TESTING.md](TESTING.md) and updated [docs/test-log.md](docs/test-log.md) if you verified something new.
- Behaviour or setting changes are reflected in `README.md`, `docs/` and `CHANGELOG.md`. New settings go into `splitscreen.example.ini` with an explanation — [docs/configuration.md](docs/configuration.md) is generated from those comments.
- **No private data** in the diff: logs, LAN addresses, Steam account ids, MAC addresses, personal paths, passwords. CI fails on some of these, but it can't catch everything.

## Ground rules that save time

- **Don't edit `left4dead2\cfg\config.cfg`.** The game's real config is the Steam Cloud copy under `Steam\userdata\<account id>\550\remote\cfg\`. Editing the game-folder one has no effect.
- **Game-file edits must be same-length byte patches** inside the VPKs and must be restored on exit (see [session changes](docs/session-changes.md)).
- **Send server commands as `cmd1`, but never poll with it.** `cmd1` releases held keys.
- **Multi-statement VScript goes in a `.nut` file**, not in a console `script` line (the console splits on `;`).
- **Leave the gyro group of the Steam Input layout alone** unless you have tested it by hand with a real controller; it is a copy of the official one for a reason (see [controller](docs/controller.md)).
- Keep the launcher dependency-free: no NuGet packages, nothing beyond the .NET Framework 4 that Windows ships.

## Commit style

Short imperative subject ("Add survivor picker step"), a body that says *why* when it isn't obvious.

## Reporting bugs

Use the issue templates. Read `launcher.log` before attaching it; see [SECURITY.md](SECURITY.md) for what it can contain.

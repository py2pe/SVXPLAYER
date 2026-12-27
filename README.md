# SVXPLAYER BY PY2PE-Junior

Windows MP3/WAV audio player and scheduler for SvxReflector V2. Separate from SVXCONECT; no microphone, sound card or virtual cable is needed for transmission.

[Português](README.pt-BR.md) · [Releases](https://github.com/py2pe/SVXPLAYER/releases) · [Issues](https://github.com/py2pe/SVXPLAYER/issues)

## Install on a clean Windows PC

1. Use Windows 10/11 x64.
2. Download the Windows x64 ZIP from Releases, check its SHA-256 against the checksum file, and extract it to a folder such as `C:\SVXPLAYER`.
3. Run `SVXPLAYER.exe` from the extracted folder. No .NET SDK or runtime installation is required for this self-contained build. Keep the license notices alongside the executable.
4. The binary is unsigned; verify the publisher/repository and checksum before running it. No administrator privileges are needed.

## Configure and use

Enter the IPv4 address or DNS hostname, TCP/UDP port (usually 5300), authorized callsign, AUTH_KEY and default talkgroup. Use a distinct authorized callsign if running SVXCONECT simultaneously. Click CONNECT; enable automatic connection if desired.

Select a local MP3 or WAV, choose the TG and click TRANSMITIR AGORA (transmit now). PARAR stops transmission. Adjust pre-key (500 ms), post-key (250 ms) and gain (100% default). Use audio you are authorized to transmit, and follow your network's rules.

To schedule: select the audio file, date, time, recurrence (once/daily), TG and ADICIONAR AGENDAMENTO. Enable/disable individual entries, remove them, or run a selected entry manually. Keep the app open and Windows awake. Times are local to Windows. Jobs within 90 seconds of their target can run; missed jobs outside that window are not replayed. Transmissions never overlap locally; scheduled attempts are recorded before sending to avoid duplicates, and are not automatically retried after failure. Manual disconnect pauses automatic scheduling/reconnection until manual connection.

Settings and schedules live in `%LOCALAPPDATA%\SVXPLAYER_BY_PY2PE-Junior\settings.json`. AUTH_KEY is protected by Windows DPAPI for the current user. Audio files are referenced, not copied; moving them requires updating the schedule. Uninstall by closing the program and removing the extracted application folder; optionally remove the separate settings folder to erase local configuration.

## Build from source

Install the [.NET 8 SDK x64](https://dotnet.microsoft.com/download/dotnet/8.0) and Git. From Command Prompt:

```bat
git clone https://github.com/py2pe/SVXPLAYER.git
cd SVXPLAYER
BUILD_WINDOWS.bat
```

Output: `bin\Release\net8.0-windows\win-x64\publish\SVXPLAYER.exe`. The build produces a self-contained single-file binary. Releases package the binary together with license/notice files. For local debugging use `RUN_DEBUG_WINDOWS.bat`. Run `SVXPLAYER.exe --self-test` from PowerShell with Start-Process -Wait -PassThru to inspect its exit code.

## Compatibility and validation

SvxReflector V2 classic, CALLSIGN + AUTH_KEY, Opus 16 kHz mono, control via TCP and audio via UDP. No X.509/V3, IPv6, Windows service, or automatic replay of missed schedules. The app does not confirm reception by RF nodes. Windows CI builds, extracts and runs a self-test without a live reflector. See [manual test checklist](docs/TESTING.md). Interface is in Portuguese.

## License

Project code: GPL-3.0-or-later ([LICENSE](LICENSE)). See [third-party notices](THIRD_PARTY_NOTICES.md). No audio recordings, keys or production config are included. Not affiliated with the SvxLink project.

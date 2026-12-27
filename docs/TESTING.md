# Validation / Homologação

## Automated clean Windows runner
- Restore dependencies and publish Windows x64 self-contained.
- Package binary and legal notices; extract into a different empty folder.
- Run the published executable with --self-test; fail on nonzero exit. Verifies schedule boundaries, duplicate prevention, wire framing, Opus encoding/decoding, WAV decoding and DPAPI. No network or audio hardware used.

## Manual clean PC and real reflector
Use an authorized test callsign and TG, not a production TG. On a Windows 10/11 x64 machine without .NET SDK/runtime installed:
1. Download the release, verify SHA-256, extract and launch the EXE.
2. Configure with test credentials, connect and check TCP/auth/OPUS logs.
3. Transmit a short authorized spoken WAV and MP3, listen from a second client, confirm first/last syllables and correct TG.
4. Stop during playback and confirm the remote transmission releases.
5. Schedule one-time and daily events, test persistence after closing/reopening, no replay of old events, and no duplicate daily run.
6. Test two simultaneous schedules, manual disconnect pause, reconnect, and a lost network during playback.
7. Verify the original SVXCONECT configuration has not changed.

Record Windows version, SVXPLAYER version, reflector version, results and log excerpts with personal data and keys removed. Do not mark live interoperability as validated until this checklist passes.

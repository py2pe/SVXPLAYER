// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (c) 2026 PY2PE-Junior
using Concentus;
using Concentus.Enums;
using NAudio.Wave;
using SVXPlayer.Protocol;
using System.Security.Cryptography;

namespace SVXPlayer;

internal static class SelfTest
{
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }

    public static int Run()
    {
        var file = Path.Combine(Path.GetTempPath(), "svxplayer-test-" + Guid.NewGuid() + ".wav");
        try
        {
            var day = new DateTime(2026, 1, 1, 12, 0, 0);
            var item = new ScheduleItem { ScheduledAt = day, Recurrence = ScheduleRecurrence.Once };
            Check(!ScheduleRules.IsDue(item, day.AddSeconds(-1)), "Early schedule");
            Check(ScheduleRules.IsDue(item, day), "Due schedule");
            Check(!ScheduleRules.IsDue(item, day.AddSeconds(91)), "Expired schedule");
            item.Enabled = false;
            Check(!ScheduleRules.IsDue(item, day), "Disabled schedule");
            item.Enabled = true;
            item.Recurrence = ScheduleRecurrence.Daily;
            item.LastRunDate = day.ToString("yyyy-MM-dd");
            Check(!ScheduleRules.IsDue(item, day), "Duplicate daily schedule");
            Check(ScheduleRules.IsDue(item, day.AddDays(1)), "Daily recurrence");
            Check(!ScheduleRules.IsDue(item, day.AddDays(-1)), "Daily start date");
            var packet = SvxWire.TcpMessage(106, s => SvxWire.WriteUInt32(s, 2831));
            Check(Convert.ToHexString(packet) == "00000006006A00000B0F", "TCP TG framing");
            var udp = SvxWire.UdpMessage(101, 2, 3, s => SvxWire.WriteByteVector(s, new byte[]{1,2}));
            Check(Convert.ToHexString(udp) == "00650002000300020102", "UDP audio framing");
            using var encoder = OpusCodecFactory.CreateEncoder(16000, 1, OpusApplication.OPUS_APPLICATION_AUDIO);
            using var decoder = OpusCodecFactory.CreateDecoder(16000, 1);
            var encoded = new byte[4000];
            var pcm = new short[320];
            int n = encoder.Encode(pcm, 320, encoded, encoded.Length);
            Check(n > 0 && decoder.Decode(encoded.AsSpan(0,n), pcm, 320, false) == 320, "Opus roundtrip");
            using (var writer = new WaveFileWriter(file, new WaveFormat(16000, 16, 1)))
                writer.Write(new byte[640], 0, 640);
            using (var reader = new AudioFileReader(file))
                Check(reader.Read(new float[320], 0, 320) == 320, "WAV decode");
            byte[] clear = new byte[]{1,2,3};
            byte[] protectedBytes = ProtectedData.Protect(clear, null, DataProtectionScope.CurrentUser);
            Check(ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.CurrentUser).SequenceEqual(clear), "DPAPI");
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "SVXPLAYER-self-test-error.txt"), ex.ToString());
            return 1;
        }
        finally { if (File.Exists(file)) File.Delete(file); }
    }
}

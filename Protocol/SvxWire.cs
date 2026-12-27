// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (c) 2026 PY2PE-Junior
using System.Buffers.Binary;
using System.Text;

namespace SVXPlayer.Protocol;

internal static class SvxWire
{
    public static void WriteUInt16(Stream s, ushort value)
    {
        Span<byte> b = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(b, value);
        s.Write(b);
    }

    public static void WriteUInt32(Stream s, uint value)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, value);
        s.Write(b);
    }

    public static void WriteString(Stream s, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
        if (bytes.Length > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), "String too long for SvxReflector V2 protocol.");
        WriteUInt16(s, (ushort)bytes.Length);
        s.Write(bytes, 0, bytes.Length);
    }

    public static void WriteByteVector(Stream s, ReadOnlySpan<byte> value)
    {
        if (value.Length > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), "Vector too long for SvxReflector V2 protocol.");
        WriteUInt16(s, (ushort)value.Length);
        s.Write(value);
    }

    public static byte[] TcpMessage(ushort type, Action<MemoryStream>? bodyWriter = null)
    {
        using var payload = new MemoryStream();
        WriteUInt16(payload, type);
        bodyWriter?.Invoke(payload);

        byte[] p = payload.ToArray();
        byte[] framed = new byte[p.Length + 4];
        BinaryPrimitives.WriteUInt32BigEndian(framed.AsSpan(0, 4), (uint)p.Length);
        Buffer.BlockCopy(p, 0, framed, 4, p.Length);
        return framed;
    }

    public static byte[] UdpMessage(ushort type, ushort clientId, ushort sequence, Action<MemoryStream>? bodyWriter = null)
    {
        using var packet = new MemoryStream();
        WriteUInt16(packet, type);
        WriteUInt16(packet, clientId);
        WriteUInt16(packet, sequence);
        bodyWriter?.Invoke(packet);
        return packet.ToArray();
    }
}

internal ref struct SvxReader
{
    private readonly ReadOnlySpan<byte> _data;
    private int _offset;

    public SvxReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _offset = 0;
    }

    public int Remaining => _data.Length - _offset;

    public ushort ReadUInt16()
    {
        Ensure(2);
        ushort v = BinaryPrimitives.ReadUInt16BigEndian(_data.Slice(_offset, 2));
        _offset += 2;
        return v;
    }

    public uint ReadUInt32()
    {
        Ensure(4);
        uint v = BinaryPrimitives.ReadUInt32BigEndian(_data.Slice(_offset, 4));
        _offset += 4;
        return v;
    }

    public string ReadString()
    {
        ushort len = ReadUInt16();
        Ensure(len);
        string s = Encoding.UTF8.GetString(_data.Slice(_offset, len));
        _offset += len;
        return s;
    }

    public byte[] ReadByteVector()
    {
        ushort len = ReadUInt16();
        Ensure(len);
        byte[] result = _data.Slice(_offset, len).ToArray();
        _offset += len;
        return result;
    }

    public List<string> ReadStringVector()
    {
        ushort count = ReadUInt16();
        var result = new List<string>(count);
        for (int i = 0; i < count; i++)
            result.Add(ReadString());
        return result;
    }

    private void Ensure(int count)
    {
        if (count < 0 || _offset + count > _data.Length)
            throw new InvalidDataException("Malformed SvxReflector packet.");
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (c) 2026 PY2PE-Junior
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace SVXPlayer.Protocol;

public sealed class SvxReflectorV2Client : IAsyncDisposable
{
    // TCP message types (SvxReflector protocol V2)
    private const ushort MsgHeartbeat = 1;
    private const ushort MsgProtoVer = 5;
    private const ushort MsgProtoVerDowngrade = 6;
    private const ushort MsgAuthChallenge = 10;
    private const ushort MsgAuthResponse = 11;
    private const ushort MsgAuthOk = 12;
    private const ushort MsgError = 13;
    private const ushort MsgServerInfo = 100;
    private const ushort MsgNodeList = 101;
    private const ushort MsgNodeJoined = 102;
    private const ushort MsgNodeLeft = 103;
    private const ushort MsgTalkerStart = 104;
    private const ushort MsgTalkerStop = 105;
    private const ushort MsgSelectTg = 106;
    private const ushort MsgNodeInfo = 111;

    // UDP message types
    private const ushort MsgUdpHeartbeat = 1;
    private const ushort MsgUdpAudio = 101;
    private const ushort MsgUdpFlushSamples = 102;
    private const ushort MsgUdpAllSamplesFlushed = 103;

    private TcpClient? _tcp;
    private NetworkStream? _stream;
    private UdpClient? _udp;
    private IPEndPoint? _remoteUdp;
    private CancellationTokenSource? _cts;
    private Task? _tcpLoop;
    private Task? _udpLoop;
    private Task? _heartbeatLoop;
    private readonly SemaphoreSlim _tcpWriteLock = new(1, 1);
    private readonly object _udpSendLock = new();

    private ushort _clientId;
    private ushort _udpTxSequence;
    private ushort _nextUdpRxSequence;
    private string _callsign = string.Empty;
    private string _authKey = string.Empty;
    private uint _talkGroup;
    private volatile bool _isConnected;
    private volatile bool _loginComplete;
    private volatile bool _authenticated;
    private volatile bool _opusAvailable;

    public bool IsConnected => _isConnected;
    public bool IsReady => _loginComplete && _isConnected && _authenticated && _udp is not null && _opusAvailable;
    public uint TalkGroup => _talkGroup;

    public event Action<string>? StatusChanged;
    public event Action<string>? Log;
    public event Action<string, uint, bool>? TalkerChanged;
    public event Action<byte[]>? OpusAudioReceived;
    public event Action? AudioFlushReceived;
    public event Action? Connected;
    public event Action? Disconnected;

    public async Task ConnectAsync(string host, int port, string callsign, string authKey, uint talkGroup)
    {
        if (string.IsNullOrWhiteSpace(host)) throw new ArgumentException("Server is required.", nameof(host));
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        if (string.IsNullOrWhiteSpace(callsign)) throw new ArgumentException("Callsign is required.", nameof(callsign));
        if (string.IsNullOrEmpty(authKey)) throw new ArgumentException("AUTH_KEY is required.", nameof(authKey));

        await DisconnectAsync().ConfigureAwait(false);

        _callsign = callsign.Trim();
        _authKey = authKey;
        _talkGroup = talkGroup;
        _clientId = 0;
        _udpTxSequence = 0;
        _nextUdpRxSequence = 0;
        _authenticated = false;
        _opusAvailable = false;

        _cts = new CancellationTokenSource();
        CancellationToken ct = _cts.Token;

        RaiseStatus("RESOLVENDO SERVIDOR...");
        IPAddress remoteAddress = await ResolveIPv4Async(host, ct).ConfigureAwait(false);
        Log?.Invoke($"Servidor resolvido: {remoteAddress}:{port}");

        _tcp = new TcpClient(AddressFamily.InterNetwork)
        {
            NoDelay = true
        };

        RaiseStatus("CONECTANDO...");
        await _tcp.ConnectAsync(remoteAddress, port, ct).AsTask().WaitAsync(TimeSpan.FromSeconds(15), ct).ConfigureAwait(false);
        _stream = _tcp.GetStream();
        _remoteUdp = new IPEndPoint(remoteAddress, port);
        _isConnected = true;
        Log?.Invoke("TCP conectado. Enviando versão de protocolo V2.0...");

        _tcpLoop = Task.Run(() => TcpReceiveLoopAsync(ct), ct);

        await SendTcpAsync(MsgProtoVer, body =>
        {
            SvxWire.WriteUInt16(body, 2);
            SvxWire.WriteUInt16(body, 0);
        }, ct).ConfigureAwait(false);

        RaiseStatus("AGUARDANDO AUTENTICAÇÃO...");
    }

    public async Task SelectTalkGroupAsync(uint talkGroup)
    {
        _talkGroup = talkGroup;
        if (!IsReady) return;

        await SendTcpAsync(MsgSelectTg, body => SvxWire.WriteUInt32(body, talkGroup), _cts?.Token ?? CancellationToken.None)
            .ConfigureAwait(false);
        Log?.Invoke($"TG selecionado: {talkGroup}");
    }

    public void SendAudio(ReadOnlySpan<byte> opusPacket)
    {
        if (!IsReady) throw new IOException("Conexão com reflector perdida.");
        if (opusPacket.Length == 0) return;
        byte[] packetCopy = opusPacket.ToArray();
        if (!SendUdp(MsgUdpAudio, body => SvxWire.WriteByteVector(body, packetCopy)))
            throw new IOException("Falha ao enviar áudio UDP.");
    }

    public void SendFlush()
    {
        if (!IsReady) return;
        SendUdp(MsgUdpFlushSamples);
    }

    public async Task DisconnectAsync()
    {
        bool wasConnected = _isConnected;
        _isConnected = false;
        _loginComplete = false;
        _authenticated = false;
        _opusAvailable = false;

        try { _cts?.Cancel(); } catch { }

        try { _udp?.Close(); } catch { }
        _udp?.Dispose();
        _udp = null;

        try { _stream?.Close(); } catch { }
        _stream?.Dispose();
        _stream = null;

        try { _tcp?.Close(); } catch { }
        _tcp?.Dispose();
        _tcp = null;

        _cts?.Dispose();
        _cts = null;

        _tcpLoop = null;
        _udpLoop = null;
        _heartbeatLoop = null;

        if (wasConnected)
        {
            RaiseStatus("DESCONECTADO");
            Disconnected?.Invoke();
        }

        await Task.CompletedTask;
    }

    private async Task TcpReceiveLoopAsync(CancellationToken ct)
    {
        try
        {
            if (_stream is null) return;
            byte[] lenBuffer = new byte[4];

            while (!ct.IsCancellationRequested)
            {
                await ReadExactlyAsync(_stream, lenBuffer, ct).ConfigureAwait(false);
                uint frameLength = BinaryPrimitives.ReadUInt32BigEndian(lenBuffer);
                if (frameLength < 2 || frameLength > 16384)
                    throw new InvalidDataException($"Invalid TCP frame length: {frameLength}");

                byte[] frame = new byte[frameLength];
                await ReadExactlyAsync(_stream, frame, ct).ConfigureAwait(false);
                HandleTcpFrame(frame);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (EndOfStreamException)
        {
            if (ct.IsCancellationRequested) return;
            Log?.Invoke("Servidor fechou a conexão TCP.");
            await FailAndDisconnectAsync("CONEXÃO ENCERRADA").ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            Log?.Invoke($"Erro TCP: {ex.Message}");
            await FailAndDisconnectAsync("ERRO DE CONEXÃO").ConfigureAwait(false);
        }
    }

    private void HandleTcpFrame(ReadOnlySpan<byte> frame)
    {
        try
        {
            var reader = new SvxReader(frame);
            ushort type = reader.ReadUInt16();

            switch (type)
            {
                case MsgHeartbeat:
                    break;

                case MsgProtoVerDowngrade:
                {
                    ushort major = reader.ReadUInt16();
                    ushort minor = reader.ReadUInt16();
                    Log?.Invoke($"Servidor pediu downgrade para protocolo {major}.{minor}.");
                    RaiseStatus($"PROTOCOLO INCOMPATÍVEL ({major}.{minor})");
                    break;
                }

                case MsgAuthChallenge:
                {
                    byte[] challenge = reader.ReadByteVector();
                    if (challenge.Length != 20)
                        throw new InvalidDataException($"Authentication challenge has {challenge.Length} bytes; expected 20.");
                    _ = RespondToChallengeAsync(challenge);
                    break;
                }

                case MsgAuthOk:
                    _authenticated = true;
                    Log?.Invoke("Autenticação OK.");
                    RaiseStatus("AUTENTICADO - AGUARDANDO SERVIDOR...");
                    break;

                case MsgError:
                {
                    string error = reader.ReadString();
                    Log?.Invoke($"Erro informado pelo SvxReflector: {error}");
                    RaiseStatus("ERRO: " + error);
                    break;
                }

                case MsgServerInfo:
                    HandleServerInfo(ref reader);
                    break;

                case MsgNodeList:
                {
                    List<string> nodes = reader.ReadStringVector();
                    Log?.Invoke(nodes.Count == 0 ? "Nenhum outro nó conectado." : "Nós: " + string.Join(", ", nodes));
                    break;
                }

                case MsgNodeJoined:
                    Log?.Invoke("Entrou: " + reader.ReadString());
                    break;

                case MsgNodeLeft:
                    Log?.Invoke("Saiu: " + reader.ReadString());
                    break;

                case MsgTalkerStart:
                {
                    uint tg = reader.ReadUInt32();
                    string call = reader.ReadString();
                    TalkerChanged?.Invoke(call, tg, true);
                    break;
                }

                case MsgTalkerStop:
                {
                    uint tg = reader.ReadUInt32();
                    string call = reader.ReadString();
                    TalkerChanged?.Invoke(call, tg, false);
                    break;
                }

                default:
                    Log?.Invoke($"TCP: mensagem não tratada tipo {type} ({reader.Remaining} bytes).");
                    break;
            }
        }
        catch (Exception ex)
        {
            Log?.Invoke($"Falha ao interpretar mensagem TCP: {ex.Message}");
        }
    }

    private async Task RespondToChallengeAsync(byte[] challenge)
    {
        try
        {
            RaiseStatus("AUTENTICANDO...");
            byte[] key = Encoding.UTF8.GetBytes(_authKey);
            using var hmac = new HMACSHA1(key);
            byte[] digest = hmac.ComputeHash(challenge);

            await SendTcpAsync(MsgAuthResponse, body =>
            {
                SvxWire.WriteString(body, _callsign);
                SvxWire.WriteByteVector(body, digest);
            }, _cts?.Token ?? CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log?.Invoke("Falha ao responder autenticação: " + ex.Message);
        }
    }

    private void HandleServerInfo(ref SvxReader reader)
    {
        _ = reader.ReadUInt16(); // reserved
        _clientId = reader.ReadUInt16();
        List<string> nodes = reader.ReadStringVector();
        List<string> codecs = reader.ReadStringVector();

        Log?.Invoke($"Client ID: {_clientId}");
        Log?.Invoke(nodes.Count == 0 ? "Nós conectados: nenhum." : "Nós conectados: " + string.Join(", ", nodes));
        Log?.Invoke(codecs.Count == 0 ? "Codecs: nenhum." : "Codecs do servidor: " + string.Join(", ", codecs));

        _opusAvailable = codecs.Any(c => string.Equals(c, "OPUS", StringComparison.OrdinalIgnoreCase));
        if (!_opusAvailable)
        {
            RaiseStatus("SERVIDOR SEM OPUS");
            Log?.Invoke("Esta versão simples suporta somente OPUS.");
            return;
        }

        SetupUdp();
        _ = FinishLoginAsync();
    }

    private void SetupUdp()
    {
        if (_remoteUdp is null || _cts is null) return;

        _udp?.Dispose();
        _udp = new UdpClient(AddressFamily.InterNetwork);
        _udp.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        _udp.Connect(_remoteUdp);
        _udpTxSequence = 0;
        _nextUdpRxSequence = 0;

        CancellationToken ct = _cts.Token;
        _udpLoop = Task.Run(() => UdpReceiveLoopAsync(ct), ct);
        _heartbeatLoop = Task.Run(() => HeartbeatLoopAsync(ct), ct);
    }

    private async Task FinishLoginAsync()
    {
        try
        {
            CancellationToken ct = _cts?.Token ?? CancellationToken.None;

            string nodeJson = "{\"sw\":\"SVXPLAYER BY PY2PE-Junior\",\"swVer\":\"0.1\"}";
            await SendTcpAsync(MsgNodeInfo, body => SvxWire.WriteString(body, nodeJson), ct).ConfigureAwait(false);

            if (_talkGroup > 0)
                await SendTcpAsync(MsgSelectTg, body => SvxWire.WriteUInt32(body, _talkGroup), ct).ConfigureAwait(false);

            SendUdp(MsgUdpHeartbeat);

            _loginComplete = true;
            RaiseStatus("CONECTADO");
            Log?.Invoke($"Pronto. TG {_talkGroup}. Codec OPUS.");
            Connected?.Invoke();
        }
        catch (Exception ex)
        {
            Log?.Invoke("Falha ao finalizar login: " + ex.Message);
        }
    }

    private async Task UdpReceiveLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && _udp is not null)
            {
                UdpReceiveResult result = await _udp.ReceiveAsync(ct).ConfigureAwait(false);
                HandleUdpPacket(result.Buffer);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (ObjectDisposedException) { }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                Log?.Invoke("Erro UDP: " + ex.Message);
                await FailAndDisconnectAsync("ERRO UDP").ConfigureAwait(false);
            }
        }
    }

    private void HandleUdpPacket(ReadOnlySpan<byte> data)
    {
        if (data.Length < 6) return;

        try
        {
            var reader = new SvxReader(data);
            ushort type = reader.ReadUInt16();
            ushort clientId = reader.ReadUInt16();
            ushort sequence = reader.ReadUInt16();

            if (clientId != _clientId) return;

            ushort diff = unchecked((ushort)(sequence - _nextUdpRxSequence));
            if (diff > 0x7fff) return; // old/out-of-order packet
            _nextUdpRxSequence = unchecked((ushort)(sequence + 1));

            switch (type)
            {
                case MsgUdpHeartbeat:
                    break;

                case MsgUdpAudio:
                {
                    byte[] audio = reader.ReadByteVector();
                    if (audio.Length > 0)
                        OpusAudioReceived?.Invoke(audio);
                    break;
                }

                case MsgUdpFlushSamples:
                    AudioFlushReceived?.Invoke();
                    SendUdp(MsgUdpAllSamplesFlushed);
                    break;

                case MsgUdpAllSamplesFlushed:
                    break;
            }
        }
        catch (Exception ex)
        {
            Log?.Invoke("Pacote UDP inválido: " + ex.Message);
        }
    }

    private async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                if (!IsReady) continue;
                await SendTcpAsync(MsgHeartbeat, null, ct).ConfigureAwait(false);
                SendUdp(MsgUdpHeartbeat);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!ct.IsCancellationRequested)
            {
                Log?.Invoke("Heartbeat: " + ex.Message);
                await FailAndDisconnectAsync("ERRO HEARTBEAT").ConfigureAwait(false);
            }
        }
    }

    private async Task SendTcpAsync(ushort type, Action<MemoryStream>? bodyWriter, CancellationToken ct)
    {
        NetworkStream? stream = _stream;
        if (stream is null) throw new InvalidOperationException("TCP is not connected.");

        byte[] frame = SvxWire.TcpMessage(type, bodyWriter);
        await _tcpWriteLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await stream.WriteAsync(frame, ct).ConfigureAwait(false);
            await stream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _tcpWriteLock.Release();
        }
    }

    private bool SendUdp(ushort type, Action<MemoryStream>? bodyWriter = null)
    {
        UdpClient? udp = _udp;
        if (udp is null || !_authenticated || !_opusAvailable) return false;

        lock (_udpSendLock)
        {
            ushort seq = _udpTxSequence++;
            byte[] packet = SvxWire.UdpMessage(type, _clientId, seq, bodyWriter);
            try
            {
                return udp.Send(packet, packet.Length) == packet.Length;
            }
            catch (Exception ex)
            {
                Log?.Invoke("Falha ao enviar UDP: " + ex.Message);
                return false;
            }
        }
    }

    private async Task FailAndDisconnectAsync(string status)
    {
        RaiseStatus(status);
        await DisconnectAsync().ConfigureAwait(false);
    }

    private void RaiseStatus(string status) => StatusChanged?.Invoke(status);

    private static async Task<IPAddress> ResolveIPv4Async(string host, CancellationToken ct)
    {
        if (IPAddress.TryParse(host, out IPAddress? ip))
        {
            if (ip.AddressFamily != AddressFamily.InterNetwork)
                throw new NotSupportedException("Esta primeira versão suporta IPv4. Use o IPv4 ou um hostname com registro A.");
            return ip;
        }

        IPAddress[] all = await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false);
        IPAddress? ipv4 = all.FirstOrDefault(x => x.AddressFamily == AddressFamily.InterNetwork);
        return ipv4 ?? throw new SocketException((int)SocketError.HostNotFound);
    }

    private static async Task ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct).ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException();
            offset += read;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync().ConfigureAwait(false);
        _tcpWriteLock.Dispose();
    }
}

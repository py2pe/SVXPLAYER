// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (c) 2026 PY2PE-Junior
using System.ComponentModel;
using SVXPlayer.Audio;
using SVXPlayer.Protocol;

namespace SVXPlayer;

public sealed class MainForm : Form
{
    private const string AppTitle = "SVXPLAYER BY PY2PE-Junior";

    private readonly TextBox _server = new() { Text = "127.0.0.1" };
    private readonly NumericUpDown _port = new() { Minimum = 1, Maximum = 65535, Value = 5300 };
    private readonly TextBox _callsign = new() { CharacterCasing = CharacterCasing.Upper };
    private readonly TextBox _authKey = new() { UseSystemPasswordChar = true };
    private readonly NumericUpDown _defaultTg = new() { Minimum = 0, Maximum = uint.MaxValue, Value = 0 };
    private readonly CheckBox _autoConnect = new() { Text = "Conectar automaticamente ao abrir", Checked = true, AutoSize = true };
    private readonly Button _connect = new() { Text = "CONECTAR", Height = 36 };
    private readonly Label _status = new() { Text = "DESCONECTADO", AutoSize = true, Font = new Font(SystemFonts.DefaultFont, FontStyle.Bold) };

    private readonly TextBox _file = new() { ReadOnly = true };
    private readonly Button _browse = new() { Text = "Selecionar MP3/WAV..." };
    private readonly NumericUpDown _txTg = new() { Minimum = 0, Maximum = uint.MaxValue, Value = 0 };
    private readonly NumericUpDown _preKey = new() { Minimum = 0, Maximum = 5000, Increment = 100, Value = 500 };
    private readonly NumericUpDown _postKey = new() { Minimum = 0, Maximum = 5000, Increment = 100, Value = 250 };
    private readonly NumericUpDown _gain = new() { Minimum = 0, Maximum = 200, Increment = 5, Value = 100 };
    private readonly Button _transmitNow = new() { Text = "TRANSMITIR AGORA", Height = 42 };
    private readonly Button _stop = new() { Text = "PARAR", Height = 42, Enabled = false };
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 100, Height = 22 };
    private readonly Label _txStatus = new() { Text = "Aguardando.", AutoSize = true };

    private readonly DateTimePicker _scheduleDate = new() { Format = DateTimePickerFormat.Short };
    private readonly DateTimePicker _scheduleTime = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "HH:mm:ss", ShowUpDown = true };
    private readonly ComboBox _recurrence = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly NumericUpDown _scheduleTg = new() { Minimum = 0, Maximum = uint.MaxValue, Value = 0 };
    private readonly Button _addSchedule = new() { Text = "ADICIONAR AGENDAMENTO" };
    private readonly Button _removeSchedule = new() { Text = "REMOVER SELECIONADO" };
    private readonly Button _runSelected = new() { Text = "EXECUTAR SELECIONADO AGORA" };
    private readonly DataGridView _grid = new()
    {
        AllowUserToAddRows = false,
        AllowUserToDeleteRows = false,
        AllowUserToResizeRows = false,
        AutoGenerateColumns = false,
        MultiSelect = false,
        ReadOnly = false,
        RowHeadersVisible = false,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        Dock = DockStyle.Fill,
        Height = 220
    };

    private readonly TextBox _log = new()
    {
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        Dock = DockStyle.Fill,
        Height = 160,
        Font = new Font("Consolas", 9F)
    };

    private readonly BindingList<ScheduleItem> _schedules = new();
    private readonly SvxReflectorV2Client _client = new();
    private readonly AudioFileTransmitter _transmitter = new();
    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly SemaphoreSlim _txLock = new(1, 1);
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    private CancellationTokenSource? _txCts;
    private bool _manualDisconnect;
    private bool _closing;
    private bool _closeReady;
    private bool _timerRunning;
    private DateTime _lastReconnectAttempt = DateTime.MinValue;

    public MainForm()
    {
        Text = AppTitle;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(940, 760);
        Size = new Size(1100, 860);
        KeyPreview = true;

        BuildUi();
        ConfigureGrid();
        HookEvents();
        LoadSavedSettings();
        _grid.DataSource = _schedules;

        _recurrence.Items.AddRange(new object[] { "Uma vez", "Todos os dias" });
        if (_recurrence.SelectedIndex < 0) _recurrence.SelectedIndex = 0;

        DateTime next = DateTime.Now.AddMinutes(5);
        _scheduleDate.Value = next.Date;
        _scheduleTime.Value = next;

        _timer.Start();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(12),
            AutoScroll = true
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(root);

        root.Controls.Add(BuildConnectionGroup(), 0, 0);
        root.Controls.Add(BuildPlayerGroup(), 0, 1);
        root.Controls.Add(BuildScheduleGroup(), 0, 2);

        var logGroup = new GroupBox { Text = "Log", Dock = DockStyle.Fill, Padding = new Padding(8) };
        logGroup.Controls.Add(_log);
        root.Controls.Add(logGroup, 0, 3);

        var footer = new Label
        {
            Text = "SVXPLAYER BY PY2PE-Junior  •  MP3/WAV → OPUS 16 kHz mono → SvxReflector V2",
            Dock = DockStyle.Top,
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Padding = new Padding(0, 5, 0, 0)
        };
        root.Controls.Add(footer, 0, 4);
    }

    private Control BuildConnectionGroup()
    {
        var group = new GroupBox { Text = "Conexão com SvxReflector", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10) };
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, RowCount = 3 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        AddPair(grid, 0, 0, "Servidor", _server);
        AddPair(grid, 2, 0, "Porta", _port);
        AddPair(grid, 0, 1, "Callsign", _callsign);
        AddPair(grid, 2, 1, "AUTH_KEY", _authKey);
        AddPair(grid, 0, 2, "TG padrão", _defaultTg);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        actions.Controls.Add(_autoConnect);
        actions.Controls.Add(_connect);
        actions.Controls.Add(new Label { Text = "Status:", AutoSize = true, Padding = new Padding(8, 9, 0, 0) });
        actions.Controls.Add(_status);
        _status.Padding = new Padding(0, 9, 0, 0);
        grid.Controls.Add(actions, 2, 2);
        grid.SetColumnSpan(actions, 2);

        group.Controls.Add(grid);
        return group;
    }

    private Control BuildPlayerGroup()
    {
        var group = new GroupBox { Text = "Transmissão de áudio", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(10) };
        var panel = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 6, RowCount = 4 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        panel.Controls.Add(new Label { Text = "Arquivo", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        _file.Dock = DockStyle.Fill;
        panel.Controls.Add(_file, 1, 0);
        panel.SetColumnSpan(_file, 4);
        panel.Controls.Add(_browse, 5, 0);

        panel.Controls.Add(new Label { Text = "TG", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 1);
        panel.Controls.Add(_txTg, 1, 1);
        panel.Controls.Add(new Label { Text = "Pré-chave (ms)", AutoSize = true, Anchor = AnchorStyles.Left }, 2, 1);
        panel.Controls.Add(_preKey, 3, 1);
        panel.Controls.Add(new Label { Text = "Pós-chave (ms)", AutoSize = true, Anchor = AnchorStyles.Left }, 4, 1);
        panel.Controls.Add(_postKey, 5, 1);

        panel.Controls.Add(new Label { Text = "Volume (%)", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 2);
        panel.Controls.Add(_gain, 1, 2);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        buttons.Controls.Add(_transmitNow);
        buttons.Controls.Add(_stop);
        buttons.Controls.Add(_txStatus);
        _txStatus.Padding = new Padding(8, 12, 0, 0);
        panel.Controls.Add(buttons, 2, 2);
        panel.SetColumnSpan(buttons, 4);

        _progress.Dock = DockStyle.Fill;
        panel.Controls.Add(_progress, 0, 3);
        panel.SetColumnSpan(_progress, 6);

        group.Controls.Add(panel);
        return group;
    }

    private Control BuildScheduleGroup()
    {
        var group = new GroupBox { Text = "Agendamentos", Dock = DockStyle.Fill, Padding = new Padding(10) };
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var editor = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        editor.Controls.Add(new Label { Text = "Data", AutoSize = true, Padding = new Padding(0, 7, 0, 0) });
        editor.Controls.Add(_scheduleDate);
        editor.Controls.Add(new Label { Text = "Hora", AutoSize = true, Padding = new Padding(8, 7, 0, 0) });
        editor.Controls.Add(_scheduleTime);
        editor.Controls.Add(new Label { Text = "Repetição", AutoSize = true, Padding = new Padding(8, 7, 0, 0) });
        editor.Controls.Add(_recurrence);
        editor.Controls.Add(new Label { Text = "TG", AutoSize = true, Padding = new Padding(8, 7, 0, 0) });
        editor.Controls.Add(_scheduleTg);
        editor.Controls.Add(_addSchedule);
        root.Controls.Add(editor, 0, 0);

        root.Controls.Add(_grid, 0, 1);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        buttons.Controls.Add(_removeSchedule);
        buttons.Controls.Add(_runSelected);
        buttons.Controls.Add(new Label
        {
            Text = "O programa precisa estar aberto para executar a agenda.",
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Padding = new Padding(12, 7, 0, 0)
        });
        root.Controls.Add(buttons, 0, 2);

        group.Controls.Add(root);
        return group;
    }

    private static void AddPair(TableLayoutPanel grid, int col, int row, string caption, Control control)
    {
        var label = new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 7, 8, 3) };
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(0, 3, 12, 3);
        grid.Controls.Add(label, col, row);
        grid.Controls.Add(control, col + 1, row);
    }

    private void ConfigureGrid()
    {
        _grid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            HeaderText = "Ativo",
            DataPropertyName = nameof(ScheduleItem.Enabled),
            Width = 55
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Data",
            DataPropertyName = nameof(ScheduleItem.DateText),
            ReadOnly = true,
            Width = 110
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Hora",
            DataPropertyName = nameof(ScheduleItem.TimeText),
            ReadOnly = true,
            Width = 85
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Repetição",
            DataPropertyName = nameof(ScheduleItem.RecurrenceText),
            ReadOnly = true,
            Width = 90
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "TG",
            DataPropertyName = nameof(ScheduleItem.TalkGroup),
            ReadOnly = true,
            Width = 75
        });
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Arquivo",
            DataPropertyName = nameof(ScheduleItem.FilePath),
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill
        });
    }

    private void HookEvents()
    {
        _client.StatusChanged += s => Ui(() => _status.Text = s);
        _client.Log += AppendLog;
        _client.Connected += () => Ui(() =>
        {
            _connect.Text = "DESCONECTAR";
            _status.Text = "CONECTADO";
        });
        _client.Disconnected += () => Ui(() =>
        {
            _txCts?.Cancel();
            _connect.Text = "CONECTAR";
            if (!_closing) _status.Text = "DESCONECTADO";
        });
        _client.TalkerChanged += (call, tg, active) =>
        {
            if (active) AppendLog($"RX/Talker: {call} no TG {tg}");
        };

        _transmitter.Log += AppendLog;
        _transmitter.ProgressChanged += value => Ui(() => _progress.Value = Math.Clamp(value, 0, 100));

        _connect.Click += async (_, _) => await ToggleConnectionAsync();
        _browse.Click += (_, _) => SelectAudioFile();
        _transmitNow.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_file.Text))
            {
                MessageBox.Show(this, "Selecione um arquivo MP3 ou WAV.", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            await ExecuteTransmissionAsync(_file.Text, (uint)_txTg.Value, "Transmissão manual");
        };
        _stop.Click += (_, _) => _txCts?.Cancel();

        _defaultTg.ValueChanged += (_, _) =>
        {
            if (_txTg.Value == 0) _txTg.Value = _defaultTg.Value;
            if (_scheduleTg.Value == 0) _scheduleTg.Value = _defaultTg.Value;
        };

        _addSchedule.Click += (_, _) => AddSchedule();
        _removeSchedule.Click += (_, _) => RemoveSelectedSchedule();
        _runSelected.Click += async (_, _) =>
        {
            if (GetSelectedSchedule() is { } item)
                await ExecuteTransmissionAsync(item.FilePath, item.TalkGroup, "Execução manual de agendamento");
        };

        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
        };
        _grid.CellValueChanged += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex == 0)
                SaveCurrentSettings();
        };

        _timer.Tick += async (_, _) => await OnTimerTickAsync();
        Shown += async (_, _) =>
        {
            if (_autoConnect.Checked)
                await ConnectFromUiAsync(false);
        };

        FormClosing += async (_, e) =>
        {
            if (_closeReady) return;
            e.Cancel = true;
            if (_closing) return;
            _closing = true;
            _timer.Stop();
            SaveCurrentSettings();
            _txCts?.Cancel();
            await _connectLock.WaitAsync();
            try { await _client.DisconnectAsync(); }
            finally { _connectLock.Release(); }
            await _txLock.WaitAsync();
            try { _transmitter.Dispose(); await _client.DisposeAsync(); }
            finally { _txLock.Release(); }
            _closeReady = true;
            Close();
        };
    }

    private void SelectAudioFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Selecionar áudio para transmitir",
            Filter = "Áudio MP3/WAV|*.mp3;*.wav|MP3|*.mp3|WAV|*.wav",
            CheckFileExists = true,
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == DialogResult.OK)
            _file.Text = dialog.FileName;
    }

    private async Task ToggleConnectionAsync()
    {
        if (_client.IsConnected)
        {
            _manualDisconnect = true;
            _txCts?.Cancel();
            await _client.DisconnectAsync();
            return;
        }

        _manualDisconnect = false;
        await ConnectFromUiAsync(true);
    }

    private async Task ConnectFromUiAsync(bool showErrors)
    {
        if (!await _connectLock.WaitAsync(0)) return;
        try
        {
            if (_closing || _client.IsConnected) return;

            string host = _server.Text.Trim();
            int port = (int)_port.Value;
            string callsign = _callsign.Text.Trim();
            string authKey = _authKey.Text;
            uint tg = (uint)_defaultTg.Value;

            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(callsign) || string.IsNullOrEmpty(authKey))
            {
                if (showErrors)
                    MessageBox.Show(this, "Preencha Servidor, Callsign e AUTH_KEY.", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _lastReconnectAttempt = DateTime.Now;
            _connect.Text = "CONECTANDO...";
            _connect.Enabled = false;
            SaveCurrentSettings();
            AppendLog($"Conectando a {host}:{port} como {callsign}...");

            try
            {
                await _client.ConnectAsync(host, port, callsign, authKey, tg);
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                while (!_client.IsReady && _client.IsConnected && !_closing && timeout.Elapsed < TimeSpan.FromSeconds(15))
                    await Task.Delay(100);
                if (!_client.IsReady) throw new InvalidOperationException("Autenticação/conexão não concluída.");
            }
            catch (Exception ex)
            {
                await _client.DisconnectAsync();
                AppendLog("Falha de conexão: " + ex.Message);
                _status.Text = "ERRO DE CONEXÃO";
                _connect.Text = "CONECTAR";
                if (showErrors)
                    MessageBox.Show(this, ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        finally
        {
            if (!_closing) _connect.Enabled = true;
            _connectLock.Release();
        }
    }

    private async Task<bool> EnsureReadyAsync(CancellationToken ct)
    {
        if (!_client.IsReady)
        {
            if (!_client.IsConnected)
            {
                _manualDisconnect = false;
                await ConnectFromUiAsync(false);
            }

            DateTime limit = DateTime.Now.AddSeconds(15);
            while (!_client.IsReady && DateTime.Now < limit)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(100, ct);
            }
        }

        return _client.IsReady;
    }

    private async Task ExecuteTransmissionAsync(string filePath, uint tg, string reason, bool scheduled = false)
    {
        if (_closing || (scheduled && _manualDisconnect)) return;
        if (!File.Exists(filePath))
        {
            AppendLog($"{reason}: arquivo não encontrado: {filePath}");
            return;
        }

        if (!await _txLock.WaitAsync(0))
        {
            AppendLog($"{reason}: ignorado porque já existe uma transmissão em andamento.");
            return;
        }

        _txCts = new CancellationTokenSource();
        CancellationToken ct = _txCts.Token;

        try
        {
            Ui(() =>
            {
                _stop.Enabled = true;
                _transmitNow.Enabled = false;
                _txStatus.Text = $"Preparando TG {tg}...";
                _progress.Value = 0;
            });

            if (!await EnsureReadyAsync(ct))
                throw new InvalidOperationException("Não foi possível deixar a conexão pronta em até 15 segundos.");

            await _client.SelectTalkGroupAsync(tg);
            await Task.Delay(300, ct);

            int preKey = (int)_preKey.Value;
            int postKey = (int)_postKey.Value;
            int gain = (int)_gain.Value;

            Ui(() => _txStatus.Text = $"TRANSMITINDO • TG {tg} • {Path.GetFileName(filePath)}");
            AppendLog($"{reason}: TG {tg} / {Path.GetFileName(filePath)}");

            await Task.Run(() => _transmitter.TransmitAsync(filePath, _client, preKey, postKey, gain, ct), ct);
        }
        catch (OperationCanceledException)
        {
            AppendLog("Transmissão cancelada pelo usuário.");
        }
        catch (Exception ex)
        {
            AppendLog("Erro na transmissão: " + ex.Message);
            if (!scheduled) Ui(() => MessageBox.Show(this, ex.Message, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error));
        }
        finally
        {
            try { _client.SendFlush(); } catch { }
            _txCts.Dispose();
            _txCts = null;
            Ui(() =>
            {
                _stop.Enabled = false;
                _transmitNow.Enabled = true;
                _txStatus.Text = "Aguardando.";
            });
            _txLock.Release();
        }
    }

    private void AddSchedule()
    {
        if (string.IsNullOrWhiteSpace(_file.Text) || !File.Exists(_file.Text))
        {
            MessageBox.Show(this, "Selecione primeiro o arquivo MP3/WAV que será transmitido.", AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        DateTime when = _scheduleDate.Value.Date + _scheduleTime.Value.TimeOfDay;
        var item = new ScheduleItem
        {
            Enabled = true,
            ScheduledAt = when,
            Recurrence = _recurrence.SelectedIndex == 1 ? ScheduleRecurrence.Daily : ScheduleRecurrence.Once,
            TalkGroup = (uint)_scheduleTg.Value,
            FilePath = _file.Text,
            LastRunDate = string.Empty
        };

        _schedules.Add(item);
        SaveCurrentSettings();
        AppendLog($"Agendamento adicionado: {item.DateText} {item.TimeText} / TG {item.TalkGroup} / {item.FileName}");
    }

    private void RemoveSelectedSchedule()
    {
        ScheduleItem? item = GetSelectedSchedule();
        if (item is null) return;

        _schedules.Remove(item);
        SaveCurrentSettings();
        AppendLog("Agendamento removido: " + item.FileName);
    }

    private ScheduleItem? GetSelectedSchedule()
    {
        if (_grid.SelectedRows.Count == 0) return null;
        return _grid.SelectedRows[0].DataBoundItem as ScheduleItem;
    }

    private async Task OnTimerTickAsync()
    {
        if (_closing || _timerRunning || _manualDisconnect) return;
        _timerRunning = true;
        try
        {
            if (_txCts is not null) return;
            if (_autoConnect.Checked && !_client.IsConnected && DateTime.Now - _lastReconnectAttempt > TimeSpan.FromSeconds(15))
                await ConnectFromUiAsync(false);
            if (_closing || _manualDisconnect || _txCts is not null) return;

            DateTime now = DateTime.Now;
            var item = _schedules.FirstOrDefault(i => i.Enabled && ScheduleRules.IsDue(i, now));
            if (item is null) return;
            // Claim once before sending: prevent duplicate transmissions after a restart.
            item.LastRunDate = now.ToString("yyyy-MM-dd");
            if (item.Recurrence == ScheduleRecurrence.Once) item.Enabled = false;
            _grid.Refresh();
            if (!SaveCurrentSettings())
            {
                AppendLog("Agenda suspensa: não foi possível persistir a execução.");
                return;
            }
            AppendLog($"AGENDA DISPARADA: {item.FileName} / TG {item.TalkGroup}");
            await ExecuteTransmissionAsync(item.FilePath, item.TalkGroup, "Agendamento automático", true);
        }
        finally { _timerRunning = false; }
    }

    private void LoadSavedSettings()
    {
        try
        {
            AppSettings? settings = SettingsStore.Load();
            if (settings is null)
            {
                AppendLog("Primeira execução. Configure a conexão e salve usando CONECTAR.");
                return;
            }

            if (!string.IsNullOrWhiteSpace(settings.Server)) _server.Text = settings.Server;
            if (settings.Port is >= 1 and <= 65535) _port.Value = settings.Port;
            _callsign.Text = settings.Callsign ?? string.Empty;
            _authKey.Text = settings.AuthKey ?? string.Empty;
            if (uint.TryParse(settings.DefaultTalkGroup, out uint tg))
            {
                _defaultTg.Value = tg;
                _txTg.Value = tg;
                _scheduleTg.Value = tg;
            }
            _autoConnect.Checked = settings.AutoConnect;
            _preKey.Value = Math.Clamp(settings.PreKeyMs, (int)_preKey.Minimum, (int)_preKey.Maximum);
            _postKey.Value = Math.Clamp(settings.PostKeyMs, (int)_postKey.Minimum, (int)_postKey.Maximum);
            _gain.Value = Math.Clamp(settings.AudioGainPercent, (int)_gain.Minimum, (int)_gain.Maximum);

            foreach (ScheduleItem item in settings.Schedules ?? new List<ScheduleItem>())
                _schedules.Add(item);

            AppendLog($"Configurações carregadas. {_schedules.Count} agendamento(s).");
        }
        catch (Exception ex)
        {
            AppendLog("Não foi possível carregar as configurações: " + ex.Message);
        }
    }

    private bool SaveCurrentSettings()
    {
        try
        {
            SettingsStore.Save(new AppSettings
            {
                Server = _server.Text.Trim(),
                Port = (int)_port.Value,
                Callsign = _callsign.Text.Trim(),
                AuthKey = _authKey.Text,
                DefaultTalkGroup = ((uint)_defaultTg.Value).ToString(),
                AutoConnect = _autoConnect.Checked,
                PreKeyMs = (int)_preKey.Value,
                PostKeyMs = (int)_postKey.Value,
                AudioGainPercent = (int)_gain.Value,
                Schedules = _schedules.ToList()
            });
            return true;
        }
        catch (Exception ex)
        {
            AppendLog("Não foi possível salvar as configurações: " + ex.Message);
            return false;
        }
    }

    private void AppendLog(string message)
    {
        Ui(() =>
        {
            string line = $"[{DateTime.Now:dd/MM/yyyy HH:mm:ss}] {message}{Environment.NewLine}";
            _log.AppendText(line);
            _log.SelectionStart = _log.TextLength;
            _log.ScrollToCaret();
        });
    }

    private void Ui(Action action)
    {
        if (_closing || IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(action); } catch { }
        }
        else
        {
            action();
        }
    }
}

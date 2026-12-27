# SVXPLAYER BY PY2PE-Junior

Aplicativo Windows independente do SVXCONECT para transmitir gravações MP3/WAV para um SvxReflector V2 em horários programados. Não requer microfone nem cabo de áudio virtual.

[English](README.md) · [Releases](https://github.com/py2pe/SVXPLAYER/releases) · [Issues](https://github.com/py2pe/SVXPLAYER/issues)

## Instalação do zero

1. Utilize Windows 10/11 x64.
2. Baixe o ZIP Windows x64 na seção Releases e confira o SHA-256 publicado.
3. Extraia tudo em uma pasta, por exemplo `C:\SVXPLAYER`.
4. Execute `SVXPLAYER.exe`. Não precisa instalar .NET, Visual Studio nem ter privilégios de administrador. Mantenha os avisos de licença junto ao programa. O EXE não possui assinatura digital; confira a origem antes de executar.

## Configuração e uso

Informe servidor IPv4 ou DNS, porta TCP/UDP (normalmente 5300), callsign autorizado, AUTH_KEY e TG padrão. Use identificador distinto do SVXCONECT se ambos ficarem conectados. Clique CONECTAR. A opção de conexão automática também habilita tentativas de reconexão.

Selecione MP3/WAV local, informe o TG e clique TRANSMITIR AGORA; PARAR interrompe. Pré-chave padrão: 500 ms; pós-chave: 250 ms; ganho: 100%. Utilize gravações autorizadas e respeite as regras da rede.

Na agenda, escolha arquivo, data, hora, TG e repetição (uma vez/todos os dias); clique ADICIONAR AGENDAMENTO. É possível ativar/desativar, remover ou executar o item selecionado manualmente. O programa deve ficar aberto e o PC acordado. Usa horário local do Windows. A janela de tolerância é de 90 s; itens mais antigos não são reproduzidos automaticamente. Transmissões não se sobrepõem localmente; a tentativa agendada é registrada antes do envio para evitar duplicidade e falhas não são repetidas automaticamente. Desconectar manualmente suspende a agenda/reconexão até conectar novamente.

Configurações: `%LOCALAPPDATA%\SVXPLAYER_BY_PY2PE-Junior\settings.json`. A AUTH_KEY fica protegida pelo Windows DPAPI (usuário atual). Os caminhos dos arquivos são armazenados, não os áudios. Para desinstalar, feche e apague a pasta extraída; opcionalmente remova a pasta de configurações para apagar a agenda.

## Compilar do zero

Instale o [.NET 8 SDK x64](https://dotnet.microsoft.com/download/dotnet/8.0) e o Git. Execute no CMD:

```bat
git clone https://github.com/py2pe/SVXPLAYER.git
cd SVXPLAYER
BUILD_WINDOWS.bat
```

Saída: `bin\Release\net8.0-windows\win-x64\publish\SVXPLAYER.exe`. O build é self-contained. O GitHub Actions também empacota o executável e as licenças.

## Limitações e homologação

Suporta SvxReflector V2 clássico (AUTH_KEY), TCP/UDP, Opus 16 kHz mono e IPv4. Não suporta certificados/X.509, V3, IPv6 ou execução como serviço. Não confirma recepção pelos rádios remotos. O teste automatizado não usa reflector real; siga o [roteiro de homologação](docs/TESTING.md).

## Licença

Código próprio GPL-3.0-or-later. Veja [LICENSE](LICENSE) e [avisos de terceiros](THIRD_PARTY_NOTICES.md). Nenhuma gravação, credencial ou configuração de produção está incluída. Projeto independente, não afiliado ao SvxLink.

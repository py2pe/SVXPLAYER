# Protocolo

Esta versão reutiliza o motor SvxReflector V2 do SVXCONECT BY PY2PE-Junior:

- TCP para controle/autenticação;
- challenge HMAC-SHA1 usando AUTH_KEY;
- seleção de TalkGroup;
- UDP para áudio;
- codec OPUS;
- heartbeat TCP/UDP;
- flush ao finalizar áudio.

O arquivo é decodificado por NAudio, convertido para mono 16 kHz e dividido em frames de 20 ms (320 amostras). Cada frame é codificado em OPUS e enviado no ritmo de tempo real.

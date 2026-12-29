# DJ ROBY MIX (PC)

Programa de rádio e player de músicas para Windows, em português, feito para
ser leve: **um único arquivo `.exe` portátil** — não instala nada, não cria
arquivos soltos, é só baixar e abrir.

**App By Lubertomzk**

## O que ele faz

- **Rádio ao vivo**: toca a Radio DJ Roby (streaming 24h via Zeno), com
  status de conexão animado, selo AO VIVO e nome da música/artista tocando.
- **Minhas Músicas**: você escolhe uma pasta do seu PC e ele lista e toca
  suas músicas, avançando sozinho para a próxima. Tem capa do álbum embutida,
  barra de progresso com busca (arrastar para frente/trás), aleatório,
  repetir (tudo ou uma música) e volume.
- **Formatos e codecs**: reconhece 95 extensões de áudio (MP3, FLAC, OGG,
  Opus, M4A/AAC, WAV, WMA, MIDI e outras) e detecta o formato real pelo
  conteúdo do arquivo, não só pela extensão. Se o player principal do
  Windows recusar uma música, ele tenta de novo por motores reserva do
  próprio Windows (DirectShow e MCI), que usam os codecs instalados no PC.
  Arquivo que realmente não abre é avisado pelo nome, sem pular várias
  músicas de uma vez.
- **Leve de verdade**: minimizado, o consumo de CPU cai para perto de zero.
- Foto e nome/nick personalizáveis, ícones das redes sociais e logo
  animada com brilho.

## Download

Baixe a versão mais recente na página de **Releases** deste repositório:

- `DJ-ROBY-MIX.exe` — para qualquer PC Windows (7, 8, 10 e 11, 32 ou 64 bits).
- `DJ ROBY MIX 32bit.exe` — o mesmo programa, com nome separado para PC
  antigo/32 bits. Os dois arquivos são idênticos por dentro.

Requisito: **.NET Framework 4.0 ou mais novo** (já vem no Windows 8/10/11;
no Windows 7, instale o .NET Framework 4.x da Microsoft se ainda não tiver).

> **Aviso do Windows (SmartScreen):** enquanto a assinatura digital não é
> aprovada (veja abaixo), o navegador pode bloquear o download e o Windows
> pode mostrar a tela azul "O Windows protegeu o seu PC". Não é vírus: é o
> Windows desconfiando de programa novo sem assinatura. Para abrir:
> no navegador, escolha **Manter / Manter mesmo assim**; no SmartScreen,
> clique em **Mais informações → Executar assim mesmo**. Só precisa fazer
> isso na primeira vez em cada PC.

## Como compilar

Pré-requisito: Windows com .NET Framework 4.0+ (o compilador C# `csc.exe`
já vem com ele). Não precisa instalar Visual Studio nem baixar bibliotecas:
o programa inteiro é um arquivo só, `src/Programa.cs`, usando apenas
bibliotecas do próprio .NET Framework.

```
build.bat
```

Isso gera `dist\DJ-ROBY-MIX.exe` e a cópia `dist\DJ ROBY MIX 32bit.exe`.

O build oficial de cada release é feito automaticamente pelo GitHub Actions
(`.github/workflows/build.yml`) a partir deste código-fonte.

## Estrutura do repositório

- `src/Programa.cs` — o programa inteiro (interface, rádio, player, codecs).
- `assets/` — logo, capa, banner e logo "App By Lubertomzk" embutidos no exe.
- `icone-roby-dj-mix.ico` — ícone do programa.
- `build.bat` — compila no Windows com o `csc.exe` do .NET Framework.
- `.github/workflows/build.yml` — build automático e assinatura (quando ativa).

## Licença

O **código-fonte** é livre, sob a licença [MIT](LICENSE): pode usar, estudar,
modificar e redistribuir, mantendo o aviso de copyright.

A licença do código **não** cobre as marcas e a identidade do projeto: o nome
**DJ ROBY MIX**, as logos e as imagens em `assets/` pertencem ao autor e não
podem ser usados para apresentar outro programa como se fosse o DJ ROBY MIX.
Veja a nota no fim do arquivo [LICENSE](LICENSE).

## Code signing policy

A política completa está em [CODE_SIGNING.md](CODE_SIGNING.md). Resumo:
releases assinadas são compiladas somente pelo GitHub Actions a partir deste
repositório público, cada release assinada exige aprovação manual do mantenedor,
e só são assinados binários gerados do próprio código deste projeto.

> Free code signing provided by SignPath.io, certificate by SignPath Foundation
>
> *(pendente de aprovação: a assinatura gratuita para projetos open source foi
> solicitada/será solicitada à SignPath Foundation; até a aprovação, os
> executáveis das releases são publicados sem assinatura e o editor no
> SmartScreen aparece como desconhecido. Quando aprovado, o editor passará a
> aparecer como **SignPath Foundation**.)*

## Crédito

**App By Lubertomzk** — Radio DJ Roby Streaming online 24HR's.

## 📱 App Android — DJ ROBY MIX

A **Radio DJ Roby Streaming online 24HR's** também tem app Android, grátis e leve:

- 📻 Rádio ao vivo 24h, abrindo direto na rádio
- 🎵 Suas músicas do celular, com capa/thumb do arquivo
- 🌈 Espectro colorido leve na batida
- 🎚️ Equalizador FX no menu dos 3 pauzinhos (grave, clareza, surround, impulso e ganho)
- 🔒 Continua tocando em segundo plano e com a tela bloqueada
- 🪶 APK de só **464.677 bytes (~454 KB)** · Android 10+

👉 **[Guia Android completa](GUIA-ANDROID.md)** — como baixar, instalar, atualizar por cima sem perder nada, permissões explicadas e segurança.

### 🛡️ Segurança

App livre/grátis e seguro, sem anúncios e sem coleta de dados. Código aberto neste repositório. **Verificado no VirusTotal em 29/12/2026: 0/67 — nenhum antivírus detectou ameaça.**

- **Versão:** 1.5
- **Tamanho do APK:** 464.677 bytes
- **SHA-256:** `e8b1ec0d93c5ebf435094443da8a20de7e4f2603efa6f11a435c027e65ea5900`
- **Conferir no VirusTotal:** https://www.virustotal.com/gui/file/e8b1ec0d93c5ebf435094443da8a20de7e4f2603efa6f11a435c027e65ea5900

![Resultado do VirusTotal — DJ ROBY MIX v1.5: 0/67](https://lubertomzk.neocities.org/guia-android/assets/virustotal-dj-roby-mix.png)

[Relatório completo no VirusTotal](https://www.virustotal.com/gui/file/e8b1ec0d93c5ebf435094443da8a20de7e4f2603efa6f11a435c027e65ea5900)

> Baixe só dos links oficiais e confira se o tamanho e o SHA-256 batem com os acima.

**App By Lubertomzk**

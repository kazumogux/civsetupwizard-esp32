# CivSetupWizard - ESP32

[English](README.md) | [日本語](README.ja.md) | [Español](README.es.md) | [中文](README.zh.md) | Português | [한국어](README.ko.md)

**Versão v1.1.1**

O CivSetupWizard - ESP32 é um assistente de instalação para Windows para
instalar o kaiHEN em um Switch 2 (FW 23.0.1) usando o Civ VII. É necessário
uma placa ESP32-S3 e um cartão microSD. Não é uma ferramenta só de PC.

> O ESP32 entra no lobby sem fio do Civ VII e instala o save do autoloader.

Ele guia você por: gravar o Civ-Autoloader em um ESP32-S3 N16R8 pela porta
COM, configurações do console, preparação do cartão SD, instalação do save
do autoloader (o ESP32 entra no lobby sem fio do Civ VII — sem digitar no
teclado, então o layout JIS/US e modelos só do Japão não importam),
instalação de homebrew (.nro) e ativação opcional do exFAT.

- SO: Windows 10 / 11 (64 bits)
- Idioma da interface: **日本語 / English / Español / 中文 / Português / 한국어**
  (detectado automaticamente do idioma de exibição do Windows, trocável no app)

> Nota: esta tradução é automática (machine translation) e ainda não foi
> revisada por um falante nativo. Correções são bem-vindas.

## Capturas de tela

<img src="docs/screenshots/pt-1.png" alt="1 Leia antes" width="49%"> <img src="docs/screenshots/pt-3.png" alt="3 Gravar" width="49%">

<img src="docs/screenshots/pt-5.png" alt="5 SD card" width="49%"> <img src="docs/screenshots/pt-10.png" alt="10 Express" width="49%">

## ⚠️ Leia isto primeiro

- **Somente Nintendo Switch 2 na versão de sistema 23.0.1.** Não funciona em
  outras versões.
- Modificar o console pode violar os termos de serviço da Nintendo. **Seu
  console ou conta pode ser banido.**
- **Mantenha o Switch offline** durante e depois do processo (sem eShop,
  jogo online ou atualizações de sistema).
- **Tudo é por sua conta e risco.** O autor não se responsabiliza por danos
  ou perda de dados.
- Esta ferramenta **não cria seu próprio exploit ou payload**. Ela grava o
  pacote oficial do [SeanHeuc/Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader)
  para ESP32. A lista de versões na primeira página é buscada no GitHub, da
  mais nova para a mais antiga, e a combinação mais nova é sempre selecionada
  automaticamente (você pode mudá-la só naquela vez; a escolha não é salva, e
  na próxima abertura volta para a mais nova). A primeira página também mostra
  a combinação instalada da vez anterior. Os downloads são verificados
  com o digest SHA-256 da API do GitHub e o `SHA256SUMS` do zip. O firmware não vem incluído (o transporte LDN do ESP32 é
  GPL-3.0-only/AGPL-3.0; os textos de licença estão em
  `third_party/Civ-Autoloader/`). Também funciona selecionar o pacote
  manualmente.
- A página de instalação **sobrescreve o save atual do Civ VII do usuário** sem backup
  automático. Use um usuário separado, sem progresso. Apagar o save restaura
  o console, e reinstalar funciona quantas vezes quiser.
- **O kaiHEN não vem incluído**, mas o assistente baixa a versão escolhida
  (as versões oficiais da ouncebrew e do fork SeanHeuc/kaihen são misturadas
  da mais nova para a mais antiga; verificada com o digest SHA-256 da API do
  GitHub) e instala em um
  cartão SD removível. Uma pasta `kaihen/` existente é movida com data/hora;
  unidades de sistema/rede são bloqueadas. A formatação FAT32 está
  disponível na página de preparação do SD, com confirmação explícita (apaga o cartão inteiro).
- **O prod.keys deve ser seu** (extraído do seu Switch 1). Só as quatro
  chaves LDN são lidas e gravadas na partição de chaves do ESP32; os valores
  das chaves nunca aparecem na tela, em logs ou arquivos — mas ficam
  **armazenados em texto puro no ESP32**. Apague a placa por completo antes
  de passá-la a outra pessoa.
- Sem recursos de pirataria, backup de jogos, dump de NAND ou tickets.
- O instalador de exFAT não vem incluído, não é redistribuído nem baixado
  automaticamente. Baixe você mesmo o anexo do GBAtemp do
  [AIO NX2 Local Updater v1.0.1](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/),
  extraia e selecione `SWITCH2_INSTALLER/SD_CARD/switch/nx2-exfat-installer.nro`
  como arquivo dessa pasta no assistente. Firmware da Nintendo e prod.keys
  nunca são incluídos, baixados ou descriptografados por esta ferramenta.
- **Verificado em hardware real (2026-12-09/10, Switch 2 / 23.0.1 do
  desenvolvedor):** gravação do ESP32, preparação do SD (incluindo
  formatação FAT32), instalação do save, boot do kaiHEN (a corrida do FS
  falhou 4 vezes → reiniciar o console → sucesso na 5ª tentativa; o
  Civ-Autoloader é beta e a taxa de sucesso é baixa) e ativação do exFAT
  pela rota SD.

## O que você precisa (por finalidade)

Tudo que não estiver marcado como "download automático" você precisa
preparar. prod.keys e firmware de Switch 1/2 nunca são incluídos nem
baixados automaticamente.

**1. Gravação do ESP32 (página de gravação)**

- PC com Windows (seu)
- Placa ESP32-S3 **N16R8** (16MB de flash / 8MB de PSRAM OPI) e cabo USB de
  dados (seus)
- prod.keys (seu, extraído do seu Switch 1; também usado para o exFAT abaixo)
- Zip oficial do pacote Civ-Autoloader para ESP32 (download automático, ou
  selecione manualmente)

**2. Instalação SD / kaiHEN (páginas de preparação do SD e de instalação)**

- Switch 2 na versão de sistema 23.0.1 (seu)
- Cartucho do Civ VII (versão de Switch 1, físico 1.0.0) (seu)
- Cartão microSD (seu; um microSD FAT32 comum se o exFAT ainda não estiver
  ativado)
- kaiHEN (download automático; instalado no cartão SD na página de preparação do SD)

**3. Ativação do exFAT (opcional; colocado na página de arquivos exFAT, executado na página exFAT)**

- `nx2-exfat-installer.nro` do AIO NX2 Local Updater v1.0.1
  (forneça você mesmo a partir da sua pasta AIO baixada — nunca incluído/
  redistribuído/baixado automaticamente)
- prod.keys (seu, o mesmo de cima)
- Dump de firmware do Switch 1 `nx1_fw/` (seu; não incluído nem baixado
  automaticamente)
- Firmware 23.0.1 do Switch 2 `firmwares/NX2_23_0_1/` (seu, como arquivos;
  não incluído nem baixado automaticamente)
- Cartão microSD Express (seu)

| Download | Arquivo | Precisa de |
| --- | --- | --- |
| Leve | `CivSetupWizard-ESP32-v1.1.1-win-x64.zip` (~0,6 MB) | .NET 8 Desktop Runtime |
| Autossuficiente | `CivSetupWizard-ESP32-v1.1.1-win-x64-self-contained.zip` (~63 MB) | nada |

Os dois zips incluem `third_party/Civ-Autoloader/` (licenças e avisos de
terceiros). Nenhum contém firmware ou kaiHEN. Na dúvida, baixe o maior
(autossuficiente).

## Uso

Extraia e execute `CivSetupWizard.exe`. Na página 1 você escolhe um
curso — instalação completa, ou apenas recolocação Express — junto com
as opções aplicáveis (ESP32 já gravado, ativação do exFAT sim/não, rota
SD ou FTP). O assistente mostra apenas as páginas de que o seu curso
precisa: de 3 a 10 passos, numerados na tela conforme o curso, sem
páginas vazias de passagem. Páginas com requisitos mostram no topo uma
barra com o que ainda falta. As páginas, na ordem em que podem
aparecer:

1. **Aviso / curso** — o que a ferramenta faz e os avisos; marque o
   consentimento para continuar. Em uma instalação completa, esta página
   também reúne as opções do curso: ESP32 já gravado (pula a página de
   gravação), ativação do exFAT sim/não e a rota de colocação — SD ou FTP
   (na seção de detalhes recolhida). Se o kaiHEN já estiver instalado e
   você só quiser recolocá-lo em um cartão Express, marque "Já instalado
   — só recolocar o kaiHEN no cartão Express" (ativado após o
   consentimento) e o botão Avançar pula direto para a página Express.
2. **Preparação** — o que você precisa, agrupado por finalidade (acima).
3. **Gravação** — escolha a porta COM (detectada automaticamente), o pacote
   oficial (download automático ou manual) e o prod.keys. Uma lista mostra o
   que falta. A gravação apaga os intervalos usados, escreve as imagens e o
   blob de chaves e verifica o MD5. Placas já gravadas podem pular este passo.
4. **Configurações do console** — atualização automática DESLIGADA, envio de
   relatórios de erro DESLIGADO e 90DNS (só se o console tiver um perfil de
   conexão Wi-Fi; se não tiver nenhum, não precisa configurar DNS). Inclui a
   explicação do ponto de acesso offline N-Hole do ESP32.
5. **Preparação do SD** — baixa o kaiHEN e instala no cartão SD (formatação
   FAT32 disponível com confirmação explícita). A colocação do homebrew e
   dos arquivos de exFAT segue a rota escolhida na página 1: **rota
   cartão SD** (padrão, recomendada — os apps que você escolher no diálogo
   de seleção (busca / filtro por categoria / selecionar tudo) são
   colocados junto com o kaiHEN aqui, e os arquivos de exFAT são colocados
   em seguida na página de arquivos exFAT) ou **rota FTP** (apps e
   arquivos de exFAT são enviados depois, nas páginas de apps e exFAT;
   exige console e PC no AP N-Hole, ou LAN doméstica com 90DNS).
6. **Arquivos exFAT (opcional)** — rota SD: escolha **"Ativar o exFAT"** no
   topo para colocar o instalador de exFAT e seus arquivos/pastas
   (`prod.keys` / `nx1_fw/` / `firmwares/NX2_23_0_1/`) no cartão SD. Cada
   item é uma linha de rótulo + caminho + **Procurar…** (escolha o instalador
   manualmente da sua pasta AIO baixada; ele nunca é baixado
   automaticamente). A página verifica o próprio cartão e mostra **○**
   (presente) / **×** (ausente) por item, antes e depois de colocar;
   selecionar um arquivo não o coloca — aperte o botão de colocar. Escolha
   "Não ativar / o console já tem o exFAT ativado" para deixar a página
   cinza e continuar sem colocar (em um console já ativado, recoloque na
   página Express). A unidade escolhida na página de preparação do SD é
   mantida aqui. Rota FTP: as mesmas duas opções no topo; aqui é só
   orientação, a seleção e o envio acontecem na página exFAT.
7. **Instalação** — insira o cartão SD preparado (um microSD comum mostra um
   aviso "somente microSD Express"; isso não é defeito — aperte HOME para
   fechar e não formate o cartão no console). Mantenha o console offline
   (rádio Wi-Fi ligado, mas não entre no seu Wi-Fi doméstico), abra o
   Civ VII → Multijogador → Sem fio → Criar jogo → hospede o lobby. O Civ VII
   roda muito devagar offline; isso é normal. Confira se "N-Hole" aparece na
   lista de Wi-Fi de um celular/PC (se não, reconecte o USB ou aperte RST) e
   aperte o botão BOOT do ESP32 uma vez. Quando o console mostrar
   `Install finished`, feche o Civ VII por completo, reinicie e escolha
   Carregar jogo para iniciar o kaiHEN. Uma tela vermelha `Failed` /
   `STATE IS SAFE TO RESTART` não é defeito: feche o Civ VII por completo,
   reinicie e carregue o jogo de novo (pode levar várias tentativas;
   reiniciar o console ajuda). Na rota SD você pode desconectar o ESP32 após
   o `Install finished`; na rota FTP/N-Hole mantenha-o ligado até o envio
   terminar.
8. **Apps** (somente rota FTP) — escolha o software da lista (atualizada
   automaticamente ao abrir a página de preparação do SD ou a Express;
   aqui só atualização manual; a listagem usa só a internet do PC, sem
   precisar do IP do Switch) e envie para `sdcard/switch` pelo FTP do
   ounceshell (IP digitado manualmente). Na rota SD esta página não
   aparece; os apps são colocados na página de preparação do SD.
9. **exFAT (opcional)** — rota SD: mostra o que foi colocado e os passos no
   console. Rota FTP: envia o instalador e os arquivos/pastas juntos.
   No console: ative o modo avião, abra o nx2-exfat-installer pelo hbmenu e
   escolha nesta ordem:
   1. Em **Available actions**, aperte **[A] Install exFAT / Firmware from
      SD (100% offline)** (não escolha [X] LAN).
   2. Quando perguntar **"Transfer OK! Apply now via the official
      updater?"**, aperte **[A] Confirm** (não [B] Cancel).
   3. Quando vir **"SUCCESS! BootImagePackageExFat flashed... Reboot
      Switch 2 to enable exFAT!"**, aperte **[+] Exit** e reinicie o
      console. Não aperte [A] de novo ao voltar ao menu (mostra um erro
      vermelho `Receive failed` e confunde).
   Depois de reiniciar, confira offline se o cartão microSD Express é
   reconhecido.
   **Nota**: após ativar o exFAT, ao trocar para o cartão microSD Express,
   copie TODO o conteúdo do microSD usado na instalação (`kaihen/`,
   `switch/`, `hbmenu.nro`, tudo) para o cartão Express — se ele estiver
   vazio, o kaiHEN não inicia. O Civ VII também pode demorar do início até
   o menu responder; isso é normal, e o modo avião pode deixar um pouco
   mais rápido.
10. **Express (opcional)** — após ativar o exFAT, recoloque só o conjunto do
    kaiHEN e os apps escolhidos no cartão microSD Express (exFAT, sem
    formatar) e verifique o conteúdo do cartão (○/×). Os apps são
    escolhidos no mesmo diálogo de seleção da página de preparação do SD
    (a mesma lista e seleções, atualizada automaticamente ao abrir); os
    apps escolhidos são colocados na mesma ação de recolocar. Um cartão
    Express vazio não inicia o kaiHEN; copiar todo o microSD de instalação
    à mão também funciona.
11. **Concluído** — como iniciar daqui em diante (Civ VII → Carregar jogo →
    kaiHEN → segure R em um jogo para o hbmenu; apague o save para desfazer).

### Idioma e configurações

- O idioma da interface é detectado automaticamente do Windows (japonês /
  espanhol / chinês / português / coreano, senão inglês) e pode ser trocado
  no menu suspenso de idioma do cabeçalho.
- Configurações e cache ficam em `%APPDATA%\CivSetupWizard\`
  (`settings.json` — idioma, só o caminho do prod.keys, rota de colocação;
  `cache\` — pacotes baixados). Apagá-los não afeta o console nem uma placa
  já gravada.

## Compilação

```bash
dotnet build src/CivSetupWizard/CivSetupWizard.csproj -c Release
dotnet run --project tests/CivSetup.Core.Tests/CivSetup.Core.Tests.csproj -c Release
```

## Créditos

- [Civ-Autoloader](https://github.com/SeanHeuc/Civ-Autoloader) (SeanHeuc) —
  instalador ESP32 e save do autoloader. Avisos de licença em
  `third_party/Civ-Autoloader/`.
- kaiHEN (fork do SeanHeuc) — o HEN no console.
- [AIO NX2 Local Updater](https://gbatemp.net/threads/updating-a-switch-2-to-23-0-1-from-a-modded-switch-1.686892/)
  (JmpCallPoo) — origem do instalador de exFAT (nx2-exfat-installer.nro).
- CivSwitch / CivSwitchFS (Gezine) — o mecanismo original no qual isto se
  baseia.

## Licença

GPL-2.0. Veja [LICENSE](LICENSE).

Esta ferramenta não é uma ferramenta oficial de nenhum dos projetos acima.

## Isenção de responsabilidade

Esta é uma ferramenta auxiliar para fins educacionais/de pesquisa. O autor
não se responsabiliza por danos causados pelo uso. Não há intenção de
infringir marcas ou direitos autorais da Nintendo ou de qualquer detentor
de direitos, e ela não contém nenhum recurso para obter ou distribuir
cópias de jogos.

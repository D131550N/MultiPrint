<div align="center">

<img src="docs/images/icone.png" alt="Ícone do MultiPrint" width="112">

# MultiPrint

**Imprima vários PDFs, imagens e documentos de uma vez, direto do botão direito do Windows.**<br>
Sem limite de arquivos ou de páginas, sem Adobe Reader, do Windows 7 ao Windows 11.

[![Baixar](https://img.shields.io/badge/Baixar-MultiPrint-1E63D6?style=for-the-badge)](https://github.com/D131550N/MultiPrint/releases/latest)
[![Windows 7 · 8.1 · 10 · 11](https://img.shields.io/badge/Windows-7%20%C2%B7%208.1%20%C2%B7%2010%20%C2%B7%2011-0F6CBD?style=for-the-badge)](#baixar-e-instalar)
[![Compilação](https://img.shields.io/github/actions/workflow/status/D131550N/MultiPrint/build.yml?style=for-the-badge&label=compila%C3%A7%C3%A3o)](https://github.com/D131550N/MultiPrint/actions/workflows/build.yml)

<br>

<img src="docs/images/janela-com-arquivos.png" alt="Janela do MultiPrint com 14 arquivos na lista (12 PDFs e 2 fotos, 174 páginas), a impressora colorida com frente e verso e os botões Doe um café e Imprimir" width="100%">

</div>

## Recursos

<table>
<tr>
<td width="50%" valign="top">

**🖱️ Direto do botão direito**<br>
Selecione quantos arquivos quiser no Explorador de Arquivos e escolha **Imprimir com MultiPrint**. Também funciona em pastas (com as subpastas) e no **Enviar para**.

</td>
<td width="50%" valign="top">

**📥 Arraste e solte**<br>
Arraste arquivos ou pastas inteiras para a janela. A lista mostra as páginas e o tamanho de cada arquivo, e a ordem da lista é a ordem de impressão.

</td>
</tr>
<tr>
<td valign="top">

**🖼️ PDFs, imagens e documentos**<br>
PDF, JPG, PNG, GIF, BMP, TIFF (todas as páginas), textos e documentos do Word, Excel e PowerPoint, misturados na mesma lista. Fotos tiradas com o celular saem na posição certa.

</td>
<td valign="top">

**🎚️ Ajustes de cada arquivo**<br>
Orientação, tamanho na folha (ajustar ou preencher) e quantidade de cópias diferentes para cada arquivo: **Alt+Enter** na lista, com a prévia da folha.

</td>
</tr>
<tr>
<td valign="top">

**🎛️ Todas as configurações numa tela só**<br>
Impressora, cópias, frente e verso, cor, papel, bandeja, orientação, tamanho na folha e intervalo de páginas. O botão **Propriedades...** abre as opções do próprio driver.

</td>
<td valign="top">

**♾️ Sem limite de arquivos ou de páginas**<br>
Os arquivos são abertos um de cada vez e as páginas vão uma a uma para a impressora: centenas de arquivos e milhares de páginas não pesam na memória.

</td>
</tr>
<tr>
<td valign="top">

**📄 Não precisa de Adobe Reader**<br>
O leitor de PDF vem junto (PDFium, o mesmo do Google Chrome). Funciona qualquer que seja o seu programa padrão de PDF.

</td>
<td valign="top">

**✅ O lote vai até o fim**<br>
PDFs com senha pedem a senha, arquivos danificados são pulados e o resto é impresso. O botão **Cancelar** interrompe tudo a qualquer momento.

</td>
</tr>
</table>

## Como usar

### 1. Selecione os arquivos e clique com o botão direito

<p align="center">
  <img src="docs/images/menu-de-contexto.png" alt="Catorze arquivos (PDFs e fotos) selecionados no Explorador de Arquivos do Windows 11 e o primeiro menu do botão direito, com o item Imprimir com MultiPrint" width="760">
</p>

Escolha **Imprimir com MultiPrint**: o programa abre com todos os arquivos na lista. Se ele já estiver aberto, os novos arquivos entram na mesma lista. Nas pastas, o item é **Imprimir arquivos com MultiPrint** e inclui as subpastas (PDFs, imagens e documentos; os textos entram se você ligar em **Opções**).

> **No Windows 11**, o item pode aparecer logo no primeiro menu, sem precisar de **Mostrar mais opções** (desde a versão 1.2.0): clique em **Ligar** no aviso azul da janela do MultiPrint (desde a 1.2.1) ou ligue em **Opções** > **Mostrar esses itens logo no primeiro menu do Windows 11**. O Windows pede a permissão de administrador ao ligar e a cada nova versão do MultiPrint. Sem ela, o item fica em **Mostrar mais opções**, como no Windows 10. Depois de ligar, o item aparece nas janelas do Explorador abertas a partir dali.<br>
> <sub>A imagem é do primeiro menu do Windows 11 com a opção ligada, num Windows em inglês; em português, os outros itens do menu aparecem traduzidos.</sub>

### 2. Ou arraste os arquivos para a janela

<p align="center">
  <img src="docs/images/janela-vazia.png" alt="Janela do MultiPrint vazia, com a área para soltar os arquivos e os formatos aceitos" width="100%">
</p>

Abra o MultiPrint e arraste arquivos ou pastas para a área tracejada. Também dá para clicar nela, ou em **Adicionar arquivos** / **Adicionar pasta**, e escolher os arquivos. Use **Subir**, **Descer** e **Ordenar** para mudar a ordem.

### 3. Se quiser, ajuste um arquivo só

<p align="center">
  <img src="docs/images/ajustes-do-arquivo.png" alt="Janela Ajustes do arquivo de uma foto: orientação, tamanho na folha e cópias à esquerda e a prévia da folha à direita" width="660">
</p>

Selecione um ou mais arquivos e aperte **Alt+Enter** (ou clique em **Ajustes do arquivo**) para escolher a orientação, o tamanho na folha e a quantidade de cópias só deles: por exemplo, uma foto que preenche a folha inteira, uma planta em paisagem ou 3 cópias de um contrato no meio do lote. A prévia mostra como a página vai sair, e a coluna **Ajustes** da lista mostra o que mudou.

### 4. Escolha as configurações e clique em Imprimir

<p align="center">
  <img src="docs/images/confirmacao.png" alt="Confirmação antes de imprimir: 14 arquivos, 174 páginas, a impressora, o papel, frente e verso e cor" width="560">
</p>

Antes de começar, um resumo mostra quantos arquivos, páginas e cópias vão para a impressora e quais arquivos ficam de fora (dá para não perguntar mais, em **Opções**).

<table>
<tr>
<td width="50%"><img src="docs/images/imprimindo.png" alt="MultiPrint imprimindo: arquivos já enviados em verde, o arquivo atual em azul e a barra de progresso"></td>
<td width="50%" align="center"><img src="docs/images/concluido.png" alt="Tela de conclusão: impressão enviada, 12 arquivos e 172 páginas, com os botões Abrir a fila da impressora, Limpar a lista e OK"></td>
</tr>
<tr>
<td align="center"><sub>A lista mostra o andamento de cada arquivo.</sub></td>
<td align="center"><sub>No fim, o resumo do que foi enviado.</sub></td>
</tr>
</table>

No fim, uma tela mostra quantos arquivos e páginas foram para a impressora, com atalhos para abrir a fila da impressora e limpar a lista. Se algum arquivo tiver problema (senha, arquivo danificado), ele aparece ali com o motivo.

As escolhas ficam salvas para a próxima vez. Frente e verso, cor, papel e bandeja são guardados para cada impressora; cópias e intervalo de páginas sempre começam em 1 e em "todas", por segurança.

## Formatos

| Formato | Como é impresso |
| --- | --- |
| **PDF** | Pelo leitor que vem junto (PDFium), inclusive com senha e com campos de formulário. |
| **Imagens**: JPG, PNG, GIF, BMP, TIFF, EMF, WMF | Uma página por imagem (no TIFF, todas as páginas). Fotos tiradas com o celular saem na posição certa e as partes transparentes saem brancas. |
| **Textos**: TXT, LOG, CSV | Em letra de tamanho fixo, no papel A4 ou Carta, com quebra das linhas longas. |
| **Documentos**: Word (DOC, DOCX, RTF, ODT), Excel (XLS, XLSX, ODS), PowerPoint (PPT, PPTX, ODP) | Convertidos para PDF pelo **Microsoft Office** ou pelo **LibreOffice** (gratuito) instalado no computador, e impressos como os PDFs. No Excel, a planilha larga demais para o papel sai deitada e, se ainda não couber, reduzida para caber na largura (as planilhas com ajuste de impressão próprio ficam como estão). |

Sem o Office e sem o LibreOffice, os documentos aparecem na lista com o aviso de que falta o programa, e os outros arquivos são impressos normalmente. A janela **Sobre** (F1) mostra qual conversor está em uso.

## Baixar e instalar

Baixe a versão mais recente na página [**Releases**](https://github.com/D131550N/MultiPrint/releases/latest) e escolha um dos arquivos:

<table>
<tr>
<td width="50%" valign="top">

**💿 Instalador**<br>
<code>MultiPrint-&lt;versão&gt;-instalador.exe</code>

Instala sem pedir senha de administrador (só para o seu usuário). Na primeira tela, dá para escolher instalar para todos os usuários do computador. Remove pelo Painel de Controle.

</td>
<td width="50%" valign="top">

**📦 Versão portátil**<br>
<code>MultiPrint-&lt;versão&gt;-portatil.zip</code>

Extraia a pasta e abra o `MultiPrint.exe`. Na primeira vez, ele adiciona os itens ao menu do botão direito do seu usuário (dá para desligar em **Opções**).

</td>
</tr>
</table>

**Requisitos:** Windows 7 SP1, 8.1, 10 ou 11, de 32 ou 64 bits ou ARM64. Não há mais nada para instalar: o Windows 7 usa o .NET Framework 3.5, que já vem com ele, e o Windows 8.1, 10 e 11 usam o .NET Framework 4, que também já vem com eles.

> 🛡️ O programa não tem assinatura digital paga, então o Windows SmartScreen pode mostrar *"O Windows protegeu o computador"*. Clique em **Mais informações** e depois em **Executar assim mesmo**.

Cada envio ao GitHub também gera os dois arquivos na aba **Actions**, no artefato **MultiPrint** do workflow [Compilar](https://github.com/D131550N/MultiPrint/actions/workflows/build.yml).

## Configurações

| Opção | O que faz |
| --- | --- |
| Cópias / Agrupar cópias | Agrupado: 1,2,3 - 1,2,3. Sem agrupar: 1,1 - 2,2 - 3,3. Se a impressora não fizer as cópias sozinha, o MultiPrint faz (e insere uma página em branco entre as cópias no frente e verso quando o arquivo tem número ímpar de páginas). |
| Papel: Automático | Cada página sai no papel do mesmo tamanho dela (A4, A3, Carta...), se a impressora tiver esse papel. Páginas de outros tamanhos saem no papel padrão, ajustadas. |
| Orientação: Automática | Páginas e fotos deitadas são giradas para aproveitar o papel. |
| Tamanho na folha | *Ajustar à folha* (a página inteira, com margem), *Preencher a folha* (cobre a folha toda e corta o que sobrar, bom para fotos), *Reduzir só páginas grandes* ou *Tamanho real (100%)*. |
| Ajustes do arquivo | **Alt+Enter** na lista: orientação, tamanho na folha e cópias só dos arquivos selecionados; os outros seguem as opções gerais. |
| Páginas | Todas, ou um intervalo que vale para cada arquivo: `1`, `1-3, 5`, `2-` (da 2ª até a última). |
| Envio | *Um trabalho por arquivo*, ou *Um único trabalho* para que impressões de outras pessoas não se misturem às suas na fila. |
| Modo | *Vetorial* (melhor qualidade). Se alguma impressora imprimir páginas em branco, com falhas ou fontes erradas, use *Imagem 300 dpi*. |

## Atalhos e ajuda

<p align="center">
  <img src="docs/images/sobre.png" alt="Janela Sobre: como usar em três passos, atalhos do teclado e informações técnicas" width="540">
</p>

**F1** abre a janela **Sobre**, com o passo a passo, os atalhos do teclado (Ctrl+O adiciona arquivos, Ctrl+P imprime, Alt+Enter abre os ajustes do arquivo...) e as informações técnicas com o botão **Copiar**, para colar num pedido de suporte. Ali também fica **Procurar atualizações**: uma vez por dia o MultiPrint confere no GitHub se há versão nova e mostra um aviso com o link para baixar (dá para desligar em **Opções**).

## Apoie o MultiPrint

<p align="center">
  <img src="docs/images/doacao.png" alt="Janela Doe um café: agradecimento, QR Code do Pix de qualquer valor, chave aleatória e Pix Copia e Cola" width="600">
</p>

O MultiPrint é gratuito, sem propaganda e de código aberto. Se ele ajuda você, o botão **☕ Doe um café**, ao lado do **Imprimir**, mostra um Pix de qualquer valor: é só ler o QR Code com o app do banco, ou copiar a chave ou o Pix Copia e Cola. O Pix já vai identificado como doação do MultiPrint. Obrigado!

Chave Pix aleatória: `dae98f7e-a81b-4833-935c-66db37a34320`

## Ícone

<p align="center">
  <img src="docs/images/icone-tamanhos.png" alt="Ícone do MultiPrint em 128, 64, 48, 32, 24 e 16 pixels" width="584">
</p>

Uma impressora com uma pilha de PDFs, num quadrado azul de cantos arredondados. Cada tamanho do arquivo `.ico` (de 16 a 256 pixels) é desenhado separadamente, com menos detalhes nos menores, para ficar nítido no menu do botão direito, na barra de tarefas e na área de trabalho. O ícone e as imagens acima são gerados pelo [`tools/make-icon.py`](tools/make-icon.py).

## Publicar uma nova versão

O workflow **Publicar Release** (`.github/workflows/release.yml`) compila no Windows, roda o teste automático e publica um Release com o instalador, a versão portátil e a descrição (modelo em `.github/release-template.md`, com os SHA-256 dos arquivos).

1. No GitHub, abra a aba **Actions** e escolha **Publicar Release** na lista à esquerda.
2. Clique em **Run workflow**.
3. Preencha a **Versão** (por exemplo `1.0.1`) ou deixe vazio para usar a do `MultiPrint.csproj`. As **Novidades** são opcionais e aparecem no topo do Release. Marque **versão de teste** para publicar como pré-lançamento.
4. Clique no botão verde **Run workflow**. Em poucos minutos o Release aparece na página **Releases**.

Nada é publicado se a compilação ou o teste falhar, nem se a versão já tiver sido publicada: nesse caso, informe uma versão maior.

## Para desenvolvedores

<details>
<summary><b>Como funciona</b></summary>

- C# / Windows Forms compilado para o **.NET Framework 3.5**; o `MultiPrint.exe.config` declara os runtimes v4.0 e v2.0, então o mesmo executável roda no Windows 7 só com o .NET 3.5 e no Windows 8.1/10/11 com o .NET 4 embutido.
- **PDFium** (compilação [bblanchon/pdfium-binaries](https://github.com/bblanchon/pdfium-binaries) 123.0.6295, escolhida por ainda ser compatível com o Windows 7) para x86, x64 e ARM64; a DLL certa é carregada conforme o processo.
- Impressão pela **GDI** do Windows: cada página é desenhada direto no driver da impressora (vetorial) ou como imagem em faixas de até 32 MB. Os arquivos são abertos um de cada vez e as páginas são enviadas uma a uma, então a memória usada não cresce com o tamanho do lote.
- **Imagens** pelo GDI+ do Windows (com a orientação EXIF das fotos e todas as páginas dos TIFF) e **textos** desenhados pelo próprio MultiPrint, direto no driver da impressora.
- **Documentos do Office**: convertidos para PDF numa pasta temporária (`%TEMP%\MultiPrint`, apagada ao fechar) pelo Microsoft Office, por automação COM sem referência a uma versão específica (Office 2007 SP2 em diante), ou pelo LibreOffice (`soffice --headless --convert-to pdf`, com um perfil próprio). A conversão roda numa fila em segundo plano assim que o documento entra na lista.
- O item do menu usa o método **DropTarget** com um servidor COM local: o Explorador entrega a seleção inteira de uma vez, sem o limite de 15 arquivos dos verbos comuns e sem o limite de tamanho da linha de comando. Ele fica em `SystemFileAssociations\<extensão>` de cada formato, então aparece qualquer que seja o programa padrão do arquivo. O registro é feito em `HKCU` (sem administrador) ou em `HKLM` (instalação para todos os usuários). Com o UAC desligado (ou na conta Administrador), o Explorador roda elevado e o COM só lê registros da máquina; por isso, nesse caso, o servidor COM também é registrado em `HKLM`.
- Quem atende o menu é o **`MultiPrint.Menu.exe`**: o próprio MultiPrint, marcado na compilação para rodar em 32 bits. O Windows o abre quando você clica no item; ele recebe a seleção do Explorador, passa os arquivos para o `MultiPrint.exe` (para a janela que já estiver aberta ou, por um arquivo de lista, para uma nova, sem limite de arquivos) e se fecha. Até a versão 1.1.0 o servidor era o próprio `MultiPrint.exe`, que roda em 64 bits no Windows de 64 bits, e o Windows não aceitava o servidor COM vindo dele (evento 10010 do DCOM): o MultiPrint abria com a lista vazia. De um processo de 32 bits ele é aceito na hora. Já o `MultiPrint.exe` continua em 64 bits porque imprime pelo driver da impressora diretamente: um programa de 32 bits imprime através do `splwow64.exe`, e por ali o "Microsoft Print to PDF" gerou arquivos vazios no teste. Ao registrar o menu, a versão 1.1.1 apaga o registro de 64 bits deixado pelas anteriores. O teste [`tools/tests/menu-de-contexto.ps1`](tools/tests/menu-de-contexto.ps1) confere tudo isso num Windows real, a cada mudança no código.
- **Primeiro menu do Windows 11**: ali o Windows 11 só mostra comandos de programas com identidade de pacote (MSIX); itens do registro, como o de cima, ficam em **Mostrar mais opções**. Por isso o MultiPrint traz um pacote de identidade ([`installer/menu-windows-11`](installer/menu-windows-11/AppxManifest.xml)) que não instala arquivo nenhum, só aponta para a pasta do próprio MultiPrint, e um comando pequeno em C++ ([`src/MultiPrint.Shell`](src/MultiPrint.Shell/MultiPrintShell.cpp), uma DLL com `IExplorerCommand`, sem dependências) que o Explorador carrega ao abrir o menu. O item só aparece quando a seleção tem algum arquivo que o MultiPrint imprime, e o clique entrega os caminhos ao `MultiPrint.exe` por um arquivo de lista. O pacote é registrado só para o seu usuário (`Add-AppxPackage -ExternalLocation`) quando você liga a opção em **Opções**, e sai quando você a desliga ou desinstala o programa. Com ele ligado, o item do registro fica escondido (`ProgrammaticAccessOnly`), porque **Mostrar mais opções** também mostra o do pacote: assim ele não aparece duas vezes. O comando pede ao Explorador que abra o `MultiPrint.exe`: assim ele roda fora do pacote e não fecha junto quando o pacote sai. No Windows 7, 8.1 e 10 nada disso é usado.
- O Windows só instala pacotes assinados por um certificado em que o computador inteiro confia. Em vez de um certificado pago, cada versão é assinada na compilação por um certificado criado só para ela, e a chave privada é jogada fora logo depois da assinatura ([`build/build-menu-windows-11.ps1`](build/build-menu-windows-11.ps1)): ninguém, nem o autor, consegue assinar outra coisa com ele. Confiar nele só para o seu usuário não basta (o Windows recusa o pacote), e pô-lo entre os certificados do computador (`Cert:\LocalMachine\TrustedPeople`) exige administrador. Por isso o instalador não faz isso: ao ligar a opção, o MultiPrint roda uma cópia de si mesmo como administrador (`--trust-menu-certificate`), que confia só na parte pública que está na pasta dele (`menu-windows-11\MultiPrint.cer`) e tira os certificados de versões anteriores. Cada versão tem um certificado novo, então depois de atualizar a janela principal avisa que falta a permissão; até lá, o pacote da versão anterior continua funcionando. Ao desligar a opção, o certificado fica: sem a chave privada, ele não serve para assinar mais nada.
- Uma só janela: um segundo `MultiPrint.exe` repassa os arquivos para a janela aberta (mutex + pipe nomeado).
- **Versões novas**: o MultiPrint abre `github.com/D131550N/MultiPrint/releases/latest`, que o GitHub responde com um redirecionamento para a página da versão mais recente; o endereço basta, a página nem é baixada. A API do GitHub só entra quando a página não responde: sem login ela atende 60 consultas por hora de cada endereço de internet, e numa rede de empresa ou no endereço que o provedor divide entre vários clientes outros programas gastam esse limite. Até a versão 1.2.0 a API era o único caminho, e a procura falhava com "(403) Proibido".
- Configurações: `%APPDATA%\MultiPrint\MultiPrint.ini`. Registro de eventos: `%LOCALAPPDATA%\MultiPrint\MultiPrint.log`.

</details>

<details>
<summary><b>Linha de comando</b></summary>

```
MultiPrint.exe [arquivos ou pastas...]
MultiPrint.exe --register [--all-users] [--no-folders] [--no-sendto] [--windows11-menu | --no-windows11-menu] [--silent]
MultiPrint.exe --unregister [--all-users] [--silent]
```

</details>

<details>
<summary><b>Compilar</b></summary>

Requisitos: [.NET SDK](https://dotnet.microsoft.com/download) 6 ou mais novo (compila o projeto .NET Framework 3.5 em qualquer sistema) e, para o instalador, o [Inno Setup 6](https://jrsoftware.org/isdl.php). Para o item no primeiro menu do Windows 11 também é preciso, no Windows, o Visual Studio 2022 ou as Build Tools com as ferramentas de C++ (x64 e ARM64) e o Windows SDK.

Windows (gera `dist\MultiPrint-<versão>-portatil.zip` e, se o Inno Setup estiver instalado, o instalador):

```
powershell -ExecutionPolicy Bypass -File build\build-release.ps1
```

Opções: `-Version 1.2.3` troca a versão (o padrão é a do `src\MultiPrint\MultiPrint.csproj`), `-Iscc caminho\ISCC.exe` escolhe o Inno Setup e `-SemMenuWindows11` compila sem o item do primeiro menu do Windows 11 (para quem não tem o Visual C++). O `build\get-innosetup.ps1` baixa o Inno Setup 6.4.1, a versão usada nos testes e compatível com o Windows 7, sem instalar nada, e mostra o caminho do `ISCC.exe`.

Linux (sem o item do primeiro menu do Windows 11; o instalador é gerado pelo Wine quando a variável `ISCC` aponta para o `ISCC.exe`):

```
build/build-release.sh
```

O `build/fetch-pdfium.*` baixa o PDFium do NuGet e confere o SHA-256 antes de copiar as DLLs para `lib/pdfium`.

</details>

<details>
<summary><b>Teste automático</b></summary>

```
python tests/make-test-pdfs.py pdfs-de-teste
dotnet build tests/MultiPrint.SmokeTest -c Release
tests/MultiPrint.SmokeTest/bin/Release/MultiPrint.SmokeTest.exe pdfs-de-teste saida [impressora] [--spool | --no-printer]
```

Testa intervalos de páginas, coleta de pastas, leitura dos PDFs (senha, arquivo corrompido, tamanhos, transparência), imagens (foto girada pelo EXIF, PNG transparente, TIFF de 3 páginas), textos, prévias, posição na folha, o código Pix e imprime em arquivo: papel automático, modo imagem, cópias agrupadas com frente e verso, 300 páginas, arquivo com senha e arquivo corrompido no meio do lote, e imagens, texto e PDF com orientação, tamanho e cópias diferentes por arquivo, além de conferir se o pacote do primeiro menu do Windows 11 lista exatamente os formatos que o MultiPrint abre. Com `--spool`, também envia trabalhos reais para a fila da impressora. O workflow `.github/workflows/build.yml` roda isso no Windows a cada envio ao GitHub.

</details>

<details>
<summary><b>Capturas de tela do README</b></summary>

As telas de `docs/images` são capturadas num Windows de verdade pelo workflow **Capturas de tela** (`.github/workflows/screenshots.yml`). Ele roda quando algo em `tools/screenshots` muda e também pode ser iniciado na aba **Actions** (**Run workflow**):

1. compila o MultiPrint, com o item do primeiro menu do Windows 11, e gera 12 PDFs e 2 fotos de exemplo (`make-demo-pdfs.py`);
2. instala uma impressora de demonstração colorida, com frente e verso e três bandejas (`impressora-demo.ppd`); os trabalhos vão para a porta `NUL:` e são descartados;
3. liga o item no primeiro menu do Windows 11, abre o MultiPrint e o Explorador de Arquivos e captura cada etapa (`capture.ps1`, com a ajuda do `Shot.cs`);
4. arredonda os cantos e acrescenta a sombra (`frame.py`).

As imagens prontas ficam na pasta `prontas` do artefato **capturas-de-tela**: é só copiá-las para `docs/images`. As imagens do ícone saem de `python3 tools/make-icon.py --docs docs/images`.

</details>

<details>
<summary><b>Estrutura</b></summary>

```
src/MultiPrint/
  Program.cs              entrada, linha de comando, instância única
  UI/                     janela principal, opções, ajustes do arquivo, senha, lista, área de soltar e "Doe um café"
  Printing/               motor de impressão (GDI), DEVMODE, papéis, layout, imagens, textos e conversão do Office
  Pdf/                    acesso ao PDFium
  Shell/                  menu do botão direito (COM DropTarget, MultiPrint.Menu.exe, primeiro menu do Windows 11), Enviar para, instância única
  Core/                   configurações, registro de eventos, intervalos de páginas, coleta de arquivos
src/MultiPrint.Shell/     comando do primeiro menu do Windows 11 (MultiPrint.Shell.dll, C++)
installer/MultiPrint.iss  instalador (Inno Setup)
installer/menu-windows-11 pacote de identidade do primeiro menu do Windows 11 (AppxManifest.xml e logotipos)
build/                    scripts de build, download do PDFium e do Inno Setup, versão e notas do Release
.github/                  workflows (build, "Publicar Release" e capturas de tela) e modelo do Release
docs/LEIA-ME.txt          instruções que vão junto com o programa
docs/images/              ícone e capturas de tela do README
tests/                    PDFs de teste e teste automático
tools/make-icon.py        gera o ícone (e as imagens do ícone para o README)
tools/pix/                gera o código Pix e o QR Code do "Doe um café"
tools/screenshots/        capturas de tela automáticas num Windows de verdade
```

</details>

## Componentes de terceiros

PDFium (BSD-3-Clause), compilado por bblanchon/pdfium-binaries (Apache-2.0). Os textos das licenças estão em [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) e vão junto com o programa.

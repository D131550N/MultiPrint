<div align="center">

<img src="docs/images/icone.png" alt="Ícone do MultiPrint" width="112">

# MultiPrint

**Imprima vários PDFs de uma vez, direto do botão direito do Windows.**<br>
Sem limite de arquivos ou de páginas, sem Adobe Reader, do Windows 7 ao Windows 11.

[![Baixar](https://img.shields.io/badge/Baixar-MultiPrint-1E63D6?style=for-the-badge)](https://github.com/D131550N/MultiPrint/releases/latest)
[![Windows 7 · 8.1 · 10 · 11](https://img.shields.io/badge/Windows-7%20%C2%B7%208.1%20%C2%B7%2010%20%C2%B7%2011-0F6CBD?style=for-the-badge)](#baixar-e-instalar)
[![Compilação](https://img.shields.io/github/actions/workflow/status/D131550N/MultiPrint/build.yml?style=for-the-badge&label=compila%C3%A7%C3%A3o)](https://github.com/D131550N/MultiPrint/actions/workflows/build.yml)

<br>

<img src="docs/images/janela-com-arquivos.png" alt="Janela do MultiPrint com 12 PDFs na lista (172 páginas), a impressora colorida com frente e verso e o botão Imprimir" width="100%">

</div>

## Recursos

<table>
<tr>
<td width="50%" valign="top">

**🖱️ Direto do botão direito**<br>
Selecione quantos PDFs quiser no Explorador de Arquivos e escolha **Imprimir com MultiPrint**. Também funciona em pastas (com as subpastas) e no **Enviar para**.

</td>
<td width="50%" valign="top">

**📥 Arraste e solte**<br>
Arraste PDFs ou pastas inteiras para a janela. A lista mostra as páginas e o tamanho de cada arquivo, e a ordem da lista é a ordem de impressão.

</td>
</tr>
<tr>
<td valign="top">

**🎛️ Todas as configurações numa tela só**<br>
Impressora, cópias, frente e verso, cor, papel, bandeja, orientação, ajuste à página e intervalo de páginas. O botão **Propriedades...** abre as opções do próprio driver.

</td>
<td valign="top">

**♾️ Sem limite de arquivos ou de páginas**<br>
Os PDFs são abertos um de cada vez e as páginas vão uma a uma para a impressora: centenas de arquivos e milhares de páginas não pesam na memória.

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

### 1. Selecione os PDFs e clique com o botão direito

<p align="center">
  <img src="docs/images/menu-de-contexto.png" alt="Doze PDFs selecionados no Explorador de Arquivos e o menu do botão direito com o item Imprimir com MultiPrint" width="760">
</p>

Escolha **Imprimir com MultiPrint**: o programa abre com todos os arquivos na lista. Se ele já estiver aberto, os novos arquivos entram na mesma lista. Nas pastas, o item é **Imprimir PDFs com MultiPrint** e inclui as subpastas.

> **No Windows 11**, o item fica no menu completo: clique em **Mostrar mais opções** no fim do menu, ou segure **Shift** enquanto clica com o botão direito.<br>
> <sub>A imagem é de um Windows em inglês; em português, os outros itens do menu aparecem traduzidos.</sub>

### 2. Ou arraste os arquivos para a janela

<p align="center">
  <img src="docs/images/janela-vazia.png" alt="Janela do MultiPrint vazia, com a área para soltar os arquivos PDF" width="100%">
</p>

Abra o MultiPrint e arraste PDFs ou pastas para a área tracejada. Também dá para clicar nela, ou em **Adicionar PDFs** / **Adicionar pasta**, e escolher os arquivos. Use **Subir**, **Descer** e **Ordenar** para mudar a ordem.

### 3. Escolha as configurações e clique em Imprimir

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
| Orientação: Automática | Páginas deitadas são giradas para aproveitar o papel. |
| Tamanho | Ajustar à página, reduzir só páginas grandes ou tamanho real (100%). |
| Páginas | Todas, ou um intervalo que vale para cada arquivo: `1`, `1-3, 5`, `2-` (da 2ª até a última). |
| Envio | *Um trabalho por arquivo*, ou *Um único trabalho* para que impressões de outras pessoas não se misturem às suas na fila. |
| Modo | *Vetorial* (melhor qualidade). Se alguma impressora imprimir páginas em branco, com falhas ou fontes erradas, use *Imagem 300 dpi*. |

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
- O item do menu usa o método **DropTarget** com um servidor COM local: o Explorador entrega a seleção inteira de uma vez, sem o limite de 15 arquivos dos verbos comuns e sem o limite de tamanho da linha de comando. Ele fica em `SystemFileAssociations\.pdf`, então aparece qualquer que seja o programa padrão de PDF. O registro é feito em `HKCU` (sem administrador) ou em `HKLM` (instalação para todos os usuários). Com o UAC desligado (ou na conta Administrador), o Explorador roda elevado e o COM só lê registros da máquina; por isso, nesse caso, o servidor COM também é registrado em `HKLM`.
- Uma só janela: um segundo `MultiPrint.exe` repassa os arquivos para a janela aberta (mutex + pipe nomeado).
- Configurações: `%APPDATA%\MultiPrint\MultiPrint.ini`. Registro de eventos: `%LOCALAPPDATA%\MultiPrint\MultiPrint.log`.

</details>

<details>
<summary><b>Linha de comando</b></summary>

```
MultiPrint.exe [arquivos ou pastas...]
MultiPrint.exe --register [--all-users] [--no-folders] [--no-sendto] [--silent]
MultiPrint.exe --unregister [--all-users] [--silent]
```

</details>

<details>
<summary><b>Compilar</b></summary>

Requisitos: [.NET SDK](https://dotnet.microsoft.com/download) 6 ou mais novo (compila o projeto .NET Framework 3.5 em qualquer sistema) e, para o instalador, o [Inno Setup 6](https://jrsoftware.org/isdl.php).

Windows (gera `dist\MultiPrint-<versão>-portatil.zip` e, se o Inno Setup estiver instalado, o instalador):

```
powershell -ExecutionPolicy Bypass -File build\build-release.ps1
```

Opções: `-Version 1.2.3` troca a versão (o padrão é a do `src\MultiPrint\MultiPrint.csproj`) e `-Iscc caminho\ISCC.exe` escolhe o Inno Setup. O `build\get-innosetup.ps1` baixa o Inno Setup 6.4.1, a versão usada nos testes e compatível com o Windows 7, sem instalar nada, e mostra o caminho do `ISCC.exe`.

Linux (o instalador é gerado pelo Wine quando a variável `ISCC` aponta para o `ISCC.exe`):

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

Testa intervalos de páginas, coleta de pastas, leitura dos PDFs (senha, arquivo corrompido, tamanhos, transparência) e imprime em arquivo: papel automático, modo imagem, cópias agrupadas com frente e verso, 300 páginas, arquivo com senha e arquivo corrompido no meio do lote. Com `--spool`, também envia trabalhos reais para a fila da impressora. O workflow `.github/workflows/build.yml` roda isso no Windows a cada envio ao GitHub.

</details>

<details>
<summary><b>Capturas de tela do README</b></summary>

As telas de `docs/images` são capturadas num Windows de verdade pelo workflow **Capturas de tela** (`.github/workflows/screenshots.yml`). Ele roda quando algo em `tools/screenshots` muda e também pode ser iniciado na aba **Actions** (**Run workflow**):

1. compila o MultiPrint e gera 12 PDFs de exemplo (`make-demo-pdfs.py`);
2. instala uma impressora de demonstração colorida, com frente e verso e três bandejas (`impressora-demo.ppd`); os trabalhos vão para a porta `NUL:` e são descartados;
3. abre o MultiPrint e o Explorador de Arquivos e captura cada etapa (`capture.ps1`, com a ajuda do `Shot.cs`);
4. arredonda os cantos e acrescenta a sombra (`frame.py`).

As imagens prontas ficam na pasta `prontas` do artefato **capturas-de-tela**: é só copiá-las para `docs/images`. As imagens do ícone saem de `python3 tools/make-icon.py --docs docs/images`.

</details>

<details>
<summary><b>Estrutura</b></summary>

```
src/MultiPrint/
  Program.cs              entrada, linha de comando, instância única
  UI/                     janela principal, opções, senha, lista e área de soltar
  Printing/               motor de impressão (GDI), DEVMODE, papéis, layout das páginas
  Pdf/                    acesso ao PDFium
  Shell/                  menu do botão direito (COM DropTarget), Enviar para, instância única
  Core/                   configurações, registro de eventos, intervalos de páginas, coleta de arquivos
installer/MultiPrint.iss  instalador (Inno Setup)
build/                    scripts de build, download do PDFium e do Inno Setup, versão e notas do Release
.github/                  workflows (build, "Publicar Release" e capturas de tela) e modelo do Release
docs/LEIA-ME.txt          instruções que vão junto com o programa
docs/images/              ícone e capturas de tela do README
tests/                    PDFs de teste e teste automático
tools/make-icon.py        gera o ícone (e as imagens do ícone para o README)
tools/screenshots/        capturas de tela automáticas num Windows de verdade
```

</details>

## Componentes de terceiros

PDFium (BSD-3-Clause), compilado por bblanchon/pdfium-binaries (Apache-2.0). Os textos das licenças estão em [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) e vão junto com o programa.

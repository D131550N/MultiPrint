# MultiPrint

Imprime **vários PDFs de uma só vez** no Windows 7 SP1, 8.1, 10 e 11, sem limite de arquivos ou de páginas.

- **Menu do botão direito**: selecione quantos PDFs quiser no Explorador de Arquivos, clique com o botão direito e escolha **Imprimir com MultiPrint**. Funciona com qualquer programa padrão de PDF (Edge, Adobe, etc.). Também há **Imprimir PDFs com MultiPrint** nas pastas (pega as subpastas) e o item em **Enviar para**.
- **Janela própria**: arraste PDFs ou pastas para a janela, ou clique em *Adicionar PDFs* / *Adicionar pasta*. Dá para mudar a ordem e ver o número de páginas de cada arquivo.
- **Configurações de impressão**: impressora (com o botão *Propriedades...* do driver), cópias e agrupamento, frente e verso, cor ou preto e branco, papel (fixo ou automático pelo tamanho de cada página), bandeja, orientação automática, ajuste à página, intervalo de páginas, um trabalho por arquivo ou um único trabalho.
- **Não precisa de Adobe Reader**: o leitor de PDF vem junto (PDFium, o mesmo do Google Chrome).
- PDFs com senha (pede a senha), arquivos danificados (são pulados e o resto é impresso) e botão **Cancelar** a qualquer momento.

## Download e instalação

Baixe a versão mais recente na página **Releases** do repositório (veja *Publicar uma nova versão*), ou gere os arquivos com o script de build (veja *Compilar*). Cada envio ao GitHub também deixa os arquivos na aba **Actions**, no artefato **MultiPrint** da execução.

| Arquivo | Como usar |
| --- | --- |
| `MultiPrint-<versão>-instalador.exe` | Instala sem pedir senha de administrador (só para o seu usuário). Na primeira tela, dá para escolher instalar para todos os usuários do computador. Remove pelo Painel de Controle. |
| `MultiPrint-<versão>-portatil.zip` | Extraia a pasta e abra o `MultiPrint.exe`. Na primeira vez, ele adiciona os itens ao menu do botão direito do seu usuário (dá para desligar em *Opções*). |

Não há nada para instalar além disso. O Windows 7 usa o .NET Framework 3.5 que já vem com ele; o Windows 8.1, 10 e 11 usam o .NET Framework 4 que também já vem com eles. Funciona em 32 bits, 64 bits e ARM64.

> O programa não tem assinatura digital paga, então o Windows SmartScreen pode mostrar "O Windows protegeu o computador". Clique em **Mais informações** e depois em **Executar assim mesmo**.

## Como usar

1. Selecione os PDFs no Explorador de Arquivos, clique com o botão direito e escolha **Imprimir com MultiPrint**.
   No **Windows 11**, o item fica no menu completo: clique em **Mostrar mais opções** (ou pressione **Shift + F10**).
2. O MultiPrint abre com os arquivos na lista. Se ele já estiver aberto, os novos arquivos entram na mesma lista.
3. Escolha a impressora e as configurações e clique em **Imprimir**.

### Configurações

| Opção | O que faz |
| --- | --- |
| Cópias / Agrupar cópias | Agrupado: 1,2,3 - 1,2,3. Sem agrupar: 1,1 - 2,2 - 3,3. Se a impressora não fizer as cópias sozinha, o MultiPrint faz (e insere uma página em branco entre as cópias no frente e verso quando o arquivo tem número ímpar de páginas). |
| Papel: Automático | Cada página sai no papel do mesmo tamanho dela (A4, A3, Carta...), se a impressora tiver esse papel. Páginas de outros tamanhos saem no papel padrão, ajustadas. |
| Orientação: Automática | Páginas deitadas são giradas para aproveitar o papel. |
| Tamanho | Ajustar à página, reduzir só páginas grandes ou tamanho real (100%). |
| Páginas | Todas, ou um intervalo que vale para cada arquivo: `1`, `1-3, 5`, `2-` (da 2ª até a última). |
| Envio | *Um trabalho por arquivo*, ou *Um único trabalho* para que impressões de outras pessoas não se misturem às suas na fila. |
| Modo | *Vetorial* (melhor qualidade). Se alguma impressora imprimir páginas em branco, com falhas ou fontes erradas, use *Imagem 300 dpi*. |

As escolhas ficam salvas para a próxima vez; frente e verso, cor, papel e bandeja são guardados para cada impressora. Cópias e intervalo de páginas sempre começam em 1 e em "todas", por segurança.

## Como funciona

- C# / Windows Forms compilado para o **.NET Framework 3.5**; o `MultiPrint.exe.config` declara os runtimes v4.0 e v2.0, então o mesmo executável roda no Windows 7 só com o .NET 3.5 e no Windows 8.1/10/11 com o .NET 4 embutido.
- **PDFium** (compilação [bblanchon/pdfium-binaries](https://github.com/bblanchon/pdfium-binaries) 123.0.6295, escolhida por ainda ser compatível com o Windows 7) para x86, x64 e ARM64; a DLL certa é carregada conforme o processo.
- Impressão pela **GDI** do Windows: cada página é desenhada direto no driver da impressora (vetorial) ou como imagem em faixas de até 32 MB. Os arquivos são abertos um de cada vez e as páginas são enviadas uma a uma, então a memória usada não cresce com o tamanho do lote.
- O item do menu usa o método **DropTarget** com um servidor COM local: o Explorador entrega a seleção inteira de uma vez, sem o limite de 15 arquivos dos verbos comuns e sem o limite de tamanho da linha de comando. Ele fica em `SystemFileAssociations\.pdf`, então aparece qualquer que seja o programa padrão de PDF. O registro é feito em `HKCU` (sem administrador) ou em `HKLM` (instalação para todos os usuários). Com o UAC desligado (ou na conta Administrador), o Explorador roda elevado e o COM só lê registros da máquina; por isso, nesse caso, o servidor COM também é registrado em `HKLM`.
- Uma só janela: um segundo `MultiPrint.exe` repassa os arquivos para a janela aberta (mutex + pipe nomeado).
- Configurações: `%APPDATA%\MultiPrint\MultiPrint.ini`. Registro de eventos: `%LOCALAPPDATA%\MultiPrint\MultiPrint.log`.

### Linha de comando

```
MultiPrint.exe [arquivos ou pastas...]
MultiPrint.exe --register [--all-users] [--no-folders] [--no-sendto] [--silent]
MultiPrint.exe --unregister [--all-users] [--silent]
```

## Compilar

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

### Teste automático

```
python tests/make-test-pdfs.py pdfs-de-teste
dotnet build tests/MultiPrint.SmokeTest -c Release
tests/MultiPrint.SmokeTest/bin/Release/MultiPrint.SmokeTest.exe pdfs-de-teste saida [impressora] [--spool | --no-printer]
```

Testa intervalos de páginas, coleta de pastas, leitura dos PDFs (senha, arquivo corrompido, tamanhos, transparência) e imprime em arquivo: papel automático, modo imagem, cópias agrupadas com frente e verso, 300 páginas, arquivo com senha e arquivo corrompido no meio do lote. Com `--spool`, também envia trabalhos reais para a fila da impressora. O workflow `.github/workflows/build.yml` roda isso no Windows a cada envio ao GitHub.

## Publicar uma nova versão

O workflow **Publicar Release** (`.github/workflows/release.yml`) compila no Windows, roda o teste automático e publica um Release com o instalador, a versão portátil e a descrição (modelo em `.github/release-template.md`, com os SHA-256 dos arquivos).

1. No GitHub, abra a aba **Actions** e escolha **Publicar Release** na lista à esquerda.
2. Clique em **Run workflow**.
3. Preencha a **Versão** (por exemplo `1.0.1`) ou deixe vazio para usar a do `MultiPrint.csproj`. As **Novidades** são opcionais e aparecem no topo do Release. Marque **versão de teste** para publicar como pré-lançamento.
4. Clique no botão verde **Run workflow**. Em poucos minutos o Release aparece na página **Releases**.

Nada é publicado se a compilação ou o teste falhar, nem se a versão já tiver sido publicada: nesse caso, informe uma versão maior.

## Estrutura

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
.github/                  workflows (build de cada envio e botão "Publicar Release") e modelo do Release
docs/LEIA-ME.txt          instruções que vão junto com o programa
tests/                    PDFs de teste e teste automático
```

## Componentes de terceiros

PDFium (BSD-3-Clause), compilado por bblanchon/pdfium-binaries (Apache-2.0). Os textos das licenças estão em [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) e vão junto com o programa.

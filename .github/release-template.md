MultiPrint {{VERSAO}}: imprime vários PDFs, imagens e documentos de uma só vez no Windows 7 SP1, 8.1, 10 e 11, sem limite de arquivos ou de páginas.

{{NOVIDADES}}## Qual arquivo baixar

| Arquivo | Para quem |
| --- | --- |
| **MultiPrint-{{VERSAO}}-instalador.exe** | A maioria das pessoas. Instala sem pedir senha de administrador (só para o seu usuário); na primeira tela dá para escolher instalar para todos os usuários do computador. Se já houver uma versão instalada, ela é atualizada. |
| **MultiPrint-{{VERSAO}}-portatil.zip** | Sem instalação: extraia a pasta e abra o `MultiPrint.exe`. Na primeira vez ele mesmo adiciona o item ao menu do botão direito. |

Não precisa instalar mais nada: o Windows 7 usa o .NET Framework 3.5 que já vem com ele, e o Windows 8.1, 10 e 11 usam o .NET Framework 4 que também já vem com eles. Funciona em 32 bits, 64 bits e ARM64. Não precisa de Adobe Reader.

> O programa não tem assinatura digital paga, então o Windows pode mostrar "O Windows protegeu o computador". Clique em **Mais informações** e depois em **Executar assim mesmo**.

## Como usar

- Selecione os arquivos no Explorador de Arquivos, clique com o botão direito e escolha **Imprimir com MultiPrint**. No Windows 11, ele pode aparecer logo no primeiro menu, sem precisar de **Mostrar mais opções**: ligue em **Opções** (o Windows pede a permissão de administrador).
- Nas pastas: **Imprimir arquivos com MultiPrint** (inclui as subpastas). Também há o item em **Enviar para**.
- Ou abra o MultiPrint e arraste os arquivos ou pastas para a janela.
- Formatos: PDF, imagens (JPG, PNG, GIF, BMP, TIFF, EMF, WMF), textos (TXT, LOG, CSV) e documentos do Word, Excel e PowerPoint, que precisam do Microsoft Office ou do LibreOffice instalado.
- Escolha impressora, cópias, frente e verso, cor, papel (fixo ou automático pelo tamanho da página), bandeja, orientação, tamanho na folha e páginas, e clique em **Imprimir**. Para mudar orientação, tamanho ou cópias de um arquivo só, use **Alt+Enter** na lista.
- Se alguma impressora imprimir uma página errada, use **Avançado > Modo > Imagem 300 dpi**.

## Verificação (SHA-256)

```
{{SHA256}}
```

Inclui o PDFium 123.0.6295 (BSD-3-Clause), compilado por bblanchon/pdfium-binaries (Apache-2.0); as licenças estão no arquivo THIRD-PARTY-NOTICES.txt.

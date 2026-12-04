# Clipboard Saver

Aplicativo para Windows que salva automaticamente imagens da área de transferência em uma pasta escolhida. Roda em segundo plano com ícone na bandeja e também pode receber fotos e vídeos de um celular pela rede local.

## Usar no Windows

1. Copie `artifacts/win-x64/ClipboardSaver.exe` para uma pasta permanente do Windows, por exemplo `%LOCALAPPDATA%\Programs\ClipboardSaver`.
2. Abra o executável. Ele inclui o runtime .NET e não exige instalação do SDK, privilégios de administrador ou WSL para funcionar.
3. Escolha a pasta de destino na primeira execução. A captura começa depois da escolha; cancelar mantém o aplicativo pausado.
4. Faça uma captura com `Win + Shift + S` ou use **Copiar imagem** em um aplicativo. A imagem aparecerá na pasta como PNG por padrão; para usar JPEG, escolha **Formato e qualidade** no menu da bandeja.

Procure o ícone de prancheta na bandeja, inclusive na área de ícones ocultos. Clique com o botão direito para acessar:

| Ação | Comportamento |
| --- | --- |
| Escolher pasta | Altera e memoriza o destino; uma escolha confirmada ativa a captura. |
| Abrir pasta | Abre o destino no Explorador; também disponível por duplo clique no ícone. |
| Formato e qualidade | Escolhe PNG ou JPEG e a qualidade JPEG de 1 a 100; memoriza a preferência. |
| Pausar / Retomar captura | Controla a captura de novas imagens. |
| Receber fotos e vídeos do celular | Liga ou desliga o receptor na rede local. Começa desligado a cada execução. |
| Mostrar QR Code para o celular | Reabre o QR Code e permite copiar o endereço enquanto o receptor estiver ligado. |
| Iniciar com o Windows | Ativa ou remove a inicialização no login do usuário atual. Desativada inicialmente. |
| Ver último erro | Mostra os detalhes do último problema ocorrido nesta execução. |
| Sair | Para novas capturas, conclui as gravações já aceitas e encerra o aplicativo. |

Os arquivos recebem data e hora locais: `2026-09-09_14-35-22-123.png` ou `2026-09-09_14-35-22-123.jpg`, conforme o formato escolhido. Se o nome já existir, são usados sufixos `_1`, `_2`, etc. Nenhum arquivo existente é sobrescrito. Copiar a mesma imagem novamente gera outro arquivo.

Em **Formato e qualidade**, selecione o formato e clique em **Salvar**:

- **PNG — sem perdas**: padrão, mantém os pixels e a transparência dos formatos compatíveis. Não possui ajuste de qualidade.
- **JPEG — qualidade ajustável**: qualidade de **1 a 100**, inicialmente **85**. Valores menores geralmente reduzem o arquivo, com perda de detalhes; textos e linhas podem perder nitidez. Mesmo em 100, JPEG não garante preservar todos os pixels. Áreas transparentes são compostas sobre fundo branco.

As dimensões da imagem são mantidas. O tamanho depende do conteúdo: JPEG pode reduzir bastante fotos, mas não é necessariamente menor que PNG para capturas com áreas uniformes. A preferência vale para novas capturas; imagens já aceitas para gravação mantêm o formato e a qualidade anteriores. Cancelar a janela mantém a configuração atual. Arquivos existentes não são convertidos.

Somente imagens disponíveis diretamente no clipboard são capturadas. Texto, links e arquivos copiados pelo Explorador são ignorados. Não há consulta ao histórico `Win + V`. O conteúdo que já existia ao abrir ou retomar o aplicativo não é salvo. Gravações aceitas antes de pausar ou trocar de pasta terminam no destino original.

Na leitura do clipboard, PNG é priorizado; bitmap e DIBV5 também são aceitos, independentemente do formato de saída escolhido. Ao salvar em PNG, a transparência é preservada em fontes PNG e DIBV5 de 32 bits com máscara alfa explícita padrão. Outros bitmaps usam a conversão GDI do Windows, que pode não fornecer transparência.

## Receber fotos e vídeos do celular

1. Conecte o celular e o computador à mesma rede. O computador pode usar cabo ou Wi-Fi. Na bandeja, ative **Receber fotos e vídeos do celular**. Se ainda faltar um destino, escolha a pasta.
2. Aponte a câmera do celular para o QR Code exibido no computador e toque no link. Guarde a página nos favoritos. Se ela não abrir, escolha outro endereço na lista e escaneie o novo código. A opção com o nome do computador permite manter o favorito quando o IP mudar, se a rede resolver esse nome.
3. Confira a pasta e toque em **Fotografar** ou **Gravar vídeo**. Para enviar uma gravação da galeria, toque em **Escolher vídeo**. Ao confirmar no seletor do celular, o envio começa automaticamente. A abertura direta da câmera depende do navegador.
4. Acompanhe a porcentagem de envio e aguarde **Foto salva em…** ou **Vídeo salvo em…**. A pasta indicada é aquela em que o arquivo já foi gravado. Se a conexão cair antes da confirmação, confira a pasta antes de reenviar.

O aplicativo aceita um envio por vez. Fotos podem ter até 32 MiB em JPEG, PNG, WebP, HEIC, HEIF ou AVIF. Vídeos podem ter até 2 GiB em MP4, MOV (QuickTime com cabeçalho `ftyp`), WebM ou 3GP. O tempo máximo de transferência é de 2 minutos para fotos e 30 minutos para vídeos. A extensão é identificada pelo conteúdo. Os bytes e os metadados entregues pelo navegador são preservados, inclusive quando **Formato e qualidade** indica JPEG para o clipboard. Cada envio usa a pasta selecionada quando começa. Você pode trocar de projeto com a página aberta e pausar o clipboard enquanto recebe fotos ou vídeos.

O link inclui uma chave reutilizável que permite enviar fotos e vídeos enquanto o receptor estiver ligado. Use uma rede de confiança, pois o transporte é HTTP. Se o Firewall do Windows solicitar acesso, permita o aplicativo na rede privada. A conexão usa a porta TCP 53781 e exige que os aparelhos possam se comunicar entre si. Redes de convidados podem impedir essa comunicação. Se mudar de rede com o receptor ligado, desligue-o e ligue-o novamente para atualizar os endereços.

Desmarque a opção na bandeja para fechar o receptor. Ao reabrir o Clipboard Saver, ative-a novamente para usar o mesmo favorito.

## Desenvolvimento no WSL

Requisitos: SDK .NET 10, acesso à internet no primeiro restore e Windows x64 para execução. A solução usa C# e Windows Forms, sem pacotes externos de interface ou captura. `global.json` aceita SDKs estáveis 10.0 posteriores à versão base.

Se o SDK ainda não estiver instalado:

```bash
curl -fsSL https://dot.net/v1/dotnet-install.sh -o /tmp/clipboard-dotnet-install.sh
bash /tmp/clipboard-dotnet-install.sh --channel 10.0 \
  --install-dir "$HOME/.local/share/clipboard-dotnet"
```

Os scripts procuram `dotnet` no `PATH` e, em seguida, no diretório acima. Para usar a CLI diretamente, adicione esse diretório ao seu `PATH`.

Na raiz do projeto:

```bash
# Testes portáveis e compilação da aplicação Windows
./scripts/test.sh

# Executável autossuficiente para Windows x64
./scripts/publish.sh

# Testes de integração reais no Windows, iniciados pelo WSL
./scripts/test-windows.sh
```

A publicação fica em `artifacts/win-x64/ClipboardSaver.exe`. Copie esse arquivo para o Windows e abra-o pelo Explorador. O Windows pode extrair bibliotecas do runtime para sua pasta temporária na primeira execução.

`EnableWindowsTargeting` permite [compilar projetos Windows no Linux](https://learn.microsoft.com/en-us/dotnet/core/tools/sdk-errors/netsdk1100). A aplicação continua sendo um processo Windows: não lê o clipboard Linux/WSLg e não depende de polling ou de uma ponte PowerShell. A [publicação em arquivo único](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview) inclui o runtime; trimming permanece desativado para compatibilidade com Windows Forms.

## Arquitetura e tratamento de falhas

- `src/ClipboardSaver.Core`: controle de captura, cancelamento e repetição de leituras, fila de gravação, opções de saída, nomes únicos e configurações JSON. `ICapturedImage` recebe opções imutáveis de formato e qualidade; `ImageFileStore` escolhe a extensão e grava sem sobrescrever. Não depende de Windows Forms.
- `src/ClipboardSaver.Mobile`: servidor HTTP Kestrel e página incorporada ao executável. A cada envio, consulta o destino no host e entrega os bytes ao mesmo gravador atômico usado pelo clipboard. Vídeos são recebidos em blocos em um arquivo temporário na pasta escolhida e renomeados após a gravação. Um envio em andamento pode terminar ao desligar o receptor.
- `src/ClipboardSaver.Windows`: interface da bandeja, janela de formato e qualidade, integração nativa com clipboard, codificação PNG/JPEG, registro de inicialização e logs.
- `tests`: executáveis de teste que retornam código diferente de zero quando há falha, sem dependências de frameworks externos.

Uma janela oculta se inscreve em `AddClipboardFormatListener` e recebe `WM_CLIPBOARDUPDATE`. A leitura ocorre na thread STA, sob `OpenClipboard`, copiando os dados antes de liberar o clipboard. O número de sequência elimina notificações repetidas da mesma atualização. Quando há um bitmap nativo, sua identidade (`HBITMAP`) também identifica a imagem publicada: metadados, disponibilização tardia de formatos e `OleFlushClipboard` podem mudar a sequência sem representar outra cópia. Essas atualizações não geram outro arquivo. Uma nova cópia cria outro objeto de imagem e continua sendo salva, mesmo com pixels idênticos; não há deduplicação por conteúdo ou intervalo de tempo. Para fontes que oferecem somente PNG, sem bitmap nativo, o controle utiliza a sequência do clipboard.

Clipboard ocupado causa até cinco novas tentativas, distribuídas por aproximadamente um segundo. Uma cópia mais recente cancela a tentativa anterior. Se a leitura continuar indisponível, um aviso pede para copiar a imagem novamente e o monitoramento continua.

Codificação PNG/JPEG e gravação são serializadas em segundo plano. Cada imagem aceita na fila guarda seu destino, formato e qualidade. Alterar as opções de saída não reinicia a captura nem a identificação da publicação no clipboard. Primeiro é escrito um arquivo temporário na própria pasta; após o flush ele é renomeado sem sobrescrever o destino. Falha de gravação pausa a captura, descarta as imagens ainda na fila e mostra um aviso. Corrija a pasta e retome pelo menu; imagens que não foram salvas precisam ser copiadas novamente. O aplicativo não muda silenciosamente o destino nem recria pastas removidas.

A fila aceita até 32 imagens pendentes, além da gravação em andamento. Se esse limite for atingido, novas capturas são pausadas com aviso e as gravações já aceitas terminam. O clipboard é um único conteúdo mutável: imagens substituídas antes que o Windows permita sua leitura não podem ser recuperadas por este aplicativo.

## Configurações, logs e remoção

Os dados do aplicativo ficam em `%LOCALAPPDATA%\ClipboardSaver`:

- `settings.json`: caminho absoluto da pasta de destino, formato de saída, qualidade JPEG e chave do link do celular, salvos de forma atômica. Configurações antigas que contêm apenas a pasta continuam válidas e usam PNG, com qualidade JPEG inicialmente em 85. Formatos inválidos e qualidade fora de 1 a 100 são rejeitados.
- `clipboard-saver.log`: erros; há rotação com um arquivo anterior quando o log ultrapassa aproximadamente 512 KiB. Imagens e conteúdo do clipboard não são registrados no log.

Uma configuração ilegível gera aviso e solicita novamente a pasta. Pasta indisponível mantém a captura pausada. A pausa é temporária: ao reabrir com uma pasta válida, o aplicativo volta a capturar novas imagens.

A inicialização automática usa o valor `ClipboardSaver` em `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, com o caminho do executável entre aspas. O Registro é a fonte dessa preferência. Se mudar o executável de lugar, desative e ative novamente a opção a partir da nova localização. Bloqueios da inicialização pelo Gerenciador de Tarefas ou por políticas do Windows precisam ser tratados no próprio Windows.

Para remover, desmarque **Iniciar com o Windows**, saia pelo menu e exclua o executável. Se desejar, exclua também a pasta de configurações. As imagens permanecem na pasta escolhida. Caso o executável já tenha sido removido, exclua somente o valor `ClipboardSaver` da chave de Registro indicada acima.

## Validação

Os testes portáveis cobrem sequência e identidade da imagem publicada, repetição intencional, pausa, clipboard ocupado, cancelamento de tentativas antigas, renderização atrasada, fila, erro de gravação, colisões de nomes, limpeza de arquivos parciais e persistência de configurações. Também verificam retenção do formato e da qualidade na fila, configurações antigas e valores inválidos. Há regressões no Windows para metadados adicionados após a captura, PNG disponibilizado depois do bitmap e finalização via `OleFlushClipboard`, incluindo uma nova cópia intencional da mesma imagem.

Os testes de recebimento usam HTTP em loopback e pastas temporárias. Conferem os bytes gravados, os formatos, a troca de destino durante um envio, a resposta a falhas e a conclusão de um envio ao desligar o receptor.

Os testes Windows usam uma **window station e um desktop isolados**: executam as APIs nativas sem ler ou substituir o clipboard da sessão do usuário. Também verificam bitmaps, PNG e DIBV5 com alfa, saída JPEG com fundo branco, efeito da qualidade no tamanho e na fidelidade, controles da janela de configuração, cópias rápidas, pastas ausentes, negação real de escrita por ACL e inicialização do host da bandeja nos dois formatos. O teste de autostart redireciona HKCU apenas no processo de teste para uma chave temporária; não altera a inicialização real do usuário. O relatório fica em `artifacts/windows-test-results.txt`.

Para executar a integração diretamente no Windows, publique o projeto `tests/ClipboardSaver.Windows.Tests` com `dotnet publish -c Release -r win-x64 --self-contained true` e execute o `.exe` gerado. A opção `--results caminho.txt` salva o relatório.

Ainda faça esta verificação visual ao instalar na sua sessão:

1. Confirme seleção da pasta, menu da bandeja, pausa/retomada e abertura do Explorador.
2. Copie imagens pelo aplicativo de recorte, navegador e Paint e confira os PNGs. Em **Formato e qualidade**, selecione JPEG, experimente qualidades diferentes e confira os arquivos `.jpg`; verifique também uma imagem transparente. Cancele uma alteração e confirme que a configuração anterior permanece.
3. Reabra para confirmar a pasta, o formato e a qualidade lembrados; troque a pasta e confirme que o formato permanece. Abra uma segunda vez para confirmar o aviso de instância existente.
4. Com o celular na mesma rede, leia o QR Code com a câmera, abra o link, fotografe, grave um vídeo e confira a confirmação e o arquivo no destino. Troque a pasta pela bandeja e envie outra foto usando a página já aberta. Reabra o aplicativo e confira que o favorito volta a funcionar após ativar o receptor.
5. Ative a inicialização automática e confirme o funcionamento no próximo login; depois desative se não desejar mantê-la.

Os testes automatizados não encerram sua sessão, não abrem navegador/Paint e não comprovam a aparência do ícone na bandeja da sua sessão interativa.

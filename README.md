# Topilha

Uma ilha no topo da tela que reúne notificações, música, mensagens não lidas, downloads e outros avisos do Windows. Ela fica pequena quando não há nada novo, cresce quando chega um aviso e abre com um clique.

<p align="center">
  <img src="docs/ilha-aberta.png" width="520" alt="Ilha aberta com uma música tocando, um download em 62%, um comando em andamento e as mensagens não lidas do WhatsApp e do Gmail">
</p>

## O que ela mostra

- **Notificações** de qualquer app que use as notificações do Windows.
- **Apps que não mandam notificação ao Windows**: a ilha avisa quando o contador de não lidas sobe ou quando o app pisca na barra de tarefas.
- **Música e vídeo**, com botões de pausar, avançar e voltar. Pausada, a música continua na ilha pequena: clique na capa para tocar de novo.
- **WhatsApp e Gmail**: número de mensagens não lidas das abas abertas no navegador e do WhatsApp instalado no PC.
- **Downloads do navegador**, com o andamento.
- **Comandos do terminal** iniciados com `island run`, com aviso ao terminar.
- **Impressões** em andamento.
- **Microfone e câmera**: qual app está usando cada um.
- **Aparelhos** conectados e desconectados, como fones, teclados e pendrives.

As abas do WhatsApp e do Gmail e os downloads precisam da [extensão do navegador](#extensão-do-navegador).

<p align="center">
  <img src="docs/ilha-avisos.png" width="520" alt="Ilha pequena com o relógio e 15 não lidas, seguida de três avisos: WhatsApp com 2 não lidas, microfone em uso e fone de ouvido conectado">
</p>

## Requisitos

- Windows 10 (versão 2004 ou mais nova) ou Windows 11, de 64 bits.
- Chrome ou Edge, versão 116 ou mais nova, só para a extensão.

O instalador já leva o .NET dentro e não pede administrador.

## Instalação

Baixe o `TopilhaSetup.exe` na [página de versões](https://github.com/Luiz-Henrique-Silva342/topilha/releases) ou [gere o arquivo](#gerar-o-instalador). Depois:

1. Abra o `TopilhaSetup.exe`. Como ele não tem assinatura digital, o Windows pode mostrar um alerta.
2. Clique em **Instalar**. Se já houver uma versão instalada, o botão será **Atualizar**.
3. Se a ilha avisar que está sem acesso às notificações, permita em **Configurações > Privacidade e segurança > Notificações** e abra a ilha de novo.

Quem já usava a versão 1.2.0 ou anterior, quando o app se chamava Dynamic Island, mantém as configurações ao atualizar. Só a extensão do navegador precisa ser carregada de novo, porque a pasta dela mudou: remova a antiga e siga os passos abaixo.

Para remover, use **Configurações > Aplicativos** no Windows. Suas preferências são mantidas, caso queira instalar de novo.

### Extensão do navegador

1. Abra `chrome://extensions` ou `edge://extensions` e ligue o **Modo do desenvolvedor**.
2. Clique em **Carregar sem compactação** e escolha a pasta `%LOCALAPPDATA%\Programs\Topilha\extension`.

Um `!` no ícone da extensão indica que ela não conseguiu se conectar. Nesse caso, rode o instalador de novo.

## Como usar

- **Abrir ou recolher:** clique na ilha.
- **Mudar de lugar:** arraste com o mouse.
- **Tela cheia:** a ilha se esconde sozinha em jogos e vídeos.
- **Configurações:** clique com o botão direito no ícone perto do relógio do Windows. Ali também ficam o modo silencioso, a opção de ocultar a ilha e a de voltar ao centro da tela.

Nas configurações você escolhe o que a ilha mostra e, para cada app, se as notificações aparecem normalmente, com prioridade ou não aparecem.

### Acompanhar um comando

Coloque `island run --` antes do comando:

```powershell
island run -- npm run build
```

O comando roda no mesmo terminal e mantém o próprio código de saída. Comandos internos do PowerShell precisam ser chamados por ele:

```powershell
island run -- powershell -Command "Start-Sleep 5"
```

## Privacidade

- O app não tem servidor nem envia dados pela internet.
- A extensão passa para a ilha só o número de não lidas e, dos downloads, o nome do arquivo, o tamanho e a situação. Títulos das abas, e-mails e endereços das páginas não saem do navegador. Downloads em janela anônima são ignorados.
- O microfone e a câmera nunca são abertos. A ilha apenas consulta o registro de uso do Windows.
- Os contadores de não lidas vêm do banco de notificações do Windows, aberto só para leitura. Dali a ilha lê apenas os números, nunca as mensagens.
- O conteúdo das notificações não é gravado. As preferências e o registro de erros ficam em `%LOCALAPPDATA%\Topilha`.

## Limitações

- Quando o app não usa as notificações do Windows, a ilha mostra só o nome dele e o número de não lidas, sem o texto da mensagem. Se ele também não tiver contador nem piscar na barra de tarefas, nada aparece.
- O contador de não lidas depende de um recurso interno do Windows, que pode mudar em uma atualização.
- Notificações que o app retira em menos de cerca de 1 segundo podem passar despercebidas.
- WhatsApp e Gmail são os únicos sites aceitos, e precisam estar abertos em uma aba.

## Desenvolvimento

É preciso ter o [SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0). O [Node.js](https://nodejs.org) é usado só nos testes da extensão.

Feche a ilha instalada antes de rodar o app pelo código, porque só uma pode ficar aberta por vez:

```powershell
dotnet run --project src/Topilha.App
```

### Testes

```powershell
dotnet test Topilha.slnx
```

```powershell
node --test "tests/extension/*.test.js"
```

### Gerar o instalador

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
```

O script apaga a pasta `dist` e cria nela o `TopilhaSetup.exe`.

### Organização

| Pasta | Conteúdo |
| --- | --- |
| `src/Topilha.App` | A ilha, as configurações e a leitura dos dados do Windows |
| `src/Topilha.Core` | Regras e estados, sem interface |
| `src/Topilha.Bridge` | Ponte entre a extensão e a ilha |
| `src/Topilha.Cli` | Comando `island` |
| `src/Topilha.Setup` | Instalador e desinstalador |
| `docs` | Imagens deste README |
| `extension` | Extensão do Chrome e do Edge |
| `tests` | Testes automáticos |
| `tools/NotificationProbe` | Diagnóstico do acesso às notificações |

A versão do app fica em `Directory.Build.props`, e a da extensão, em `extension/manifest.json`.

## Aviso

Este é um projeto independente, sem ligação com a Apple, o WhatsApp, o Google ou a Microsoft. Os nomes citados pertencem aos seus donos.

## Licença

Distribuído sob a [licença MIT](LICENSE).

# Escrevendo uma extensão para o Apparatus

Uma extensão é **qualquer programa** que fala um protocolo simples de linhas de JSON pela entrada e saída padrão.
PowerShell, Python, Node, Go, um executável seu: tanto faz. O exemplo completo está em
[`src/Apparatus.App/Samples/hello-powershell`](../src/Apparatus.App/Samples/hello-powershell).

## Pela tela de Configurações (sem mexer em arquivos)

Em **Configurações → Extensões**:

Cada extensão aparece num cartão.

- **Exemplos do Apparatus** (vêm com o app e têm essa marca no cartão). A que não está na sua pasta mostra **Adicionar**. A que está
  diferente do original aparece como "alterada" e mostra **Restaurar original**, que desfaz as mudanças nos arquivos dela. São elas:

  | Extensão | Digite | O que faz |
  |---|---|---|
  | Olá, PowerShell | `hello` | exemplo para quem vai escrever uma extensão |
  | CPF de teste | `cpf` | gera números para testes; `cpf 529.982.247-25` confere um |
  | CNPJ de teste | `cnpj` | o mesmo para CNPJ, numérico e alfanumérico |
  | Consulta de CEP | `cep 01001-000` | mostra o endereço, que o `Enter` digita no programa em uso. **Usa a internet:** o CEP é enviado ao [ViaCEP](https://viacep.com.br) |
  | Portas em uso | `porta 3000` | diz qual programa usa a porta; `porta` sozinho lista as abertas e `porta node` filtra pelo nome. O `Enter` **copia** o comando `taskkill`: nada é encerrado sozinho |

- **Criar nova…:** pede um nome e a palavra que chama a extensão, cria um exemplo em PowerShell que **já funciona** (comentado, com a parte a
  mudar separada no começo do `main.ps1`) e abre a pasta.
- **Excluir extensão** (o ícone de lixeira): pede confirmação, desativa a extensão e manda a pasta dela para a Lixeira.
- **Copiar extensão** (o ícone ao lado do botão de ativar): monta um `.zip` da extensão e o põe na área de transferência, para colar numa pasta, num e-mail ou numa conversa. O
  arquivo leva **tudo** o que está na pasta: confira se não há senhas ou chaves lá.
- **Importar…:** escolha um ou mais `.zip`. Cada um pode ter uma extensão (na raiz ou numa pasta) ou várias (uma pasta cada). O que é
  importado chega **desativado**, mesmo que substitua uma extensão que estava ativada. Limite de 50 MB por arquivo.

## Onde fica

Cada extensão é uma pasta dentro de `%APPDATA%\Apparatus\extensions\` (Configurações → Extensões → "Abrir a pasta")
com um arquivo `extension.json`. Uma extensão **nunca roda sozinha**: aparece na lista de Configurações desativada, e
você a ativa depois de ler um aviso de que ela é um programa executado com as suas permissões.

## `extension.json`

```json
{
  "id": "hello-powershell",
  "name": "Olá, PowerShell",
  "description": "O que ela faz, em uma frase.",
  "version": "1.0.0",
  "author": "Você",
  "keyword": "hello",
  "command": "powershell.exe",
  "args": ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", "main.ps1"],
  "mode": "persistent",
  "timeoutMs": 4000
}
```

| Campo | Obrigatório | Significado |
|---|---|---|
| `id` | sim | 2 a 64 caracteres: minúsculas, números, `.`, `-`, `_` |
| `name` | sim | nome mostrado |
| `command` | sim | programa a executar (caminho completo, ou um nome do PATH) |
| `args` | não | argumentos; um caminho relativo que exista na pasta vira absoluto, e `{dir}` vira a pasta da extensão |
| `keyword` | não | gatilho: digitar `hello mundo` no launcher envia `mundo` à extensão (até 16 caracteres, sem espaços) |
| `mode` | não | `persistent` (padrão): um processo contínuo; `oneshot`: um processo novo por busca |
| `timeoutMs` | não | quanto esperar por uma resposta (200 a 30000, padrão 2000) |
| `execution` | não | o que o launcher faz ao executar um `callback`: `background` (padrão) fecha na hora; `foreground` fica aberto e mostra o andamento (ver [Executar na janela](#executar-na-janela)) |
| `debounceMs` | não | espera após a última tecla antes de perguntar (padrão: 0 no `persistent`, 250 no `oneshot`) |

A pasta da extensão é o diretório de trabalho do processo.

## O protocolo

Uma mensagem por linha, em **UTF-8 sem BOM** e sem quebras de linha dentro do JSON.

**Apparatus → extensão**

```json
{"type":"query","id":7,"query":"mundo","keyword":"hello"}
{"type":"activate","id":8,"result":"count","data":{"folder":"Downloads"}}
{"type":"activate","id":9,"result":"login","values":{"usuario":"ana","senha":"..."}}
```

`query` é enviada a cada busca. Com o gatilho digitado sozinho (`hello`), `query` vem vazio: uma boa hora para mostrar
ajuda. `activate` chega quando o usuário escolhe um resultado cuja ação é `callback`, ou quando confirma um formulário
(ação `form`; o que foi digitado vem em `values`).

**Extensão → Apparatus**

```json
{"type":"results","id":7,"results":[
  {"id":"greet","title":"Olá, mundo!","subtitle":"Enter copia","score":20,
   "icon":"path:C:\\Programas\\app.exe",
   "action":{"type":"copy","text":"Olá, mundo!"},
   "alt":{"type":"open","target":"https://exemplo.com"}}
]}
{"type":"done","id":8}
{"type":"done","id":9,"ok":false,"message":"Senha não aceita"}
{"type":"notify","title":"Título","message":"Aparece como aviso na bandeja"}
{"type":"log","message":"Vai para o log do Apparatus"}
```

- Responda a cada `query` com um `results` de **mesmo `id`** (sem `id`, vale para a única busca em andamento).
  Uma busca que já foi substituída por outra mais nova é descartada: não precisa se preocupar com isso.
- `score` ajusta a ordem (maior primeiro). Resultados do gatilho aparecem acima de tudo o mais.
- Responda a cada `activate` com um `done`. `ok` e `message` são opcionais: `"ok": false` diz que não deu certo (sem
  `ok`, deu), e `message` é mostrada ao usuário, na janela ou numa notificação. Sem `message`, um sucesso não avisa nada.
- `icon` é opcional: `path:C:\arquivo.exe` ou `shell:…` mostram o ícone real do arquivo.
- Tudo que a extensão escrever em **stderr** vai para o log (`%LOCALAPPDATA%\Apparatus\logs`). Linhas que não são
  JSON na saída padrão são ignoradas.

**Ações** (`action` é o `Enter`; `alt` é o `Ctrl+Enter`; se faltar `action`, vale `callback`)

| `type` | Campos | O que acontece |
|---|---|---|
| `open` | `target` | abre site, pasta, arquivo ou programa |
| `copy` | `text` | copia para a área de transferência |
| `insert` | `text` | digita/cola o texto no programa que estava em uso |
| `reveal` | `path` | mostra o arquivo no Explorer |
| `callback` | `data` | devolve `activate` à extensão, com o `data` |
| `form` | `title`, `button`, `fields`, `data` | abre um [formulário](#formulários) e devolve `activate` com o que foi digitado |
| `none` | — | só fecha o launcher |

## Executar na janela

Com `"execution": "foreground"` no `extension.json`, escolher um resultado `callback` não fecha o launcher:

1. aparece uma animação de "Executando…" (por pelo menos 200 ms, para um comando rápido não passar despercebido);
2. se o `done` vier sem `"ok": false`, aparece um ✓ com a `message`, e o launcher fecha sozinho em pouco mais de um segundo;
3. se não der certo, aparece um ✕ com a `message`, e a janela fica aberta para você ler, até o `Esc` ou um clique fora.

Se a janela for fechada no meio (`Esc`, ou um clique fora), o comando continua e o resultado chega por notificação.
As outras ações (`open`, `copy`, `insert`, `reveal`) sempre fecham na hora, porque o outro programa precisa receber o foco.
Pelo menu Iniciar, tudo roda em segundo plano. O limite de espera é o `timeoutMs`: para comandos demorados, aumente-o.

## Formulários

Um resultado pode pedir dados numa pequena janela, desenhada pelo Apparatus:

```json
{"id":"login","title":"Entrar","action":{"type":"form","title":"Entrar no servidor","button":"Conectar","fields":[
  {"id":"usuario","label":"Usuário","default":"admin"},
  {"id":"senha","label":"Senha","type":"password"}
]}}
```

| Campo de `fields` | Significado |
|---|---|
| `id` | obrigatório e sem repetir: é a chave em `values` |
| `label` | o texto acima do campo (sem ele, o `id`) |
| `type` | `text` (padrão), `password` ou `choice` |
| `default` | o valor já preenchido |
| `options` | a lista de um `choice` |

São até 8 campos. Ao confirmar, a extensão recebe `activate` com `values`. Responda `"ok": false` com uma `message` para o
erro aparecer no próprio formulário, que continua aberto para tentar de novo; com sucesso, ele mostra a `message` e fecha.

O Apparatus não guarda nem registra no log o que foi digitado. Se a extensão precisar lembrar uma senha, ela é quem deve
guardá-la, criptografada (no PowerShell, `Export-Clixml` de um `PSCredential` usa a proteção do Windows).

## Ajuda (`gatilho help`)

Toda extensão com gatilho tem ajuda: digitar o gatilho seguido de `help`, `ajuda`, `-h`, `--help` ou `?` mostra, **na própria área de
resultados**, o arquivo **`AJUDA.md`** da pasta da extensão. `↑` `↓` e `Page Up` `Page Down` rolam o texto; `Esc` volta aos resultados da extensão.

Quem responde é o Apparatus: a extensão nem é consultada, então não precisa de código nenhum (e essas cinco palavras não chegam a ela).
Sem o arquivo, aparecem o nome e a `description` do `extension.json`.

**Ajuda de um comando:** se a extensão tiver comandos, cada um pode ter a própria página em `ajuda\<comando>.md`, mostrada por
`gatilho comando help` (ou `gatilho help comando`). Por exemplo, `banco versao help` mostra `ajuda\versao.md`, e o `Esc` volta para
`banco versao`. O nome do comando pode ter letras, números, `-` e `_`. Sem o arquivo, o texto é uma busca comum e vai para a extensão.

O arquivo é salvo em UTF-8 e aceita um Markdown simples:

````markdown
# Título

Um parágrafo, com **negrito** e `código` no meio.

## Subtítulo

- um item de lista
- outro

```
um bloco de código
```
````

O código (entre crases) aparece com cor e fundo. Tabelas, imagens, links e itálico não são interpretados: aparecem como foram escritos.
Use `-` nas listas: as numeradas viram um parágrafo só, e as sublistas ficam no mesmo nível. As extensões incluídas no Apparatus e as criadas pelo botão
**Criar nova…** já vêm com o arquivo.

## Todas as buscas, ou só o gatilho

Por padrão a extensão só ouve o próprio gatilho. Em Configurações, "Responder a todas as buscas" faz o Apparatus
enviar também o que você digita sem gatilho (a partir de 2 caracteres). Isso manda tudo o que você pesquisa para o
programa: ative só em extensões em que você confia e que precisem disso.

## Robustez

- Se a extensão demorar mais que `timeoutMs`, o resultado dela é simplesmente omitido. Cancelar a busca (digitar mais
  uma letra) não derruba o processo.
- Se o processo cair, ele é reiniciado na próxima busca; depois de **3 quedas em um minuto** o Apparatus desiste até
  você recarregar as extensões (a lista em Configurações mostra o erro e as últimas linhas do stderr).
- `oneshot`: o pedido vai por stdin, que é fechado em seguida; leia a linha, responda e termine. Mais simples, porém
  mais lento a cada busca (um PowerShell leva uns 400 ms para iniciar); prefira `persistent` para busca ao vivo.

## Armadilhas

- **Windows PowerShell 5.1 só lê acentos em scripts `.ps1` salvos como "UTF-8 com BOM".** Sem o BOM, `"Olá"` vira
  `"OlÃ¡"` na saída. O exemplo está nesse formato.
- Para ler e escrever UTF-8 sem BOM em PowerShell, use `StreamReader`/`StreamWriter` sobre
  `[Console]::OpenStandardInput()`/`OpenStandardOutput()` com `AutoFlush = $true`, como no exemplo; `Write-Host` e a
  codificação padrão do console não servem.
- Esvazie o buffer da saída a cada mensagem (`AutoFlush`, `flush()`); senão o Apparatus espera até o `timeoutMs`.
- Em `ConvertTo-Json`, passe os resultados como array (`@($itens)`) para que um único item continue sendo lista.

## Segurança

Uma extensão roda **sem isolamento**, com as suas permissões, e pode fazer o que você faria. O que o Apparatus garante é
só o contorno: nada roda sem ativação explícita, uma extensão com defeito não derruba o launcher, e as respostas dela
são tratadas como dados (uma ação `open` abre o alvo pedido, e é por isso que a ativação exige confiança).

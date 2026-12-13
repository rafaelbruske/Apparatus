# Sincronização

Levar configurações, snippets, ações e menu Iniciar entre computadores. Começou na Fase 6 ([FASE6.md](FASE6.md)) como uma pasta
com um arquivo; este documento acompanha a evolução a partir de 08/12/2026.

## O que o usuário vê

Configurações → Backup e sincronização.

- **Pasta de sincronização:** uma pasta que o Google Drive para computador, o OneDrive, o Dropbox ou similar já sincronize. O
  Apparatus grava `Apparatus.apparatus` lá quando há algo novo neste computador; no outro computador, a importação é manual.
- **Criptografia da pasta (opcional, desligada por padrão):** ao escolher uma pasta sem arquivo, o programa pergunta se você quer
  definir uma senha, antes de gravar qualquer coisa. Depois: "Definir senha…", "Trocar senha…", "Desligar criptografia" e, num
  computador que ainda não tem a senha, "Digitar senha…".
- **Esquecer a senha** impede de abrir o arquivo da pasta. Os dados de cada computador continuam intactos: apague o arquivo da
  pasta e defina outra senha.
- **Atualize todos os computadores antes de ligar a senha.** Uma versão anterior do Apparatus não reconhece o arquivo criptografado
  e o substitui por um legível (nada se perde nos computadores, mas a proteção some até a próxima gravação de um atualizado).
- O backup exportado à mão **não** é criptografado. "Importar backup…" abre uma cópia criptografada do arquivo da pasta pedindo a senha.

## Regras (`SyncPolicy`, `SyncFolder`)

### Quando o arquivo é regravado

Só quando este computador tem algo que o arquivo não tem **e** que mudou aqui (ou quando o usuário usa "Gravar agora"). Abrir o
programa ou importar não regrava nada. A comparação é do **conteúdo** (`SyncContent`): não contam a data, o nome do computador,
o número local das ações nem os ajustes que não viajam. Até 13/12/2026 cada gravação mudava a data do arquivo mesmo sem novidade,
e dois computadores ficavam se revezando: cada um obrigava o outro a importar antes de gravar.

### Importação parcial

O que não foi marcado na importação **continua no arquivo como estava**: as gravações seguintes levam as partes daqui junto com
essas, sem tocar nelas. Os fixados do menu Iniciar são religados às ações certas quando o menu vem de um lado e as ações do outro.
Se você **alterar aqui** uma parte que não importou, a gravação espera: "Gravar agora" pergunta antes de substituir essa parte no
arquivo, ou importe-a. Enquanto a parte não é importada nem alterada, o que só este computador tem nela não vai para a pasta.

O menu Iniciar importado sem as ações perde os fixados que dependem delas, por isso também conta como não importado.

### Quando a gravação é recusada

Um computador **não substitui** o arquivo da pasta quando:

1. há alterações de outro computador que ele ainda não importou;
2. o arquivo é criptografado e ele não tem a senha certa;
3. o arquivo não pode ser lido (ainda chegando, danificado ou de uma versão mais nova);
4. a gravação substituiria uma parte que não foi importada e que foi alterada aqui (até o usuário confirmar).

Antes de 08/12/2026, um arquivo ilegível era tratado como ausente e sobrescrito.

Com a criptografia ligada, nada é gravado em claro: se a senha guardada não puder ser lida, a gravação para. Trocar a senha ou
desligar a criptografia é recusado enquanto houver alterações não importadas. Se o arquivo da pasta aparecer sem criptografia num
computador que a tem ligada, a tela avisa, e a janela de importação também.

Definir, trocar ou desligar a senha **grava primeiro o arquivo da pasta e só depois guarda ou apaga a senha neste computador**. Se
a pasta não puder ser gravada, a tela mostra o erro e nada muda: a senha de antes continua abrindo o arquivo de antes, e dá para tentar de novo.

## Formato criptografado (`BackupCipher`)

`"APPENC" | versão | derivação | iterações | sal (16) | nonce (12) | zip cifrado | selo (16)`

- AES-256-GCM; chave derivada da senha com PBKDF2-SHA256, 600.000 iterações (o número vai no arquivo, para poder aumentar).
- O cabeçalho é autenticado junto: alterar qualquer byte é percebido. Nonce novo a cada gravação.
- Mínimo de 8 caracteres. A senha é normalizada (os mesmos acentos em qualquer teclado).
- A senha fica em `sync.key` (pasta local), protegida pelo DPAPI do usuário do Windows. Não entra em `settings.json`, no backup
  nem na pasta. Isso protege contra outro usuário e contra cópia dos arquivos, não contra um programa rodando como você.
- Protege o **conteúdo**. Não esconde que o arquivo existe, seu tamanho ou a hora, não impede apagá-lo nem recolocar uma versão
  antiga, e o serviço de nuvem pode guardar versões legíveis gravadas antes de a senha existir.

## Identificadores (`Uid`)

Snippets e ações ganharam um identificador igual em todos os computadores (o `id` é só do banco local).

- Bancos antigos são atualizados ao abrir (coluna nova, `user_version` 2); versões anteriores continuam abrindo o banco, e o que
  elas criarem recebe identificador na próxima abertura da versão nova.
- A importação casa por identificador e, se não houver, por nome. Assim, renomear num computador atualiza o mesmo item no outro,
  e duas ações de mesmo nome continuam duas. No primeiro contato, itens de mesmo nome viram um só e adotam o identificador recebido.
- O passo "Inserir snippet" escolhido na tela guarda identificador e nome. Passos antigos (e os criados pelo assistente) têm só o
  nome, até o snippet ser escolhido de novo.
- Itens fixados no menu Iniciar continuam usando o número local, traduzido na importação (`PinnedActionTranslator`).

## Arquitetura

```
Core    ItemIdentity.cs               o identificador de snippets e ações
        Actions/SnippetReference.cs   como um passo acha o seu snippet
        Backup/BackupCipher.cs        formato criptografado
        Backup/SyncPasswordStore.cs   a senha neste computador
        Backup/SyncFolder.cs          ler, gravar, importar, definir e remover a senha
        Backup/SyncPolicy.cs          quando é permitido substituir o arquivo
        Backup/SyncContent.cs         comparar conteúdos e montar o que vai para o arquivo
App     SyncService.cs                temporizadores e avisos
        SettingsView.Backup.cs        o cartão e as janelas
```

## Verificação (08/12/2026)

- **Unitários:** `ItemIdentityTests` (inclui atualizar um banco antigo), `BackupCipherTests`, `SyncFolderTests` (dois computadores
  numa pasta temporária; a proteção da senha é simulada).
- **Na tela, perfil isolado, por automação de interface:** definir a senha (com recusa de senhas diferentes), arquivo gravado
  criptografado, computador sem a senha não altera o arquivo, senha errada recusada, senha certa aceita, importar o arquivo
  criptografado, desligar. A senha de teste não apareceu no registro nem em claro no `sync.key`.
- **Não verificado:** a escolha de pasta (e a pergunta da senha que vem depois), "Importar backup…" com arquivo criptografado,
  "Trocar senha…", a lista de snippets no editor de ações, os avisos na área de notificação, dois computadores de verdade e uma
  pasta real do Google Drive/OneDrive/Dropbox. `Apparatus.E2E.Start --sync` não foi rodado (exige fechar o Apparatus instalado).

## Verificação (13/12/2026)

- **Unitários:** `SyncFolderWriteTests` (dois computadores com numeração e ajustes diferentes; sem novidade não regrava;
  importação parcial preserva o resto, inclusive os fixados; confirmação; troca de senha).
- **Na tela, perfis isolados, por automação de interface:** abrir de novo sem mudanças não altera o arquivo; importar sem as
  configurações e "Gravar agora" não alteram o arquivo; depois de mudar um ajuste que não importou, a gravação espera, "Cancelar"
  mantém o arquivo e "Substituir" grava. O "outro computador" foi simulado trocando o nome no manifesto do arquivo.
- **Não verificado:** dois computadores de verdade, uma pasta real de nuvem e a atualização a partir de uma instalação que já
  sincronizava (se o conteúdo daqui for diferente do arquivo, pode haver **uma** regravação logo depois de atualizar).

**Continua valendo:** saber se um arquivo é novo ainda depende da data gravada nele, então um computador com o relógio atrasado
pode ter a alteração substituída sem aviso. Uma versão anterior na mesma pasta volta a regravar sem necessidade: atualize todos.

## O que falta

Hoje continua sendo **um arquivo, importado à mão**. Em ordem:

1. **Mesclagem de verdade pela pasta:** um arquivo por computador, vetores de versão, exclusões que se propagam, conflitos que
   guardam as duas versões (inclusive gatilho e atalho repetidos), primeiro uso assistido, aprovação local de ações recebidas que
   abrem, executam ou digitam algo, e cópias de segurança antes de aplicar. Hoje apagar algo num computador não apaga no outro.
2. **Google Drive** direto (OAuth no navegador com PKCE, pasta própria do aplicativo), sem depender do programa do Google.
3. **WebDAV ou OneDrive.**

Chaves de API, tokens, histórico da área de transferência e ajustes que dependem do computador não sincronizam.
